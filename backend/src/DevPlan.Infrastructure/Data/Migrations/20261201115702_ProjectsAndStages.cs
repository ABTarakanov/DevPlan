using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DevPlan.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ProjectsAndStages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "project_id",
                table: "work_turns",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "stage_id",
                table: "work_turns",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "project_id",
                table: "work_sessions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "repository_key",
                table: "work_sessions",
                type: "character varying(512)",
                maxLength: 512,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "project_id",
                table: "commits",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "repository_key",
                table: "commits",
                type: "character varying(512)",
                maxLength: 512,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "stage_id",
                table: "commits",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "projects",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: true),
                    start_date = table.Column<DateOnly>(type: "date", nullable: true),
                    due_date = table.Column<DateOnly>(type: "date", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    archived_by = table.Column<Guid>(type: "uuid", nullable: true),
                    archive_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_projects", x => x.id);
                    table.ForeignKey(
                        name: "fk_projects_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_projects_users_owner_id",
                        column: x => x.owner_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "project_members",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_project_members", x => x.id);
                    table.ForeignKey(
                        name: "fk_project_members_projects_project_id",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_project_members_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "project_repositories",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    url = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    repository_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    default_branch = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    stage_pattern = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    fix_pattern = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_project_repositories", x => x.id);
                    table.ForeignKey(
                        name: "fk_project_repositories_projects_project_id",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "stages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    number = table.Column<int>(type: "integer", nullable: true),
                    title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    branch = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: true),
                    planned_start = table.Column<DateOnly>(type: "date", nullable: true),
                    planned_end = table.Column<DateOnly>(type: "date", nullable: true),
                    actual_start = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    actual_end = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    archived_by = table.Column<Guid>(type: "uuid", nullable: true),
                    archive_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stages", x => x.id);
                    table.ForeignKey(
                        name: "fk_stages_projects_project_id",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_stages_users_owner_id",
                        column: x => x.owner_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "stage_branch_mappings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    repository_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    branch = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    stage_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stage_branch_mappings", x => x.id);
                    table.ForeignKey(
                        name: "fk_stage_branch_mappings_projects_project_id",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_stage_branch_mappings_stages_stage_id",
                        column: x => x.stage_id,
                        principalTable: "stages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "stage_status_history",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    stage_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    to_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    changed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stage_status_history", x => x.id);
                    table.ForeignKey(
                        name: "fk_stage_status_history_stages_stage_id",
                        column: x => x.stage_id,
                        principalTable: "stages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_stage_status_history_users_changed_by",
                        column: x => x.changed_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_work_turns_project_id_branch",
                table: "work_turns",
                columns: new[] { "project_id", "branch" });

            migrationBuilder.CreateIndex(
                name: "ix_work_turns_project_id_started_at",
                table: "work_turns",
                columns: new[] { "project_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ix_work_turns_stage_id_started_at",
                table: "work_turns",
                columns: new[] { "stage_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ix_work_sessions_project_id_started_at",
                table: "work_sessions",
                columns: new[] { "project_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ix_work_sessions_repository_key_started_at",
                table: "work_sessions",
                columns: new[] { "repository_key", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ix_commits_project_id_committed_at",
                table: "commits",
                columns: new[] { "project_id", "committed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_commits_repository_key_committed_at",
                table: "commits",
                columns: new[] { "repository_key", "committed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_commits_stage_id_committed_at",
                table: "commits",
                columns: new[] { "stage_id", "committed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_project_members_project_id_user_id",
                table: "project_members",
                columns: new[] { "project_id", "user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_project_members_user_id",
                table: "project_members",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_project_repositories_project_id_repository_key",
                table: "project_repositories",
                columns: new[] { "project_id", "repository_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_project_repositories_repository_key",
                table: "project_repositories",
                column: "repository_key");

            migrationBuilder.CreateIndex(
                name: "ix_projects_organization_id_key",
                table: "projects",
                columns: new[] { "organization_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_projects_owner_id",
                table: "projects",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "ix_projects_status_owner_id",
                table: "projects",
                columns: new[] { "status", "owner_id" });

            migrationBuilder.CreateIndex(
                name: "ix_stage_branch_mappings_project_id",
                table: "stage_branch_mappings",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_stage_branch_mappings_repository_key_branch",
                table: "stage_branch_mappings",
                columns: new[] { "repository_key", "branch" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_stage_branch_mappings_stage_id",
                table: "stage_branch_mappings",
                column: "stage_id");

            migrationBuilder.CreateIndex(
                name: "ix_stage_status_history_changed_by",
                table: "stage_status_history",
                column: "changed_by");

            migrationBuilder.CreateIndex(
                name: "ix_stage_status_history_stage_id_changed_at",
                table: "stage_status_history",
                columns: new[] { "stage_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_stages_branch",
                table: "stages",
                column: "branch");

            migrationBuilder.CreateIndex(
                name: "ix_stages_owner_id",
                table: "stages",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "ix_stages_project_id_key",
                table: "stages",
                columns: new[] { "project_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_stages_project_id_status",
                table: "stages",
                columns: new[] { "project_id", "status" });

            migrationBuilder.AddForeignKey(
                name: "fk_commits_projects_project_id",
                table: "commits",
                column: "project_id",
                principalTable: "projects",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "fk_commits_stages_stage_id",
                table: "commits",
                column: "stage_id",
                principalTable: "stages",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "fk_work_sessions_projects_project_id",
                table: "work_sessions",
                column: "project_id",
                principalTable: "projects",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "fk_work_turns_projects_project_id",
                table: "work_turns",
                column: "project_id",
                principalTable: "projects",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "fk_work_turns_stages_stage_id",
                table: "work_turns",
                column: "stage_id",
                principalTable: "stages",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_commits_projects_project_id",
                table: "commits");

            migrationBuilder.DropForeignKey(
                name: "fk_commits_stages_stage_id",
                table: "commits");

            migrationBuilder.DropForeignKey(
                name: "fk_work_sessions_projects_project_id",
                table: "work_sessions");

            migrationBuilder.DropForeignKey(
                name: "fk_work_turns_projects_project_id",
                table: "work_turns");

            migrationBuilder.DropForeignKey(
                name: "fk_work_turns_stages_stage_id",
                table: "work_turns");

            migrationBuilder.DropTable(
                name: "project_members");

            migrationBuilder.DropTable(
                name: "project_repositories");

            migrationBuilder.DropTable(
                name: "stage_branch_mappings");

            migrationBuilder.DropTable(
                name: "stage_status_history");

            migrationBuilder.DropTable(
                name: "stages");

            migrationBuilder.DropTable(
                name: "projects");

            migrationBuilder.DropIndex(
                name: "ix_work_turns_project_id_branch",
                table: "work_turns");

            migrationBuilder.DropIndex(
                name: "ix_work_turns_project_id_started_at",
                table: "work_turns");

            migrationBuilder.DropIndex(
                name: "ix_work_turns_stage_id_started_at",
                table: "work_turns");

            migrationBuilder.DropIndex(
                name: "ix_work_sessions_project_id_started_at",
                table: "work_sessions");

            migrationBuilder.DropIndex(
                name: "ix_work_sessions_repository_key_started_at",
                table: "work_sessions");

            migrationBuilder.DropIndex(
                name: "ix_commits_project_id_committed_at",
                table: "commits");

            migrationBuilder.DropIndex(
                name: "ix_commits_repository_key_committed_at",
                table: "commits");

            migrationBuilder.DropIndex(
                name: "ix_commits_stage_id_committed_at",
                table: "commits");

            migrationBuilder.DropColumn(
                name: "project_id",
                table: "work_turns");

            migrationBuilder.DropColumn(
                name: "stage_id",
                table: "work_turns");

            migrationBuilder.DropColumn(
                name: "project_id",
                table: "work_sessions");

            migrationBuilder.DropColumn(
                name: "repository_key",
                table: "work_sessions");

            migrationBuilder.DropColumn(
                name: "project_id",
                table: "commits");

            migrationBuilder.DropColumn(
                name: "repository_key",
                table: "commits");

            migrationBuilder.DropColumn(
                name: "stage_id",
                table: "commits");
        }
    }
}
