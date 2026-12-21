using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using KnowledgeApp.Application.Interfaces;
using KnowledgeApp.Domain.Entities;
using KnowledgeApp.Domain.Enums;

namespace KnowledgeApp.Application.Services;

public sealed class OrderDocxGenerator(IDocxGeneratorService reports)
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    public byte[] Generate(OrderModel order)
    {
        var text = new OrderText(order);
        using var stream = new MemoryStream();
        stream.Write(reports.GenerateBlankReportDocx());
        stream.Position = 0;
        using (var document = WordprocessingDocument.Open(stream, true))
        {
            // Сохраняем редактируемые таблицы и стили бланка отчёта во втором приложении.
            var main = document.MainDocumentPart!;
            var body = main.Document.Body!;
            AddPageDetails(main, body.GetFirstChild<SectionProperties>()!);
            NormalizeReportTemplate(main);
            var year = body.Elements<Table>().First().Elements<TableRow>().First().Elements<TableCell>().Last();
            year.RemoveAllChildren<Paragraph>();
            year.Append(Line($"Учебный год: {text.AcademicYear}", 12));
            var report = body.FirstChild!;
            void Add(Paragraph paragraph) => body.InsertBefore(paragraph, report);

            Add(Line("МИНИСТЕРСТВО НАУКИ И ВЫСШЕГО ОБРАЗОВАНИЯ РОССИЙСКОЙ ФЕДЕРАЦИИ", 9, center: true));
            Add(Line("ФЕДЕРАЛЬНОЕ ГОСУДАРСТВЕННОЕ АВТОНОМНОЕ ОБРАЗОВАТЕЛЬНОЕ УЧРЕЖДЕНИЕ ВЫСШЕГО ОБРАЗОВАНИЯ", 8, center: true));
            Add(Line("«МОСКОВСКИЙ ПОЛИТЕХНИЧЕСКИЙ УНИВЕРСИТЕТ»", 12, center: true, bold: true));
            Add(Line("(МОСКОВСКИЙ ПОЛИТЕХ)", center: true, bold: true));
            Add(Line("ПРИКАЗ", 20, center: true, bold: true, before: 120));
            if (order.Status == OrderStatuses.Draft)
                Add(Line("ЧЕРНОВИК", 12, center: true, bold: true));
            Add(Line($"{text.RegistrationDate}\t№ {order.Number ?? "________"}", before: 120));
            Add(Line(order.Name, before: 220, after: 300));
            foreach (var paragraph in text.Paragraphs())
                Add(Line(paragraph, justify: true, bold: paragraph == "ПРИКАЗЫВАЮ:"));
            Add(Line($"Проректор по учебной работе\t____________    {OrderText.Signer}", before: 400));

            Add(Line(text.AppendixHeader(1), appendix: true, after: 240));
            Add(Line(OrderText.RecommendationsTitle, center: true, bold: true, after: 100));
            foreach (var paragraph in text.Recommendations())
                Add(Line(paragraph, justify: true));
            Add(Line(text.AppendixHeader(2), appendix: true, after: 160));
        }
        return stream.ToArray();
    }

    // В экспортированном бланке отчёта ширины ячеек записаны дробями,
    // а переключатели — числами. Нормализуем копию при вставке приложения.
    private static void NormalizeReportTemplate(MainDocumentPart main)
    {
        foreach (var root in new OpenXmlPartRootElement?[] { main.Document, main.StyleDefinitionsPart?.Styles })
        {
            if (root == null) continue;
            foreach (var flag in root.Descendants<OnOffOnlyType>())
            {
                if (flag.Val?.InnerText == "0") flag.Val = OnOffOnlyValues.Off;
                if (flag.Val?.InnerText == "1") flag.Val = OnOffOnlyValues.On;
            }
            foreach (var item in root.Descendants().Where(element => element.HasAttributes))
            {
                foreach (var attr in item.GetAttributes())
                {
                    if (attr.LocalName == "w" && attr.Value is string value && value.EndsWith(".0", StringComparison.Ordinal))
                        item.SetAttribute(new OpenXmlAttribute(attr.Prefix, attr.LocalName, attr.NamespaceUri, value[..^2]));
                }
            }
        }
        // Изменения сетки старых таблиц не относятся к новому документу.
        foreach (var grid in main.Document.Descendants<TableGrid>())
            grid.RemoveAllChildren<TableGridChange>();
    }

    private static void AddPageDetails(MainDocumentPart main, SectionProperties section)
    {
        var footer = main.AddNewPart<FooterPart>();
        footer.Footer = new Footer(Line($"{OrderPdfGenerator.OrderName}\nИсп.: Е.В. Давыдова\nИД 3364791", 9));
        var header = main.AddNewPart<HeaderPart>();
        var page = Line("", 11, center: true);
        page.Append(new SimpleField { Instruction = "PAGE" });
        header.Header = new Header(page);

        // Первая страница без номера, сведения об исполнителе на всех страницах.
        section.PrependChild(new FooterReference { Type = HeaderFooterValues.Default, Id = main.GetIdOfPart(footer) });
        section.PrependChild(new FooterReference { Type = HeaderFooterValues.First, Id = main.GetIdOfPart(footer) });
        section.PrependChild(new HeaderReference { Type = HeaderFooterValues.Default, Id = main.GetIdOfPart(header) });
        section.AddChild(new TitlePage());
        var margins = section.GetFirstChild<PageMargin>()!;
        margins.Footer = 340U;
        margins.Header = 480U;
    }

    private static Paragraph Line(string value, int size = 14, bool center = false, bool bold = false,
        bool justify = false, bool appendix = false, int before = 0, int after = 0)
    {
        var format = new ParagraphProperties();
        if (appendix) format.Append(new PageBreakBefore());
        if (value.Contains('\t'))
            format.Append(new Tabs(new TabStop { Val = TabStopValues.Right, Position = 9300 }));
        format.Append(new SpacingBetweenLines
        {
            Before = before.ToString(), After = after.ToString(), Line = "240", LineRule = LineSpacingRuleValues.Auto
        });
        if (justify) format.Append(new Indentation { FirstLine = "709" });
        if (appendix) format.Append(new Indentation { Left = "4600" });
        format.Append(new Justification { Val = center ? JustificationValues.Center :
            justify ? JustificationValues.Both : JustificationValues.Left });
        var font = new RunProperties(new RunFonts { Ascii = "Times New Roman", HighAnsi = "Times New Roman" });
        if (bold) font.Append(new Bold());
        font.Append(new FontSize { Val = (size * 2).ToString() });
        var run = new Run(font);
        foreach (var line in value.Split('\n'))
        {
            if (run.ChildElements.Count > 1) run.Append(new Break());
            var parts = line.Split('\t', 2);
            run.Append(new Text(parts[0]) { Space = SpaceProcessingModeValues.Preserve });
            if (parts.Length > 1) run.Append(new TabChar(), new Text(parts[1]));
        }
        return new Paragraph(format, run);
    }
}
