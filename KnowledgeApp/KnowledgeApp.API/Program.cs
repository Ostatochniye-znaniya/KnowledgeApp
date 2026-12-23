using KnowledgeApp.Application.Services;
using KnowledgeApp.Application.Interfaces;
using KnowledgeApp.Application.DTOs.MockAuth;
using KnowledgeApp.Application.Services.MockAuth;
using KnowledgeApp.Application.Services.UniversitySchedule;
using KnowledgeApp.API.Seeding;
using KnowledgeApp.Infrastructure.Context;
using KnowledgeApp.Infrastructure.Repositories;
using KnowledgeApp.API.Authentication;
using Microsoft.AspNetCore.Authentication;
using KnowledgeApp.Infrastructure.Storage;
using KnowledgeApp.API.Auth;
using KnowledgeApp.API.Logging;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;
using DotNetEnv;

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;

// CORS политика
Env.Load();
var envCandidates = new[]
{
    Path.Combine(builder.Environment.ContentRootPath, ".env"),
    Path.Combine(builder.Environment.ContentRootPath, "..", ".env"),
    Path.Combine(builder.Environment.ContentRootPath, "..", "..", ".env"),
    Path.Combine(Directory.GetCurrentDirectory(), ".env"),
};
foreach (var path in envCandidates)
{
    var full = Path.GetFullPath(path);
    if (File.Exists(full))
    {
        Env.Load(full);
        break;
    }
}

var developmentAssessmentDataValue =
    Environment.GetEnvironmentVariable("DEVELOPMENT_ASSESSMENT_DATA_ENABLED");
if (!string.IsNullOrWhiteSpace(developmentAssessmentDataValue) &&
    !bool.TryParse(developmentAssessmentDataValue, out _))
{
    throw new InvalidOperationException("DEVELOPMENT_ASSESSMENT_DATA_ENABLED must be either 'true' or 'false'.");
}

var seedDevelopmentAssessmentData =
    bool.TryParse(developmentAssessmentDataValue, out var developmentAssessmentDataEnabled) &&
    developmentAssessmentDataEnabled;
if (seedDevelopmentAssessmentData && !builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException(
        "Тестовые оценки можно добавлять только в окружении Development.");
}

var allowedOrigins = Environment.GetEnvironmentVariable("CORS_ALLOWED_ORIGINS")
    ?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? Array.Empty<string>();

services.AddCors(options =>
{
    options.AddPolicy("AllowSpecificOrigin", policy =>
    {
        if (allowedOrigins.Length > 0 && allowedOrigins[0] != "*")
        {
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials();
        }
        else
        {
            policy.SetIsOriginAllowed(_ => true)
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials();
        }
    });
});

// Конфигурация MOCK авторизации из .env
var mockAuthEnvVal = Environment.GetEnvironmentVariable("MOCK_AUTH_ENABLED") 
    ?? Environment.GetEnvironmentVariable("ENABLE_MOCK_AUTH") 
    ?? builder.Configuration["MockAuth:Enabled"];

var isMockAuthEnabled = (mockAuthEnvVal ?? "false")
    .Equals("true", StringComparison.OrdinalIgnoreCase);

var defaultMockRole = Environment.GetEnvironmentVariable("MOCK_AUTH_DEFAULT_ROLE")
    ?? builder.Configuration["MockAuth:DefaultRole"]
    ?? "Admin";

var mockHeaderName = Environment.GetEnvironmentVariable("MOCK_AUTH_HEADER_NAME")
    ?? "X-Mock-Role";

var mockAuthOptions = new MockAuthOptions
{
    Enabled = isMockAuthEnabled,
    DefaultRole = defaultMockRole,
    HeaderName = mockHeaderName
};

services.AddSingleton(Microsoft.Extensions.Options.Options.Create(mockAuthOptions));
services.AddSingleton<IMockAuthService>(new MockAuthService(mockAuthOptions));

// Настройка схемы аутентификации и авторизации
services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = MockAuthenticationDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = MockAuthenticationDefaults.AuthenticationScheme;
})
.AddScheme<AuthenticationSchemeOptions, MockAuthenticationHandler>(
    MockAuthenticationDefaults.AuthenticationScheme, _ => { });

services.AddAuthorization();

// Добавление контроллеров и Swagger
services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
        options.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
    });

