using KnowledgeApp.Domain.Enums;
using KnowledgeApp.Infrastructure.Entities;

namespace KnowledgeApp.Application.Services;

public static class StatisticsCalculations
{
    public static string ShortCode(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "—";
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 1)
            return parts[0].Length <= 6 ? parts[0].ToUpperInvariant() : parts[0][..3].ToUpperInvariant();
        return string.Concat(parts.Where(p => p.Length > 0).Select(p => char.ToUpperInvariant(p[0])));
    }

    public static string MapElectronicStatus(Report? report)
    {
        if (report is null) return "pending";
        if (report.Status == DocumentStatus.Rejected) return "remarks";
        if (report.DoneInElectronicForm == true || report.Status == DocumentStatus.Signed) return "done";
        return "pending";
    }

    public static string MapPaperStatus(Report? report)
    {
        if (report is null) return "pending";
        if (report.DoneInPaperForm == true) return "done";
        if (report.Status == DocumentStatus.Rejected) return "remarks";
        return "pending";
    }

    public static (string Electronic, string Paper) GroupStatuses(IEnumerable<Report?> reports)
    {
        var hasTestings = false;
        var allElectronicDone = true;
        var allPaperDone = true;
        var electronicRemarks = false;
        var paperRemarks = false;
        foreach (var report in reports)
        {
            hasTestings = true;
            var electronic = MapElectronicStatus(report);
            var paper = MapPaperStatus(report);
            allElectronicDone &= electronic == "done";
            allPaperDone &= paper == "done";
            electronicRemarks |= electronic == "remarks";
            paperRemarks |= paper == "remarks";
        }

        return (
            hasTestings && allElectronicDone ? "done" : electronicRemarks ? "remarks" : "pending",
            hasTestings && allPaperDone ? "done" : paperRemarks ? "remarks" : "pending");
    }
}
