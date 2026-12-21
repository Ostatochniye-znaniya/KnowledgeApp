using System.Text.RegularExpressions;
using iText.IO.Font;
using iText.Kernel.Font;
using iText.Kernel.Pdf;
using iText.Layout;
using iText.Layout.Borders;
using iText.Layout.Element;
using iText.Layout.Properties;
using KnowledgeApp.Application.DTOs;
using KnowledgeApp.Domain.Entities;
using PageSize = iText.Kernel.Geom.PageSize;

namespace KnowledgeApp.Application.Services;

public class OrderPdfGenerator
{
    public const string OrderName = "О проведении проверки остаточных знаний обучающихся";

    private const float FontSize = 14f;
    private const float LineHeight = 16.1f;
    private const float Indent = 35.4f;
    private const float MarginTop = 56.7f;
    private const float MarginRight = 24.1f;
    private const float MarginBottom = 56.7f;
    private const float MarginLeft = 85.05f;
    private const float AppendixHeaderOffset = 241f;

    private static readonly Regex ShortWord = new(@"(?<=^|[\s(«])(в|и|о|с|к|у|по|до|на|за|от|из|№) ", RegexOptions.IgnoreCase);

    public byte[] Generate(OrderModel order)
    {
        using var stream = new MemoryStream();
        var pdf = new PdfDocument(new PdfWriter(stream));
        var document = new Document(pdf, PageSize.A4, false);
        document.SetMargins(MarginTop, MarginRight, MarginBottom, MarginLeft);

        var regular = LoadFont("times.ttf");
        var bold = LoadFont("timesbd.ttf");
        document.SetFont(regular).SetFontSize(FontSize);

        var text = new OrderText(order);
        AddOrder(document, bold, order, text);
        AddAppendixHeader(document, text, 1);
        AddRecommendations(document, bold, text);
        AddAppendixHeader(document, text, 2);
        AddReportForm(document, regular, bold, text.AcademicYear);

        var pageWidth = pdf.GetDefaultPageSize().GetWidth();
        var center = MarginLeft + (pageWidth - MarginLeft - MarginRight) / 2;
        for (var page = 1; page <= pdf.GetNumberOfPages(); page++)
        {
            PdfExecutorFooter.AddToPage(pdf, page, regular, MarginLeft);
            if (page > 1)
            {
                document.ShowTextAligned(new Paragraph(page.ToString()).SetFont(regular).SetFontSize(11), center,
                    pdf.GetDefaultPageSize().GetHeight() - 35, page, TextAlignment.CENTER, VerticalAlignment.TOP, 0);
            }
        }

        document.Close();
        return stream.ToArray();
    }

