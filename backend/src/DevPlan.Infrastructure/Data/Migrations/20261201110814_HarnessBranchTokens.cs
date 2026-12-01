using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DevPlan.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class HarnessBranchTokens : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "work_session_branch_tokens",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    tokens_input = table.Column<long>(type: "bigint", nullable: false),
                    tokens_output = table.Column<long>(type: "bigint", nullable: false),
                    tokens_cache_creation = table.Column<long>(type: "bigint", nullable: false),
                    tokens_cache_read = table.Column<long>(type: "bigint", nullable: false),
                    subagent_tokens_input = table.Column<long>(type: "bigint", nullable: false),
                    subagent_tokens_output = table.Column<long>(type: "bigint", nullable: false),
                    subagent_tokens_cache_creation = table.Column<long>(type: "bigint", nullable: false),
                    subagent_tokens_cache_read = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_session_branch_tokens", x => x.id);
                    table.ForeignKey(
                        name: "fk_work_session_branch_tokens_work_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "work_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_work_session_branch_tokens_branch",
                table: "work_session_branch_tokens",
                column: "branch");

            migrationBuilder.CreateIndex(
                name: "ix_work_session_branch_tokens_session_id_branch",
                table: "work_session_branch_tokens",
                columns: new[] { "session_id", "branch" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "work_session_branch_tokens");
        }
    }
}
