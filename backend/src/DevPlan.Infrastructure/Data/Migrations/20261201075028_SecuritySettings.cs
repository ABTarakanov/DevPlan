using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DevPlan.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class SecuritySettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "security_setting_changes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    changed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    setting = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    from_value = table.Column<bool>(type: "boolean", nullable: false),
                    to_value = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_security_setting_changes", x => x.id);
                    table.ForeignKey(
                        name: "fk_security_setting_changes_users_changed_by",
                        column: x => x.changed_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "security_settings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    two_factor_required = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_security_settings", x => x.id);
                });

            migrationBuilder.InsertData(
                table: "security_settings",
                columns: new[] { "id", "two_factor_required", "updated_at" },
                values: new object[] { new Guid("6f1d6a4e-2c3b-4f0e-9a51-3d2b7c8e1f00"), true, new DateTimeOffset(new DateTime(2026, 12, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) });

            migrationBuilder.CreateIndex(
                name: "ix_security_setting_changes_changed_at",
                table: "security_setting_changes",
                column: "changed_at");

            migrationBuilder.CreateIndex(
                name: "ix_security_setting_changes_changed_by",
                table: "security_setting_changes",
                column: "changed_by");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "security_setting_changes");

            migrationBuilder.DropTable(
                name: "security_settings");
        }
    }
}
