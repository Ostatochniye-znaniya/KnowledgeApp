using KnowledgeApp.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace KnowledgeApp.Infrastructure.Context;

public partial class KnowledgeTestDbContext : DbContext
{
    public KnowledgeTestDbContext()
    {
    }

    // Схема создаётся миграциями (Database.Migrate() в Program.cs), EnsureCreated здесь
    // создал бы таблицы в обход истории миграций, и последующий Migrate упал бы.
    public KnowledgeTestDbContext(DbContextOptions<KnowledgeTestDbContext> options)
        : base(options)
    {
    }

    public const string DefaultConnectionString =
        "server=localhost;database=knowledge_test_db;user=root;password=admin";

    public static string ConnectionStringFromEnvironment() =>
        Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection") ?? DefaultConnectionString;

    public static void ConfigureMySql(DbContextOptionsBuilder optionsBuilder, string connectionString)
    {
        var mysqlConnection = new MySqlConnector.MySqlConnectionStringBuilder(connectionString)
        {
            AllowUserVariables = true // Сохраняем поддержку SQL-переходов старых схем в миграциях.
        };
        optionsBuilder.UseMySql(mysqlConnection.ConnectionString,
            new MySqlServerVersion(new Version(9, 1, 0)),
            mysqlOptions => mysqlOptions.EnableRetryOnFailure(
                maxRetryCount: 5,                 // количество попыток
                maxRetryDelay: TimeSpan.FromSeconds(10), // задержка между попытками
                errorNumbersToAdd: null));         // можно указать коды ошибок MySQL, на которые ретраить
    }

    public virtual DbSet<Department> Departments { get; set; }

    public virtual DbSet<Discipline> Disciplines { get; set; }

    public virtual DbSet<DisciplineTeacher> DisciplineTeachers { get; set; }

    public virtual DbSet<Faculty> Faculties { get; set; }

    public virtual DbSet<Report> Reports { get; set; }

    public virtual DbSet<ReportAssessmentResult> ReportAssessmentResults { get; set; }

    public virtual DbSet<Role> Roles { get; set; }

    public virtual DbSet<Semester> Semesters { get; set; }

    public virtual DbSet<ScheduleDocument> ScheduleDocuments { get; set; }

    public virtual DbSet<Order> Orders { get; set; }
    public virtual DbSet<OrderNumberSequence> OrderNumberSequences { get; set; }

    public virtual DbSet<Status> Statuses { get; set; }

    public virtual DbSet<Student> Students { get; set; }

    public virtual DbSet<StudyGroup> StudyGroups { get; set; }

    public virtual DbSet<StudyProgram> StudyPrograms { get; set; }

    public virtual DbSet<Testing> Testings { get; set; }

    public virtual DbSet<TestingStudentResult> TestingStudentResults { get; set; }

    public virtual DbSet<AnalyticalReportDocument> AnalyticalReportDocuments { get; set; }

    public virtual DbSet<TestingTeacherApproval> TestingTeacherApprovals { get; set; }

    public virtual DbSet<WorkflowNotification> WorkflowNotifications { get; set; }

    public virtual DbSet<TestingChange> TestingChanges { get; set; }

    public virtual DbSet<UserRoleChange> UserRoleChanges { get; set; }

    public virtual DbSet<AuditLogEntry> AuditLogs { get; set; }

    public virtual DbSet<SystemLogEntry> SystemLogs { get; set; }

    public virtual DbSet<SystemSettings> SystemSettings { get; set; }

    public virtual DbSet<User> Users { get; set; }

    public virtual DbSet<UserRole> UserRoles { get; set; }

    public virtual DbSet<EmployeeRightsRequest> EmployeeRightsRequests { get; set; }
    public virtual DbSet<RecommendationHistory> RecommendationHistory { get; set; }
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        // Запасной путь для контекста без DI (new KnowledgeTestDbContext()):
        // опции из AddDbContext сюда уже приходят настроенными.
        if (optionsBuilder.IsConfigured)
        {
            return;
        }

        ConfigureMySql(optionsBuilder, ConnectionStringFromEnvironment());
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ConfigureTestingPlanning(modelBuilder);
        ConfigureStudyProgramDisciplines(modelBuilder);
        modelBuilder
            .UseCollation("utf8mb4_0900_ai_ci")
            .HasCharSet("utf8mb4");

