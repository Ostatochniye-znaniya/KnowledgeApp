namespace KnowledgeApp.Application.Services;

internal static class ReportPdfText
{
    public static string NormalizeDashes(string text) =>
        text.Replace('\u2013', '-').Replace('\u2014', '-');
}
