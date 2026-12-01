using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DevPlan.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class TwoFactorDefaultOff : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<bool>(
                name: "two_factor_required",
                table: "security_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false,
                oldClrType: typeof(bool),
                oldType: "boolean",
                oldDefaultValue: true);

            // Меняем только строку, которую никто не трогал с момента сида: явный выбор
            // администратора (updated_at уже другое) миграция не перезаписывает.
            migrationBuilder.Sql(
                "UPDATE security_settings SET two_factor_required = FALSE " +
                "WHERE two_factor_required = TRUE AND updated_at = TIMESTAMPTZ '2026-12-01 00:00:00+00';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<bool>(
                name: "two_factor_required",
                table: "security_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true,
                oldClrType: typeof(bool),
                oldType: "boolean",
                oldDefaultValue: false);

            migrationBuilder.Sql(
                "UPDATE security_settings SET two_factor_required = TRUE " +
                "WHERE two_factor_required = FALSE AND updated_at = TIMESTAMPTZ '2026-12-01 00:00:00+00';");
        }
    }
}
