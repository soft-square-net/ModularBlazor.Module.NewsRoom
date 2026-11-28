using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class PostProjects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "post_projects",
                schema: "newsroom",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ProposalId = table.Column<int>(type: "integer", nullable: false),
                    ProposalAuthorId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ProposalUnitId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProposalUnitPath = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    PostKind = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SectionId = table.Column<Guid>(type: "uuid", nullable: false),
                    SectionPath = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    CategoryList = table.Column<string>(type: "character varying(1300)", maxLength: 1300, nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    ApprovalNumber = table.Column<int>(type: "integer", nullable: false),
                    StateReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ApprovedBy = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ApprovalNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    PostId = table.Column<int>(type: "integer", nullable: true),
                    PostPublicId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    DraftBy = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    DraftStartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DraftLeaseUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DraftError = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ContentStateVersion = table.Column<int>(type: "integer", nullable: false),
                    ContentCategoriesVersion = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_post_projects", x => x.Id);
                    table.ForeignKey(
                        name: "FK_post_projects_proposals_ProposalId",
                        column: x => x.ProposalId,
                        principalSchema: "newsroom",
                        principalTable: "proposals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_post_projects_ProposalId",
                schema: "newsroom",
                table: "post_projects",
                column: "ProposalId");

            migrationBuilder.CreateIndex(
                name: "IX_post_projects_TenantId",
                schema: "newsroom",
                table: "post_projects",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_post_projects_TenantId_PostId",
                schema: "newsroom",
                table: "post_projects",
                columns: new[] { "TenantId", "PostId" });

            migrationBuilder.CreateIndex(
                name: "IX_post_projects_TenantId_ProposalId",
                schema: "newsroom",
                table: "post_projects",
                columns: new[] { "TenantId", "ProposalId" });

            migrationBuilder.CreateIndex(
                name: "IX_post_projects_TenantId_State",
                schema: "newsroom",
                table: "post_projects",
                columns: new[] { "TenantId", "State" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "post_projects",
                schema: "newsroom");
        }
    }
}
