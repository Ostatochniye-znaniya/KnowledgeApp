namespace KnowledgeApp.API.Auth;

/// <summary>
/// Адрес провайдера авторизации (Admin API) и имя нашего сервиса в нём.
/// Значения по умолчанию указывают на dev-стенд, где работает вход через auth_session_id.
/// </summary>
public static class AdminApiAuthSettings
{
    public const string DefaultBaseUrl = "https://dev.admin.pd.dezzzmond.online";
    public const string DefaultServiceName = "knwldg_rmbr_app";

    public static string BaseUrl(IConfiguration configuration) =>
        FirstNonEmpty(
            Environment.GetEnvironmentVariable("ADMIN_API_BASE_URL"),
            configuration["Auth:AdminApiBaseUrl"],
            DefaultBaseUrl).TrimEnd('/');

    public static string ServiceName(IConfiguration configuration) =>
        FirstNonEmpty(
            Environment.GetEnvironmentVariable("ADMIN_API_SERVICE_NAME"),
            configuration["Auth:ServiceName"],
            DefaultServiceName).Trim();

    private static string FirstNonEmpty(params string?[] values) =>
        values.First(value => !string.IsNullOrWhiteSpace(value))!;
}
