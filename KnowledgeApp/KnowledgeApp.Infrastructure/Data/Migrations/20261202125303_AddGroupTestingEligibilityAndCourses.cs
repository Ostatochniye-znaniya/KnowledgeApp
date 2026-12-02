using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KnowledgeApp.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGroupTestingEligibilityAndCourses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "education_level",
                table: "study_groups",
                type: "varchar(16)",
                maxLength: 16,
                nullable: true,
                collation: "utf8mb4_0900_ai_ci")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "study_form",
                table: "study_groups",
                type: "varchar(16)",
                maxLength: 16,
                nullable: true,
                collation: "utf8mb4_0900_ai_ci")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<int>(
                name: "course",
                table: "group_participation_decisions",
                type: "int",
                nullable: true);

            // Сохраняем старые решения, когда курс можно восстановить по группе и семестру решения.
            migrationBuilder.Sql("""
                UPDATE group_participation_decisions d
                JOIN semesters s ON s.id = d.semester_id
                JOIN study_groups g ON g.id = COALESCE(d.selected_group_id, d.recommended_group_id)
                SET d.course = s.semester_year - CASE WHEN s.semester_part = 1 THEN 1 ELSE 0 END
                    - 2000 - CAST(LEFT(TRIM(g.group_number), 2) AS SIGNED) + 1
                WHERE TRIM(g.group_number) REGEXP '^[0-9]{3}-[0-9]{3,4}$'
                    AND s.semester_year - CASE WHEN s.semester_part = 1 THEN 1 ELSE 0 END
                    >= 2000 + CAST(LEFT(TRIM(g.group_number), 2) AS SIGNED);
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_study_groups_education_level",
                table: "study_groups",
                sql: "`education_level` IN ('bachelor', 'specialist', 'master')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_study_groups_study_form",
                table: "study_groups",
                sql: "`study_form` IN ('full_time', 'part_time', 'correspondence')");

            migrationBuilder.CreateIndex(
                name: "IX_group_participation_decisions_study_program_id_semester_id_c~",
                table: "group_participation_decisions",
                columns: new[] { "study_program_id", "semester_id", "course" },
                unique: true);

            migrationBuilder.DropIndex(
                name: "IX_group_participation_decisions_study_program_id_semester_id",
                table: "group_participation_decisions");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Старый индекс нельзя восстановить, если уже сохранены разные курсы профиля.
            // Проверку уникальности выполняем до удаления полей.
            migrationBuilder.CreateIndex(
                name: "IX_group_participation_decisions_study_program_id_semester_id",
                table: "group_participation_decisions",
                columns: new[] { "study_program_id", "semester_id" },
                unique: true);

            migrationBuilder.DropCheckConstraint(
                name: "CK_study_groups_education_level",
                table: "study_groups");

            migrationBuilder.DropCheckConstraint(
                name: "CK_study_groups_study_form",
                table: "study_groups");

            migrationBuilder.DropIndex(
                name: "IX_group_participation_decisions_study_program_id_semester_id_c~",
                table: "group_participation_decisions");
            migrationBuilder.DropColumn(
                name: "education_level",
                table: "study_groups");

            migrationBuilder.DropColumn(
                name: "study_form",
                table: "study_groups");

            migrationBuilder.DropColumn(
                name: "course",
                table: "group_participation_decisions");

        }
    }
}
