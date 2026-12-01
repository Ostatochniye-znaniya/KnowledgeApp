namespace KnowledgeApp.Application.Services;

public sealed class AdminStudentDirectoryOptions
{
    public string BaseUrl { get; set; } = "https://dev.admin.pd.dezzzmond.online";
    public string ProxyPath { get; set; } = "/api/proxy";
    public string TargetUrl { get; set; } = "https://old-e.mospolytech.ru/lk_api.php";
    public string UserId { get; set; } = string.Empty;
    public string AdminToken { get; set; } = string.Empty;
    public int PageSize { get; set; } = 50;
    public int MaxPages { get; set; } = 100;
    public int TimeoutSeconds { get; set; } = 15;
}