services.AddHttpClient(); // Для авторизации надо
services.AddScoped<IExternalTestingResultsClient, UnavailableExternalTestingResultsClient>();
services.AddScoped<TestingResultsImportService>();
var useDevelopmentStudentDirectory =
    builder.Configuration.GetValue<bool>("DevelopmentStudentDirectory:Enabled");
if (useDevelopmentStudentDirectory && !builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException(
        "DevelopmentStudentDirectory можно включить только в окружении Development.");
}

if (useDevelopmentStudentDirectory)
{
    services.Configure<DevelopmentStudentDirectoryOptions>(
        builder.Configuration.GetSection("DevelopmentStudentDirectory"));
    services.AddScoped<IStudentDirectoryClient, DevelopmentStudentDirectoryClient>();
}
else
{
    services.Configure<AdminStudentDirectoryOptions>(
        builder.Configuration.GetSection("AdminStudentDirectory"));
    services.AddHttpClient<IStudentDirectoryClient, AdminStudentDirectoryClient>(client =>
        client.Timeout = Timeout.InfiniteTimeSpan);
}
// Расписание преподавателей из личного кабинета (через Admin API) для календаря тестирований
services.AddMemoryCache();
services.AddScoped<TestingAvailabilityService>();
var useDevelopmentUniversitySchedule =
    builder.Configuration.GetValue<bool>("DevelopmentUniversitySchedule:Enabled");
if (useDevelopmentUniversitySchedule && !builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException(
        "DevelopmentUniversitySchedule можно включить только в окружении Development.");
}

if (useDevelopmentUniversitySchedule)
{
    services.AddScoped<IUniversityScheduleClient, DevelopmentUniversityScheduleClient>();
}
else
{
    services.Configure<AdminUniversityScheduleOptions>(builder.Configuration.GetSection("UniversitySchedule"));
    services.AddHttpClient<IUniversityScheduleClient, AdminUniversityScheduleClient>(client =>
        client.Timeout = Timeout.InfiniteTimeSpan);
}
services.AddEndpointsApiExplorer();
services.AddSwaggerGen(c =>
{
    c.AddServer(new OpenApiServer { Url = "/csh/api" });
});

// Добавление поддержки MVC Views
services.AddControllersWithViews();

// Регистрация DbContext
// Строка подключения читается после Env.Load(), чтобы подхватить значение из .env;
// тесты подменяют регистрацию через WebApplicationFactory.
services.AddDbContext<KnowledgeTestDbContext>(options =>
    KnowledgeTestDbContext.ConfigureMySql(options, KnowledgeTestDbContext.ConnectionStringFromEnvironment()));

// Регистрация сервисов и репозиториев
services.AddScoped<DepartmentService>();
services.AddScoped<DepartmentRepository>();
services.AddScoped<UserService>();
services.AddScoped<UserRepository>();
services.AddScoped<TestingService>();
services.AddScoped<TestingAssignmentService>();
services.AddScoped<TeacherWorkflowService>();
services.AddScoped<GroupReportService>();
services.AddScoped<IDocxGeneratorService, DocxGeneratorService>();
services.AddScoped<TestingRepository>();
services.AddScoped<GroupsTestingService>();
services.AddScoped<OrderApprovalAccess>();
services.AddSingleton(TimeProvider.System);
services.Configure<GroupsTestingOptions>(builder.Configuration.GetSection("GroupsTesting"));
services.AddScoped<DisciplineRepository>();
services.AddScoped<DisciplineService>();
services.AddScoped<FacultyRepository>();
services.AddScoped<FacultyService>();
services.AddScoped<ReportRepository>();
services.AddScoped<ReportService>();
services.AddScoped<RoleRepository>();
services.AddScoped<RoleService>();
services.AddScoped<StatusService>();
services.AddScoped<StatusRepository>();
services.AddScoped<StudentRepository>();
services.AddScoped<StudentService>();
services.AddScoped<SemesterRepository>();
services.AddScoped<SemesterService>();
services.AddScoped<StudyGroupRepository>();
services.AddScoped<StudyProgramRepository>();
services.AddScoped<StudyGroupService>();
services.AddScoped<StudyProgramService>();
services.AddScoped<EmployeeRightsRequestRepository>();
services.AddScoped<EmployeeRightsRequestService>();
services.AddScoped<RecommendationHistoryRepository>();
services.AddScoped<RecommendationHistoryService>();
services.AddScoped<GroupDisciplineRepository>();
services.AddScoped<GroupDisciplineService>();
services.AddScoped<AdminProcessService>();
services.AddScoped<AdminUserService>();
services.AddScoped<AuditLogService>();
services.AddScoped<TechLogService>();
services.AddScoped<SystemSettingsService>();
services.AddScoped<StatisticsService>();
services.AddHttpContextAccessor();
services.AddDataProtection();
services.AddSingleton<DatabaseLoggerProvider>();
services.AddSingleton<ILoggerProvider>(sp => sp.GetRequiredService<DatabaseLoggerProvider>());
services.AddHostedService<SystemLogWriter>();