    private static void AddOrder(Document document, PdfFont bold, OrderModel order, OrderText text)
    {
        document.Add(Centered("МИНИСТЕРСТВО НАУКИ И ВЫСШЕГО ОБРАЗОВАНИЯ РОССИЙСКОЙ ФЕДЕРАЦИИ", 9));
        document.Add(Centered("ФЕДЕРАЛЬНОЕ ГОСУДАРСТВЕННОЕ АВТОНОМНОЕ ОБРАЗОВАТЕЛЬНОЕ УЧРЕЖДЕНИЕ ВЫСШЕГО ОБРАЗОВАНИЯ", 8)
            .SetMarginTop(4));
        document.Add(Centered("«МОСКОВСКИЙ ПОЛИТЕХНИЧЕСКИЙ УНИВЕРСИТЕТ»", 12).SetFont(bold).SetMarginTop(3.5f));
        document.Add(Centered("(МОСКОВСКИЙ ПОЛИТЕХ)", 14).SetFont(bold));
        document.Add(Centered("ПРИКАЗ", 21).SetFont(bold).SetMarginTop(7));

        var requisites = new Table(new float[] { 96, 268, 22, 96 }).SetFixedLayout();
        requisites.AddCell(RequisiteCell(text.RegistrationDate, underlined: true));
        requisites.AddCell(RequisiteCell(string.Empty, underlined: false));
        requisites.AddCell(RequisiteCell("№", underlined: false).SetTextAlignment(TextAlignment.RIGHT));
        requisites.AddCell(RequisiteCell(order.Number ?? "________", underlined: true));
        if (order.Status == "draft") document.Add(Centered("ЧЕРНОВИК", 12).SetFont(bold));
        document.Add(requisites);

        document.Add(Line("О проведении проверки остаточных знаний обучающихся")
            .SetFixedLeading(14.5f).SetMarginTop(13).SetMarginBottom(27));

        foreach (var paragraph in text.Paragraphs())
            document.Add(paragraph == "ПРИКАЗЫВАЮ:" ? Body(paragraph).SetFont(bold) : Body(paragraph));

        var signature = new Table(UnitValue.CreatePercentArray(new float[] { 1.2f, 0.8f, 1 }))
            .UseAllAvailableWidth()
            .SetMarginTop(LineHeight * 2)
            .SetKeepTogether(true);
        signature.AddCell(PlainCell("Проректор по учебной работе")
            .SetVerticalAlignment(VerticalAlignment.BOTTOM));
        signature.AddCell(new Cell()
            .SetBorder(Border.NO_BORDER)
            .SetBorderBottom(new SolidBorder(0.5f))
            .SetPaddingBottom(7)
            .SetMinHeight(32));
        signature.AddCell(PlainCell(OrderText.Signer)
            .SetTextAlignment(TextAlignment.RIGHT)
            .SetVerticalAlignment(VerticalAlignment.BOTTOM));
        document.Add(signature);
    }

    private static void AddAppendixHeader(Document document, OrderText text, int number)
    {
        document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
        document.Add(Line(text.AppendixHeader(number)).SetMarginLeft(AppendixHeaderOffset).SetMarginBottom(LineHeight * 2));
    }

    private static void AddRecommendations(Document document, PdfFont bold, OrderText text)
    {
        document.Add(Centered(OrderText.RecommendationsTitle, FontSize).SetFont(bold).SetFixedLeading(LineHeight));
        foreach (var paragraph in text.Recommendations()) document.Add(Body(paragraph));
    }

    private static void AddReportForm(Document document, PdfFont regular, PdfFont bold, string? academicYear)
    {
        GroupReportPdfTemplate.AddToDocument(document, new GroupReportDto
        {
            AcademicYear = academicYear ?? string.Empty
        }, regular, bold, isBlankTemplate: true);
    }

    private static Paragraph Line(string text) =>
        new Paragraph(text).SetFixedLeading(LineHeight).SetMargin(0);

    private static Paragraph Body(string text) =>
        Line(Bind(text)).SetFirstLineIndent(Indent).SetTextAlignment(TextAlignment.JUSTIFIED).SetSpacingRatio(1f);

    private static string Bind(string text) =>
        ShortWord.Replace(text, "$1\u00A0").Replace(" – ", "\u00A0– ");

    private static Paragraph Centered(string text, float fontSize) =>
        new Paragraph(text).SetFontSize(fontSize).SetMultipliedLeading(1.15f).SetMargin(0)
            .SetTextAlignment(TextAlignment.CENTER);

    private static Cell RequisiteCell(string text, bool underlined)
    {
        var cell = new Cell().Add(Line(text)).SetBorder(Border.NO_BORDER).SetPadding(0)
            .SetTextAlignment(TextAlignment.CENTER);
        return underlined ? cell.SetBorderBottom(new SolidBorder(0.5f)) : cell;
    }

    private static Cell PlainCell(string text) =>
        new Cell().Add(Line(text)).SetBorder(Border.NO_BORDER).SetPadding(0);

    private static PdfFont LoadFont(string fileName) =>
        PdfFontFactory.CreateFont(Path.Combine(AppContext.BaseDirectory, "Fonts", fileName), PdfEncodings.IDENTITY_H,
            PdfFontFactory.EmbeddingStrategy.PREFER_EMBEDDED);
}
