using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class PostProjects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "newsroom_post_projects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    ProposalId = table.Column<int>(type: "int", nullable: false),
                    ProposalAuthorId = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    ProposalUnitId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ProposalUnitPath = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    Title = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false),
                    PostKind = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    SectionId = table.Column<Guid>(type: "char(36)", nullable: false),
                    SectionPath = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    CategoryList = table.Column<string>(type: "varchar(1300)", maxLength: 1300, nullable: false),
                    State = table.Column<int>(type: "int", nullable: false),
                    ApprovalNumber = table.Column<int>(type: "int", nullable: false),
                    StateReason = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    ApprovedBy = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    ApprovedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ApprovalNote = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    PostId = table.Column<int>(type: "int", nullable: true),
                    PostPublicId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true),
                    DraftBy = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: true),
                    DraftStartedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    DraftLeaseUntil = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    DraftError = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    ContentStateVersion = table.Column<int>(type: "int", nullable: false),
                    ContentCategoriesVersion = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_newsroom_post_projects", x => x.Id);
                    table.ForeignKey(
                        name: "FK_newsroom_post_projects_newsroom_proposals_ProposalId",
                        column: x => x.ProposalId,
                        principalTable: "newsroom_proposals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_post_projects_ProposalId",
                table: "newsroom_post_projects",
                column: "ProposalId");

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_post_projects_TenantId",
                table: "newsroom_post_projects",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_post_projects_TenantId_PostId",
                table: "newsroom_post_projects",
                columns: new[] { "TenantId", "PostId" });

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_post_projects_TenantId_ProposalId",
                table: "newsroom_post_projects",
                columns: new[] { "TenantId", "ProposalId" });

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_post_projects_TenantId_State",
                table: "newsroom_post_projects",
                columns: new[] { "TenantId", "State" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "newsroom_post_projects");
        }
    }
}