services.AddSingleton(S3StorageOptions.FromEnvironment());
services.AddSingleton<IFileStorage, S3FileStorage>();
services.AddScoped<ReportDocumentRepository>();
services.AddScoped<ReportDocumentService>();
services.AddScoped<AnalyticalReportService>();
services.AddScoped<ScheduleDocumentRepository>();
services.AddScoped<ScheduleDocumentService>();
services.AddScoped<OrderRepository>();
services.AddScoped<OrderService>();
services.AddSingleton<OrderPdfGenerator>();
services.AddScoped<OrderDocxGenerator>();
services.AddScoped<ICurrentUserProvider, TestCurrentUserProvider>();

// Регистрация PDF сервиса
services.AddScoped<IPdfGeneratorService, PdfGeneratorService>();

var app = builder.Build();
var databaseReady = false;
try{
var skipDatabaseMigrationsValue = Environment.GetEnvironmentVariable("SKIP_DATABASE_MIGRATIONS");
if (!string.IsNullOrWhiteSpace(skipDatabaseMigrationsValue) &&
    !bool.TryParse(skipDatabaseMigrationsValue, out _))
{
    throw new InvalidOperationException("SKIP_DATABASE_MIGRATIONS must be either 'true' or 'false'.");
}

if (bool.TryParse(skipDatabaseMigrationsValue, out var skipDatabaseMigrations) && skipDatabaseMigrations)
{
    app.Logger.LogWarning("Database migrations were skipped because SKIP_DATABASE_MIGRATIONS is enabled.");
}
else
{
    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<KnowledgeTestDbContext>();
    dbContext.Database.Migrate();
    databaseReady = true;
}}
catch (Exception ex)
{
    app.Logger.LogWarning(ex, "Не удалось применить миграции базы данных при запуске приложения.");
}

if (seedDevelopmentAssessmentData)
{
    if (!databaseReady)
        throw new InvalidOperationException(
            "Нельзя добавить демо-оценки: миграции БД не были успешно применены.");

    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<KnowledgeTestDbContext>();
    await DevelopmentAssessmentDataSeeder.SeedLargeDemoAsync(dbContext);
    app.Logger.LogInformation(
        "Добавлены демо-данные: {ProgramCount} программ, {GroupCount} групп и {StudentCount} обучающихся.",
        DevelopmentAssessmentDataSeeder.LargeDemoProgramCount,
        DevelopmentAssessmentDataSeeder.LargeDemoProgramCount *
            DevelopmentAssessmentDataSeeder.LargeDemoGroupsPerProgram,
        DevelopmentAssessmentDataSeeder.LargeDemoProgramCount *
            DevelopmentAssessmentDataSeeder.LargeDemoGroupsPerProgram *
            DevelopmentAssessmentDataSeeder.LargeDemoStudentsPerGroup);
}

// Настройка конвейера запросов
app.UsePathBase("/csh/api");
app.UseMiddleware<UnhandledExceptionMiddleware>();
app.UseRouting();

app.UseCors("AllowSpecificOrigin");

app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseStaticFiles();

// Маршрутизация для MVC
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Schedule}/{action=Index}/{id?}");

// Health-эндпоинт для Docker healthcheck и deploy.sh (`compose up --wait`).
// Намеренно без авторизации и без обращения к БД: проверяем, что процесс
// поднялся и принимает HTTP, а не что база доступна (иначе деплой будет
// висеть на перезапуске MySQL).
app.MapGet("/health", () => Results.Ok(new
{
    status = "ok",
    timestamp = DateTimeOffset.UtcNow
}));

// Маршрутизация для API контроллеров
app.MapControllers();

app.Run();

// Делает Program доступным для WebApplicationFactory<Program> в интеграционных тестах.
public partial class Program { }
