using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DevPlan.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AuditRetentionDailyMetrics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "retention_alerts_months",
                table: "organizations",
                type: "integer",
                nullable: false,
                defaultValue: 12);

            migrationBuilder.AddColumn<int>(
                name: "retention_audit_months",
                table: "organizations",
                type: "integer",
                nullable: false,
                defaultValue: 24);

            migrationBuilder.AddColumn<int>(
                name: "retention_commits_months",
                table: "organizations",
                type: "integer",
                nullable: false,
                defaultValue: 24);

            migrationBuilder.AddColumn<int>(
                name: "retention_daily_metrics_months",
                table: "organizations",
                type: "integer",
                nullable: false,
                defaultValue: 36);

            migrationBuilder.AddColumn<int>(
                name: "retention_forecast_months",
                table: "organizations",
                type: "integer",
                nullable: false,
                defaultValue: 24);

            migrationBuilder.AddColumn<int>(
                name: "retention_ingest_days",
                table: "organizations",
                type: "integer",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AddColumn<int>(
                name: "retention_sessions_months",
                table: "organizations",
                type: "integer",
                nullable: false,
                defaultValue: 24);

            migrationBuilder.AddColumn<int>(
                name: "retention_turns_days",
                table: "organizations",
                type: "integer",
                nullable: false,
                defaultValue: 90);

            migrationBuilder.CreateTable(
                name: "audit_log",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    action = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    entity_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    entity_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    before = table.Column<string>(type: "text", nullable: true),
                    after = table.Column<string>(type: "text", nullable: true),
                    ip = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_log", x => x.id);
                    table.ForeignKey(
                        name: "fk_audit_log_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_audit_log_users_actor_id",
                        column: x => x.actor_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "daily_metrics",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    stage_id = table.Column<Guid>(type: "uuid", nullable: true),
                    work_date = table.Column<DateOnly>(type: "date", nullable: false),
                    active_seconds = table.Column<double>(type: "double precision", nullable: false),
                    wait_seconds = table.Column<double>(type: "double precision", nullable: false),
                    break_seconds = table.Column<double>(type: "double precision", nullable: false),
                    manual_minutes = table.Column<int>(type: "integer", nullable: false),
                    tokens_input = table.Column<long>(type: "bigint", nullable: false),
                    tokens_output = table.Column<long>(type: "bigint", nullable: false),
                    tokens_cache_creation = table.Column<long>(type: "bigint", nullable: false),
                    tokens_cache_read = table.Column<long>(type: "bigint", nullable: false),
                    sessions = table.Column<int>(type: "integer", nullable: false),
                    turns = table.Column<int>(type: "integer", nullable: false),
                    commits = table.Column<int>(type: "integer", nullable: false),
                    computed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_daily_metrics", x => x.id);
                    table.ForeignKey(
                        name: "fk_daily_metrics_projects_project_id",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_daily_metrics_stages_stage_id",
                        column: x => x.stage_id,
                        principalTable: "stages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_daily_metrics_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.UpdateData(
                table: "organizations",
                keyColumn: "id",
                keyValue: new Guid("0f1e2d3c-4b5a-6978-8796-a5b4c3d2e1f0"),
                columns: new[] { "retention_alerts_months", "retention_audit_months", "retention_commits_months", "retention_daily_metrics_months", "retention_forecast_months", "retention_ingest_days", "retention_sessions_months", "retention_turns_days" },
                values: new object[] { 12, 24, 24, 36, 24, 30, 24, 90 });

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_action_created_at",
                table: "audit_log",
                columns: new[] { "action", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_actor_id_created_at",
                table: "audit_log",
                columns: new[] { "actor_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_created_at",
                table: "audit_log",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_entity_type_entity_id",
                table: "audit_log",
                columns: new[] { "entity_type", "entity_id" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_organization_id",
                table: "audit_log",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "ix_daily_metrics_project_id_work_date",
                table: "daily_metrics",
                columns: new[] { "project_id", "work_date" });

            migrationBuilder.CreateIndex(
                name: "ix_daily_metrics_stage_id_work_date",
                table: "daily_metrics",
                columns: new[] { "stage_id", "work_date" });

            migrationBuilder.CreateIndex(
                name: "ix_daily_metrics_user_id_work_date",
                table: "daily_metrics",
                columns: new[] { "user_id", "work_date" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit_log");

            migrationBuilder.DropTable(
                name: "daily_metrics");

            migrationBuilder.DropColumn(
                name: "retention_alerts_months",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "retention_audit_months",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "retention_commits_months",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "retention_daily_metrics_months",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "retention_forecast_months",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "retention_ingest_days",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "retention_sessions_months",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "retention_turns_days",
                table: "organizations");
        }
    }
}
