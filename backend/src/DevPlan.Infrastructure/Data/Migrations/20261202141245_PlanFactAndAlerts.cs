using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DevPlan.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class PlanFactAndAlerts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "agent_offline_hours",
                table: "organizations",
                type: "integer",
                nullable: false,
                defaultValue: 24);

            migrationBuilder.AddColumn<int>(
                name: "at_risk_days",
                table: "organizations",
                type: "integer",
                nullable: false,
                defaultValue: 7);

            migrationBuilder.AddColumn<int>(
                name: "idle_stage_days",
                table: "organizations",
                type: "integer",
                nullable: false,
                defaultValue: 3);

            migrationBuilder.AddColumn<decimal>(
                name: "plan_fact_critical_percent",
                table: "organizations",
                type: "numeric(9,2)",
                precision: 9,
                scale: 2,
                nullable: false,
                defaultValue: 130m);

            migrationBuilder.AddColumn<decimal>(
                name: "plan_fact_warning_percent",
                table: "organizations",
                type: "numeric(9,2)",
                precision: 9,
                scale: 2,
                nullable: false,
                defaultValue: 110m);

            migrationBuilder.AddColumn<long>(
                name: "token_spike_min_tokens",
                table: "organizations",
                type: "bigint",
                nullable: false,
                defaultValue: 1000000L);

            migrationBuilder.AddColumn<decimal>(
                name: "token_spike_multiplier",
                table: "organizations",
                type: "numeric(9,2)",
                precision: 9,
                scale: 2,
                nullable: false,
                defaultValue: 2.5m);

            migrationBuilder.CreateTable(
                name: "alerts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    severity = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    entity_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    acknowledged_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    acknowledged_by = table.Column<Guid>(type: "uuid", nullable: true),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    resolved_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_alerts", x => x.id);
                    table.ForeignKey(
                        name: "fk_alerts_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_alerts_users_acknowledged_by",
                        column: x => x.acknowledged_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_alerts_users_resolved_by",
                        column: x => x.resolved_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "forecast_snapshots",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    stage_id = table.Column<Guid>(type: "uuid", nullable: false),
                    snapshot_date = table.Column<DateOnly>(type: "date", nullable: false),
                    computed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    method = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    eta_date = table.Column<DateOnly>(type: "date", nullable: true),
                    beyond_horizon = table.Column<bool>(type: "boolean", nullable: false),
                    remaining_steps = table.Column<int>(type: "integer", nullable: true),
                    remaining_tokens = table.Column<long>(type: "bigint", nullable: true),
                    velocity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    confidence = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    health = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    explanation = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_forecast_snapshots", x => x.id);
                    table.ForeignKey(
                        name: "fk_forecast_snapshots_stages_stage_id",
                        column: x => x.stage_id,
                        principalTable: "stages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.UpdateData(
                table: "organizations",
                keyColumn: "id",
                keyValue: new Guid("0f1e2d3c-4b5a-6978-8796-a5b4c3d2e1f0"),
                columns: new[] { "agent_offline_hours", "at_risk_days", "idle_stage_days", "plan_fact_critical_percent", "plan_fact_warning_percent", "token_spike_min_tokens", "token_spike_multiplier" },
                values: new object[] { 24, 7, 3, 130m, 110m, 1000000L, 2.5m });

            migrationBuilder.CreateIndex(
                name: "ix_alerts_acknowledged_by",
                table: "alerts",
                column: "acknowledged_by");

            migrationBuilder.CreateIndex(
                name: "ix_alerts_entity_type_entity_id",
                table: "alerts",
                columns: new[] { "entity_type", "entity_id" });

            migrationBuilder.CreateIndex(
                name: "ix_alerts_organization_id_type_entity_id",
                table: "alerts",
                columns: new[] { "organization_id", "type", "entity_id" },
                unique: true,
                filter: "\"status\" <> 'Resolved'");

            migrationBuilder.CreateIndex(
                name: "ix_alerts_resolved_by",
                table: "alerts",
                column: "resolved_by");

            migrationBuilder.CreateIndex(
                name: "ix_alerts_status_severity",
                table: "alerts",
                columns: new[] { "status", "severity" });

            migrationBuilder.CreateIndex(
                name: "ix_forecast_snapshots_snapshot_date",
                table: "forecast_snapshots",
                column: "snapshot_date");

            migrationBuilder.CreateIndex(
                name: "ix_forecast_snapshots_stage_id_snapshot_date",
                table: "forecast_snapshots",
                columns: new[] { "stage_id", "snapshot_date" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "alerts");

            migrationBuilder.DropTable(
                name: "forecast_snapshots");

            migrationBuilder.DropColumn(
                name: "agent_offline_hours",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "at_risk_days",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "idle_stage_days",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "plan_fact_critical_percent",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "plan_fact_warning_percent",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "token_spike_min_tokens",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "token_spike_multiplier",
                table: "organizations");
        }
    }
}
