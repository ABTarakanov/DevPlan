using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DevPlan.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class StagePlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "current_plan_id",
                table: "stages",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "stage_plans",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    stage_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: true),
                    planned_tokens = table.Column<long>(type: "bigint", nullable: true),
                    planned_tokens_basis = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    planned_active_hours = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    planned_people_hours = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    planned_calendar_days = table.Column<int>(type: "integer", nullable: true),
                    note = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    change_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    source_plan_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    archived_by = table.Column<Guid>(type: "uuid", nullable: true),
                    archive_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    idempotency_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stage_plans", x => x.id);
                    table.ForeignKey(
                        name: "fk_stage_plans_stage_plans_source_plan_id",
                        column: x => x.source_plan_id,
                        principalTable: "stage_plans",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_stage_plans_stages_stage_id",
                        column: x => x.stage_id,
                        principalTable: "stages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_stage_plans_users_approved_by",
                        column: x => x.approved_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_stage_plans_users_archived_by",
                        column: x => x.archived_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_stage_plans_users_created_by",
                        column: x => x.created_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "stage_steps",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    plan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    seq = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    estimate_tokens = table.Column<long>(type: "bigint", nullable: true),
                    estimate_hours = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    assignee_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stage_steps", x => x.id);
                    table.ForeignKey(
                        name: "fk_stage_steps_stage_plans_plan_id",
                        column: x => x.plan_id,
                        principalTable: "stage_plans",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_stage_steps_users_assignee_id",
                        column: x => x.assignee_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_stage_steps_users_completed_by",
                        column: x => x.completed_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_stages_current_plan_id",
                table: "stages",
                column: "current_plan_id");

            migrationBuilder.CreateIndex(
                name: "ix_stage_plans_approved_by",
                table: "stage_plans",
                column: "approved_by");

            migrationBuilder.CreateIndex(
                name: "ix_stage_plans_archived_by",
                table: "stage_plans",
                column: "archived_by");

            migrationBuilder.CreateIndex(
                name: "ix_stage_plans_created_by",
                table: "stage_plans",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_stage_plans_source_plan_id",
                table: "stage_plans",
                column: "source_plan_id");

            migrationBuilder.CreateIndex(
                name: "ix_stage_plans_stage_id",
                table: "stage_plans",
                column: "stage_id",
                unique: true,
                filter: "\"status\" = 'Active'");

            migrationBuilder.CreateIndex(
                name: "ix_stage_plans_stage_id_created_by_idempotency_key",
                table: "stage_plans",
                columns: new[] { "stage_id", "created_by", "idempotency_key" },
                unique: true,
                filter: "\"idempotency_key\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_stage_plans_stage_id_version",
                table: "stage_plans",
                columns: new[] { "stage_id", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_stage_steps_assignee_id",
                table: "stage_steps",
                column: "assignee_id");

            migrationBuilder.CreateIndex(
                name: "ix_stage_steps_completed_by",
                table: "stage_steps",
                column: "completed_by");

            migrationBuilder.CreateIndex(
                name: "ix_stage_steps_plan_id_seq",
                table: "stage_steps",
                columns: new[] { "plan_id", "seq" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_stages_stage_plans_current_plan_id",
                table: "stages",
                column: "current_plan_id",
                principalTable: "stage_plans",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_stages_stage_plans_current_plan_id",
                table: "stages");

            migrationBuilder.DropTable(
                name: "stage_steps");

            migrationBuilder.DropTable(
                name: "stage_plans");

            migrationBuilder.DropIndex(
                name: "ix_stages_current_plan_id",
                table: "stages");

            migrationBuilder.DropColumn(
                name: "current_plan_id",
                table: "stages");
        }
    }
}
