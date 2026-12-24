using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KnowledgeApp.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class OrderProjectRegistration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_orders_status",
                table: "orders");

            migrationBuilder.AlterColumn<DateOnly>(
                name: "order_date",
                table: "orders",
                type: "date",
                nullable: true,
                oldClrType: typeof(DateOnly),
                oldType: "date");

            migrationBuilder.AddCheckConstraint(
                name: "CK_orders_status",
                table: "orders",
                sql: "`status` IN ('draft', 'project', 'issued')");

            // Прежнее одобрение без номера уже запустило планирование.
            migrationBuilder.Sql("""
                UPDATE orders SET status = 'project'
                WHERE status = 'issued' AND NULLIF(TRIM(number), '') IS NULL
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE orders
                SET order_date = COALESCE(order_date, DATE(created_at)),
                    status = IF(status = 'project', 'issued', status)
                WHERE status = 'project' OR order_date IS NULL
                """);

            migrationBuilder.DropCheckConstraint(
                name: "CK_orders_status",
                table: "orders");

            migrationBuilder.AlterColumn<DateOnly>(
                name: "order_date",
                table: "orders",
                type: "date",
                nullable: false,
                oldClrType: typeof(DateOnly),
                oldType: "date",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_orders_status",
                table: "orders",
                sql: "`status` IN ('draft', 'issued')");
        }
    }
}
