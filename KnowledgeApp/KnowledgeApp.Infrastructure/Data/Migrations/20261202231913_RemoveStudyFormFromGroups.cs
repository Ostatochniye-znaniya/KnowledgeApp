using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KnowledgeApp.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemoveStudyFormFromGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_study_groups_study_form",
                table: "study_groups");

            migrationBuilder.DropColumn(
                name: "study_form",
                table: "study_groups");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "study_form",
                table: "study_groups",
                type: "varchar(16)",
                maxLength: 16,
                nullable: true,
                collation: "utf8mb4_0900_ai_ci")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddCheckConstraint(
                name: "CK_study_groups_study_form",
                table: "study_groups",
                sql: "`study_form` IN ('full_time', 'part_time', 'correspondence')");
        }
    }
}