        modelBuilder.Entity<Department>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("departments");

            entity.HasIndex(e => e.FacultyId, "faculty_id");

            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.FacultyId).HasColumnName("faculty_id");
            entity.Property(e => e.Name)
                .HasMaxLength(255)
                .HasColumnName("name");

            entity.HasOne(d => d.Faculty).WithMany(p => p.Departments)
                .HasForeignKey(d => d.FacultyId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("departments_ibfk_1");
        });

        modelBuilder.Entity<Discipline>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("disciplines");

            entity.HasIndex(e => e.DepartmentId, "department_id");

            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.DepartmentId).HasColumnName("department_id");
            entity.Property(e => e.Name)
                .HasMaxLength(255)
                .HasColumnName("name");

            entity.HasOne(d => d.Department).WithMany(p => p.Disciplines)
                .HasForeignKey(d => d.DepartmentId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("disciplines_ibfk_1");
        });

        modelBuilder.Entity<DisciplineTeacher>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("discipline_teacher");

            entity.HasIndex(e => e.DisciplineId, "discipline_id");

            entity.HasIndex(e => e.ResponsibleTeacherId, "responsible_teacher_id");

            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.DisciplineId).HasColumnName("discipline_id");
            entity.Property(e => e.ResponsibleTeacherId).HasColumnName("responsible_teacher_id");

            entity.HasOne(d => d.Discipline).WithMany(p => p.DisciplineTeachers)
                .HasForeignKey(d => d.DisciplineId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("discipline_teacher_ibfk_1");

            entity.HasOne(d => d.ResponsibleTeacher).WithMany(p => p.DisciplineTeachers)
                .HasForeignKey(d => d.ResponsibleTeacherId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("discipline_teacher_ibfk_2");
        });

        modelBuilder.Entity<Faculty>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("faculties");

            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.FacultyName)
                .HasMaxLength(255)
                .HasColumnName("faculty_name");
        });

        modelBuilder.Entity<Report>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("reports");

            entity.HasIndex(e => e.DisciplineId, "discipline_id");

            entity.HasIndex(e => e.TeacherId, "teacher_id");

            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.AllDone).HasColumnName("all_done");
            entity.Property(e => e.DisciplineId).HasColumnName("discipline_id");
            entity.Property(e => e.DoneInElectronicForm).HasColumnName("done_in_electronic_form");
            entity.Property(e => e.DoneInPaperForm).HasColumnName("done_in_paper_form");
            entity.Property(e => e.FilePath)
                .HasMaxLength(255)
                .HasColumnName("file_path");
            entity.Property(e => e.IsCorrect).HasColumnName("is_correct");
            entity.Property(e => e.ResultOfAttestation)
                .HasColumnType("text")
                .HasColumnName("result_of_attestation");
            entity.Property(e => e.AssessmentType)
                .HasMaxLength(20)
                .HasColumnName("assessment_type");
            entity.Property(e => e.TeacherId).HasColumnName("teacher_id");
            entity.Property(e => e.FileName)
                .HasMaxLength(255)
                .HasColumnName("file_name");
            entity.Property(e => e.UploadedAt).HasColumnName("uploaded_at");
            entity.Property(e => e.Status)
                .HasConversion<string>()
                .HasMaxLength(20)
                .HasColumnName("status");
            entity.Property(e => e.ReviewComment)
                .HasMaxLength(1000)
                .HasColumnName("review_comment");
            entity.Property(e => e.ReviewedAt).HasColumnName("reviewed_at");
            entity.Property(e => e.ReviewedByUserId).HasColumnName("reviewed_by_user_id");

            entity.HasIndex(e => e.Status, "reports_status");

            entity.HasOne<User>().WithMany()
                .HasForeignKey(d => d.ReviewedByUserId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("reports_reviewed_by_fk");

            entity.HasOne(d => d.Discipline).WithMany(p => p.Reports)
                .HasForeignKey(d => d.DisciplineId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("reports_ibfk_1");

            entity.HasOne(d => d.Teacher).WithMany(p => p.Reports)
                .HasForeignKey(d => d.TeacherId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("reports_ibfk_2");
        });

        modelBuilder.Entity<ReportAssessmentResult>(entity =>
        {
            entity.HasKey(e => new { e.ReportId, e.StudentNumber }).HasName("PRIMARY");
            entity.ToTable("report_assessment_results");

            entity.Property(e => e.ReportId).HasColumnName("report_id");
            entity.Property(e => e.StudentNumber).HasColumnName("student_number");
            entity.Property(e => e.StudentName)
                .HasMaxLength(255)
                .HasColumnName("student_name");
            entity.Property(e => e.AssessmentValue)
                .HasMaxLength(100)
                .HasColumnName("assessment_value");

            entity.HasOne(e => e.Report)
                .WithMany(e => e.AssessmentResults)
                .HasForeignKey(e => e.ReportId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("report_assessment_results_report_fk");
        });

        modelBuilder.Entity<AnalyticalReportDocument>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");
            entity.ToTable("analytical_report_documents");
            entity.HasIndex(e => new { e.FacultyId, e.SemesterId, e.CreatedAt },
                "ix_analytical_report_documents_scope_created");

            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.SemesterId).HasColumnName("semester_id");
            entity.Property(e => e.FacultyId).HasColumnName("faculty_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.FileKey).HasMaxLength(1024).HasColumnName("file_key");
            entity.Property(e => e.FileName).HasMaxLength(255).HasColumnName("file_name");
            entity.Property(e => e.GroupCount).HasColumnName("group_count");
            entity.Property(e => e.StudentCount).HasColumnName("student_count");
            entity.Property(e => e.AggregateDataJson).HasColumnType("longtext").HasColumnName("aggregate_data_json");

            entity.HasOne<Semester>().WithMany()
                .HasForeignKey(e => e.SemesterId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("analytical_report_documents_semester_fk");
            entity.HasOne<Faculty>().WithMany()
                .HasForeignKey(e => e.FacultyId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("analytical_report_documents_faculty_fk");
        });


        modelBuilder.Entity<Role>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("roles");

            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.RoleName)
                .HasMaxLength(255)
                .HasColumnName("role_name");
        });

        modelBuilder.Entity<EmployeeRightsRequest>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();

            entity.HasOne(e => e.User)
                  .WithMany(e => e.EmployeeRightsRequests)
                  .HasForeignKey(e => e.UserId)
                  .IsRequired()
                  .OnDelete(DeleteBehavior.Cascade);

            entity.Property(e => e.UserId).HasColumnName("user_id");

            entity.Property(e => e.FullName)
                .HasMaxLength(255)
                .HasColumnName("full_name");

            entity.Property(e => e.StructuralDivision)
                .HasMaxLength(255)
                .HasColumnName("structural_division");

            entity.Property(e => e.JobName)
                .HasMaxLength(255)
                .HasColumnName("job_name");

            entity.Property(e => e.JobStart)
                .HasColumnName("job_start");

            entity.Property(e => e.JobEnd)
                .HasColumnName("job_end");

            entity.Property(e => e.IsActive)
                .HasColumnName("is_active");

            entity.Property(e => e.CategoryName)
                .HasMaxLength(255)
                .HasColumnName("category_name");

            entity.Property(e => e.UpdatedAt)
                .HasColumnName("updated_at");

            entity.Property(e => e.CreatedAt)
                .HasColumnName("created_at");
        });

        modelBuilder.Entity<RecommendationHistory>(entity =>
        {
            entity.ToTable("recommendation_history");
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();

            entity.Property(e => e.UserId)
                .HasMaxLength(255)
                .HasColumnName("user_id");

            entity.Property(e => e.RecommendedAt)
            .HasDefaultValueSql("CURRENT_TIMESTAMP(6)")
            .HasColumnName("recommended_at");

            entity.Property(e => e.SemesterId)
            .HasColumnName("semester_id");

            entity.Property(e => e.StudyGroupId)
            .HasColumnName("study_group_id");
        });
        
        modelBuilder.Entity<ScheduleDocument>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("schedule_documents");

            entity.HasIndex(e => new { e.FacultyId, e.SemesterId }, "schedule_documents_faculty_semester").IsUnique();
            entity.HasIndex(e => e.Status, "schedule_documents_status");

            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.FacultyId).HasColumnName("faculty_id");
            entity.Property(e => e.SemesterId).HasColumnName("semester_id");
            entity.Property(e => e.FileKey)
                .HasMaxLength(255)
                .HasColumnName("file_key");
            entity.Property(e => e.FileName)
                .HasMaxLength(255)
                .HasColumnName("file_name");
            entity.Property(e => e.FileSize).HasColumnName("file_size");
            entity.Property(e => e.UploadedAt).HasColumnName("uploaded_at");
            entity.Property(e => e.UploadedByUserId).HasColumnName("uploaded_by_user_id");
            entity.Property(e => e.Status)
                .HasConversion<string>()
                .HasMaxLength(20)
                .HasColumnName("status");
            entity.Property(e => e.ReviewComment)
                .HasMaxLength(1000)
                .HasColumnName("review_comment");
            entity.Property(e => e.ReviewedAt).HasColumnName("reviewed_at");
            entity.Property(e => e.ReviewedByUserId).HasColumnName("reviewed_by_user_id");

            entity.HasOne(d => d.Faculty).WithMany()
                .HasForeignKey(d => d.FacultyId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("schedule_documents_faculty_fk");

            entity.HasOne(d => d.Semester).WithMany()
                .HasForeignKey(d => d.SemesterId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("schedule_documents_semester_fk");

            entity.HasOne<User>().WithMany()
                .HasForeignKey(d => d.UploadedByUserId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("schedule_documents_uploaded_by_fk");

            entity.HasOne<User>().WithMany()
                .HasForeignKey(d => d.ReviewedByUserId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("schedule_documents_reviewed_by_fk");
        });

        modelBuilder.Entity<OrderNumberSequence>(entity =>
        {
            entity.ToTable("order_number_sequence");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(e => e.LastNumber).HasColumnName("last_number");
            entity.HasData(new OrderNumberSequence { Id = 1, LastNumber = 0 });
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("orders", table => table.HasCheckConstraint(
                "CK_orders_status", "`status` IN ('draft', 'project', 'issued')"));

            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.Number)
                .HasMaxLength(50)
                .HasColumnName("number");
            entity.HasIndex(e => e.Number).IsUnique();
            entity.Property(e => e.CreationToken).HasColumnName("creation_token").HasMaxLength(32);
            entity.HasIndex(e => e.CreationToken).IsUnique();
            entity.Property(e => e.Name)
                .HasMaxLength(255)
                .HasColumnName("name");
            entity.Property(e => e.OrderDate).HasColumnName("order_date");
            entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(16)
                .HasDefaultValue("issued").IsRequired();
            entity.Property(e => e.SemesterId).HasColumnName("semester_id");
            entity.Property(e => e.GroupId).HasColumnName("group_id");
            entity.Property(e => e.EducationControlDepartmentHead)
                .HasMaxLength(200)
                .HasColumnName("education_control_department_head");
            entity.Property(e => e.EducationalMethodicalCenterHead)
                .HasMaxLength(200)
                .HasColumnName("educational_methodical_center_head");
            entity.Property(e => e.InspectionSummaryDeadline).HasColumnName("inspection_summary_deadline");
            entity.Property(e => e.SurveySummaryDeadline).HasColumnName("survey_summary_deadline");
            entity.Property(e => e.PaperReportDeadline).HasColumnName("paper_report_deadline");
            entity.Property(e => e.RequiresPaperReports).HasColumnName("requires_paper_reports").HasDefaultValue(true);
            entity.Property(e => e.ElectronicReportDeadline).HasColumnName("electronic_report_deadline");
            entity.Property(e => e.TestingStartDate).HasColumnName("testing_start_date");
            entity.Property(e => e.TestingEndDate).HasColumnName("testing_end_date");
            entity.Property(e => e.SurveyStartDate).HasColumnName("survey_start_date");
            entity.Property(e => e.SurveyEndDate).HasColumnName("survey_end_date");
            entity.Property(e => e.PreparationStartDate).HasColumnName("preparation_start_date");
            entity.Property(e => e.PreparationEndDate).HasColumnName("preparation_end_date");
            entity.Property(e => e.ResultsProcessingStartDate).HasColumnName("results_processing_start_date");
            entity.Property(e => e.TestingStageStartDate).HasColumnName("testing_stage_start_date");
            entity.Property(e => e.TestingStageEndDate).HasColumnName("testing_stage_end_date");
            entity.Property(e => e.OnlineSeminarDate).HasColumnName("online_seminar_date");
            entity.Property(e => e.FileKey)
                .HasMaxLength(255)
                .HasColumnName("file_key");
            entity.Property(e => e.FileSize).HasColumnName("file_size");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.CreatedByUserId).HasColumnName("created_by_user_id");

            entity.HasOne(d => d.Semester).WithMany()
                .HasForeignKey(d => d.SemesterId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("orders_semester_fk");

            entity.HasOne(d => d.Group).WithMany()
                .HasForeignKey(d => d.GroupId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("orders_group_fk");

            entity.HasOne<User>().WithMany()
                .HasForeignKey(d => d.CreatedByUserId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("orders_created_by_fk");
        });

        modelBuilder.Entity<Semester>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("semesters", table => table.HasCheckConstraint("CK_semesters_student_list_period",
                "(`student_list_formation_start_date` IS NULL AND `student_list_formation_end_date` IS NULL) OR "
                + "(`student_list_formation_start_date` IS NOT NULL AND `student_list_formation_end_date` IS NOT NULL "
                + "AND `student_list_formation_end_date` >= `student_list_formation_start_date`)"));

            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.SemesterYear).HasColumnName("semester_year");
            entity.Property(e => e.SemesterPart).HasColumnName("semester_part");
            entity.Property(e => e.YearPart).HasColumnName("year_part");
            entity.Property(e => e.StudentListFormationStartDate).HasColumnName("student_list_formation_start_date").HasColumnType("date");
            entity.Property(e => e.StudentListFormationEndDate).HasColumnName("student_list_formation_end_date").HasColumnType("date");
        });

        modelBuilder.Entity<Status>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("statuses");

            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.StatusName)
                .HasMaxLength(255)
                .HasColumnName("status_name");
        });

        modelBuilder.Entity<Student>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("students");

            entity.HasIndex(e => e.GroupId, "group_id");

            entity.HasIndex(e => e.UserId, "user_id");

            // Нет свойств - name, year, status
            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.GroupId).HasColumnName("group_id");
            entity.Property(e => e.UserId).HasColumnName("user_id");

            entity.HasOne(d => d.Group).WithMany(p => p.Students)
                .HasForeignKey(d => d.GroupId)
                .HasConstraintName("students_ibfk_2");

            entity.HasOne(d => d.User).WithMany(p => p.Students)
                .HasForeignKey(d => d.UserId)
                .HasConstraintName("students_ibfk_1");
        });

        modelBuilder.Entity<StudyGroup>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("study_groups");

            entity.HasIndex(e => e.StudyProgramId, "study_program_id");

            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.GroupNumber)
                .HasMaxLength(50)
                .HasColumnName("group_number");
            entity.Property(e => e.StudyProgramId).HasColumnName("study_program_id");
            // Добавить group_status
            entity.HasOne(d => d.StudyProgram).WithMany(p => p.StudyGroups)
                .HasForeignKey(d => d.StudyProgramId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("study_groups_ibfk_1");
        });

        // Добавить group_discipline

        modelBuilder.Entity<StudyProgram>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("study_programs");

            entity.HasIndex(e => e.DepartmentId, "department_id");

            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.CypherOfTheDirection)
                .HasMaxLength(255)
                .HasColumnName("cypher_of_the_direction");
            entity.Property(e => e.DepartmentId).HasColumnName("department_id");
            entity.Property(e => e.Name)
                .HasMaxLength(255)
                .HasColumnName("name");

            entity.HasOne(d => d.Department).WithMany(p => p.StudyPrograms)
                .HasForeignKey(d => d.DepartmentId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("study_programs_ibfk_1");
        });

        modelBuilder.Entity<Testing>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("testing");

            entity.HasIndex(e => e.DisciplineId, "discipline_id");

            entity.HasIndex(e => e.GroupId, "group_id");

            entity.HasIndex(e => e.ReportId, "report_id");

            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.DisciplineId).HasColumnName("discipline_id");
            entity.Property(e => e.GroupId).HasColumnName("group_id");
            entity.Property(e => e.ReportId).HasColumnName("report_id");
            entity.Property(e => e.SemesterId).HasColumnName("semester_id");
            entity.Property(e => e.ResultOfTesting)
                .HasColumnType("text")
                .HasColumnName("result_of_testing");
            entity.Property(e => e.ScheduledDate).HasColumnName("scheduled_date");
            entity.Property(e => e.ScheduledTime)
                .HasColumnType("time")
                .HasColumnName("scheduled_time");
            entity.Property(e => e.ScheduledPair).HasColumnName("scheduled_pair");
            entity.Property(e => e.SelectionPeriodStart)
                .HasColumnType("date")
                .HasColumnName("selection_period_start");
            entity.Property(e => e.SelectionPeriodEnd)
                .HasColumnType("date")
                .HasColumnName("selection_period_end");
            entity.Property(e => e.RecommendedDate)
                .HasColumnType("date")
                .HasColumnName("recommended_date");
            entity.Property(e => e.RecommendedPair).HasColumnName("recommended_pair");
            entity.Property(e => e.ExternalRequestSentAt)
                .HasColumnType("datetime(6)")
                .HasColumnName("external_request_sent_at");
            entity.Property(e => e.Room)
                .HasMaxLength(255)
                .HasColumnName("room");
            entity.Property(e => e.LmsUrl)
                .HasMaxLength(2048)
                .HasColumnName("lms_url");
            entity.Property(e => e.IsInPerson).HasColumnName("is_in_person");
            entity.Property(e => e.Status)
                .HasMaxLength(50)
                .HasColumnName("status");

            entity.HasOne(d => d.Group).WithMany(p => p.Testings)
                .HasForeignKey(d => d.GroupId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("testing_ibfk_1");
            
            entity.HasOne(d => d.Discipline).WithMany(p => p.Testings)
                .HasForeignKey(d => d.DisciplineId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("testing_ibfk_2");

            entity.HasOne(d => d.Report).WithMany(p => p.Testings)
                .HasForeignKey(d => d.ReportId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("testing_ibfk_3");
            
            entity.HasOne<Semester>().WithMany()
                .HasForeignKey(d => d.SemesterId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("testing_ibfk_4");
        });

        modelBuilder.Entity<TestingStudentResult>(entity =>
        {
            entity.HasKey(e => new { e.TestingId, e.StudentNumber }).HasName("PRIMARY");
            entity.ToTable("testing_student_results");

            entity.Property(e => e.TestingId).HasColumnName("testing_id");
            entity.Property(e => e.StudentNumber).HasColumnName("student_number");
            entity.Property(e => e.StudentName)
                .HasMaxLength(255)
                .HasColumnName("student_name");
            entity.Property(e => e.ResultValue)
                .HasMaxLength(100)
                .HasColumnName("result_value");
            entity.Property(e => e.SourceSystem)
                .HasMaxLength(32)
                .HasColumnName("source_system");
            entity.Property(e => e.RetrievedAt)
                .HasColumnType("datetime(6)")
                .HasColumnName("retrieved_at");

            entity.HasOne(e => e.Testing)
                .WithMany(e => e.StudentResults)
                .HasForeignKey(e => e.TestingId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("testing_student_results_testing_fk");
        });

        modelBuilder.Entity<TestingTeacherApproval>(entity =>
        {
            entity.HasKey(e => new { e.TestingId, e.TeacherId }).HasName("PRIMARY");
            entity.ToTable("testing_teacher_approval");
            entity.HasIndex(e => e.TeacherId, "teacher_id");
            entity.Property(e => e.TestingId).HasColumnName("testing_id");
            entity.Property(e => e.TeacherId).HasColumnName("teacher_id");
            entity.Property(e => e.Status).HasMaxLength(20).HasColumnName("status");
            entity.Property(e => e.Comment).HasMaxLength(1000).HasColumnName("comment");
            entity.Property(e => e.RespondedAt).HasColumnName("responded_at");
            entity.HasOne<Testing>().WithMany()
                .HasForeignKey(e => e.TestingId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<User>().WithMany()
                .HasForeignKey(e => e.TeacherId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<WorkflowNotification>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");
            entity.ToTable("workflow_notifications");
            entity.HasIndex(e => e.RecipientUserId, "recipient_user_id");
            entity.HasIndex(e => e.RecipientDepartmentId, "recipient_department_id");
            entity.HasIndex(e => new { e.RecipientUserId, e.ReadAt, e.CreatedAt }, "ix_workflow_notifications_user_read_created");
            entity.HasIndex(e => new { e.RecipientDepartmentId, e.ReadAt, e.CreatedAt }, "ix_workflow_notifications_department_read_created");
            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.RecipientUserId).HasColumnName("recipient_user_id");
            entity.Property(e => e.RecipientDepartmentId).HasColumnName("recipient_department_id");
            entity.Property(e => e.TestingId).HasColumnName("testing_id");
            entity.Property(e => e.Type).HasMaxLength(50).HasColumnName("type");
            entity.Property(e => e.Title).HasMaxLength(200).HasColumnName("title");
            entity.Property(e => e.Message).HasMaxLength(1000).HasColumnName("message");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.ReadAt).HasColumnName("read_at");
            entity.HasOne<User>().WithMany()
                .HasForeignKey(e => e.RecipientUserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Department>().WithMany()
                .HasForeignKey(e => e.RecipientDepartmentId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Testing>().WithMany()
                .HasForeignKey(e => e.TestingId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TestingChange>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");
            entity.ToTable("testing_changes");
            entity.HasIndex(e => new { e.TestingId, e.ChangedAt }, "ix_testing_changes_testing_changed");
            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.TestingId).HasColumnName("testing_id");
            entity.Property(e => e.Action).HasMaxLength(32).HasColumnName("action");
            entity.Property(e => e.PreviousValue).HasMaxLength(255).HasColumnName("previous_value");
            entity.Property(e => e.NewValue).HasMaxLength(255).HasColumnName("new_value");
            entity.Property(e => e.Reason).HasMaxLength(1000).HasColumnName("reason");
            entity.Property(e => e.ChangedByUserId).HasColumnName("changed_by_user_id");
            entity.Property(e => e.ChangedByName).HasMaxLength(255).HasColumnName("changed_by_name");
            entity.Property(e => e.ChangedAt).HasColumnName("changed_at");
            entity.HasOne<Testing>().WithMany()
                .HasForeignKey(e => e.TestingId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AuditLogEntry>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");
            entity.ToTable("audit_logs");
            entity.HasIndex(e => e.CreatedAt, "ix_audit_logs_created");
            entity.HasIndex(e => new { e.ActorUserId, e.CreatedAt }, "ix_audit_logs_actor_created");
            entity.HasIndex(e => new { e.EntityType, e.EntityId }, "ix_audit_logs_entity");
            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.ActorUserId).HasColumnName("actor_user_id");
            entity.Property(e => e.ActorName).HasMaxLength(255).HasColumnName("actor_name");
            entity.Property(e => e.ActorRole).HasMaxLength(255).HasColumnName("actor_role");
            entity.Property(e => e.Action).HasMaxLength(64).HasColumnName("action");
            entity.Property(e => e.EntityType).HasMaxLength(64).HasColumnName("entity_type");
            entity.Property(e => e.EntityId).HasMaxLength(64).HasColumnName("entity_id");
            entity.Property(e => e.EntityLabel).HasMaxLength(255).HasColumnName("entity_label");
            entity.Property(e => e.PreviousState).HasMaxLength(2000).HasColumnName("previous_state");
            entity.Property(e => e.NewState).HasMaxLength(2000).HasColumnName("new_state");
            entity.Property(e => e.Reason).HasMaxLength(1000).HasColumnName("reason");
            entity.Property(e => e.IpAddress).HasMaxLength(64).HasColumnName("ip_address");
        });

        modelBuilder.Entity<SystemLogEntry>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");
            entity.ToTable("system_logs");
            entity.HasIndex(e => e.CreatedAt, "ix_system_logs_created");
            entity.HasIndex(e => new { e.Level, e.CreatedAt }, "ix_system_logs_level_created");
            entity.HasIndex(e => e.TraceId, "ix_system_logs_trace");
            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.Level).HasMaxLength(16).HasColumnName("level");
            entity.Property(e => e.Service).HasMaxLength(128).HasColumnName("service");
            entity.Property(e => e.Category).HasMaxLength(255).HasColumnName("category");
            entity.Property(e => e.Message).HasMaxLength(2000).HasColumnName("message");
            entity.Property(e => e.TraceId).HasMaxLength(64).HasColumnName("trace_id");
            entity.Property(e => e.Details).HasColumnType("text").HasColumnName("details");
            entity.Property(e => e.RequestMethod).HasMaxLength(16).HasColumnName("request_method");
            entity.Property(e => e.RequestPath).HasMaxLength(512).HasColumnName("request_path");
        });

        modelBuilder.Entity<SystemSettings>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");
            entity.ToTable("system_settings");
            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(e => e.SupportEmail).HasMaxLength(255).HasColumnName("support_email");
            entity.Property(e => e.SupportPhone).HasMaxLength(32).HasColumnName("support_phone");
            entity.Property(e => e.WelcomeText).HasColumnType("text").HasColumnName("welcome_text");
            entity.Property(e => e.AccessRequestInstructions).HasColumnType("text").HasColumnName("access_request_instructions");
            entity.Property(e => e.NotificationTemplate).HasColumnType("text").HasColumnName("notification_template");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            entity.Property(e => e.UpdatedByUserId).HasColumnName("updated_by_user_id");
            entity.Property(e => e.UpdatedByName).HasMaxLength(255).HasColumnName("updated_by_name");
        });

        modelBuilder.Entity<UserRoleChange>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");
            entity.ToTable("user_role_changes");
            entity.HasIndex(e => new { e.UserId, e.ChangedAt }, "ix_user_role_changes_user_changed");
            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.UserId).HasColumnName("user_id");
            entity.Property(e => e.PreviousRoles).HasMaxLength(500).HasColumnName("previous_roles");
            entity.Property(e => e.NewRoles).HasMaxLength(500).HasColumnName("new_roles");
            entity.Property(e => e.Reason).HasMaxLength(1000).HasColumnName("reason");
            entity.Property(e => e.ChangedByUserId).HasColumnName("changed_by_user_id");
            entity.Property(e => e.ChangedByName).HasMaxLength(255).HasColumnName("changed_by_name");
            entity.Property(e => e.ChangedAt).HasColumnName("changed_at");
            entity.HasOne<User>().WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("users");

            entity.HasIndex(e => e.Email, "email").IsUnique();

            entity.HasIndex(e => e.FacultyId, "faculty_id");

            entity.HasIndex(e => e.StatusId, "status_id");

            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.ExternalId)
                .HasMaxLength(255)
                .HasColumnName("external_id");
            entity.Property(e => e.Name)
                .HasMaxLength(255)
                .HasColumnName("name");
            entity.Property(e => e.Email)
                .HasMaxLength(255)
                .HasColumnName("email");
            entity.Property(e => e.Password)
                .HasMaxLength(255)
                .HasColumnName("password");
            entity.Property(e => e.StatusId).HasColumnName("status_id");
            entity.Property(e => e.FacultyId).HasColumnName("faculty_id");
            entity.Property(e => e.DepartmentId).HasColumnName("department_id");
            entity.Property(e => e.LastLoginAt).HasColumnName("last_login_at");
            entity.HasIndex(e => e.DepartmentId, "users_department_id");

            entity.HasOne(d => d.Department).WithMany()
                .HasForeignKey(d => d.DepartmentId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("users_department_fk");

            entity.HasOne(d => d.Faculty).WithMany(p => p.Users)
                .HasForeignKey(d => d.FacultyId)
                .HasConstraintName("users_ibfk_2");

            entity.HasOne(d => d.Status).WithMany(p => p.Users)
                .HasForeignKey(d => d.StatusId)
                .HasConstraintName("users_ibfk_1");
        });

        modelBuilder.Entity<UserRole>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("user_role");

            entity.HasIndex(e => e.RoleId, "role_id");

            entity.HasIndex(e => e.UserId, "user_id");

            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.RoleId).HasColumnName("role_id");
            entity.Property(e => e.UserId).HasColumnName("user_id");

            entity.HasOne(d => d.Role).WithMany(p => p.UserRoles)
                .HasForeignKey(d => d.RoleId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("user_role_ibfk_2");

            entity.HasOne(d => d.User).WithMany(p => p.UserRoles)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("user_role_ibfk_1");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
