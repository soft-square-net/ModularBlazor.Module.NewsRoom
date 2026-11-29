using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class PostWorkflows : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "EndsAt",
                table: "newsroom_post_projects",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PostKey",
                table: "newsroom_post_projects",
                type: "varchar(76)",
                maxLength: 76,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PressId",
                table: "newsroom_post_projects",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WorkflowDefinitionId",
                table: "newsroom_post_projects",
                type: "varchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WorkflowDefinitionVersion",
                table: "newsroom_post_projects",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WorkflowId",
                table: "newsroom_post_projects",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "WorkflowIsSystem",
                table: "newsroom_post_projects",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "WorkflowName",
                table: "newsroom_post_projects",
                type: "varchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WorkflowNameAr",
                table: "newsroom_post_projects",
                type: "varchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "newsroom_post_workflows",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    PostKind = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    PressId = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    DefinitionId = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    DefinitionVersion = table.Column<int>(type: "int", nullable: true),
                    Name = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    NameAr = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                    DefaultKey = table.Column<string>(type: "varchar(266)", maxLength: 266, nullable: true),
                    NeedsReview = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    UpdatedBy = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_newsroom_post_workflows", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_post_projects_PostKey",
                table: "newsroom_post_projects",
                column: "PostKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_post_workflows_DefaultKey",
                table: "newsroom_post_workflows",
                column: "DefaultKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_post_workflows_TenantId",
                table: "newsroom_post_workflows",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_post_workflows_TenantId_PostKind",
                table: "newsroom_post_workflows",
                columns: new[] { "TenantId", "PostKind" });

            // A post is one project's draft only. Should two projects already name one, the older keeps it.
            migrationBuilder.Sql(
                """
                UPDATE `newsroom_post_projects` p LEFT JOIN `newsroom_post_projects` o ON o.`TenantId` = p.`TenantId` AND o.`PostId` = p.`PostId` AND (o.`CreatedAt` < p.`CreatedAt` OR (o.`CreatedAt` = p.`CreatedAt` AND o.`Id` < p.`Id`))
                SET p.`PostKey` = CONCAT(p.`TenantId`, '/', p.`PostId`)
                WHERE p.`PostId` IS NOT NULL AND o.`Id` IS NULL
                """);

            // Each distinct post binding becomes an entry for every press that waits for a tenant admin's check:
            // no post can choose it, and none is the default, until it is saved.
            migrationBuilder.Sql(
                """
                INSERT INTO `newsroom_post_workflows`
                    (`TenantId`, `PostKind`, `PressId`, `DefinitionId`, `DefinitionVersion`, `Name`, `NeedsReview`, `UpdatedBy`, `CreatedAt`, `UpdatedAt`, `Version`)
                SELECT d.`TenantId`, d.`Kind`, 'system', d.`DefinitionId`, d.`DefinitionVersion`, d.`DefinitionId`, TRUE, 'upgrade', UTC_TIMESTAMP(6), UTC_TIMESTAMP(6), 1
                FROM (SELECT DISTINCT `TenantId`, `Kind`, `DefinitionId`, `DefinitionVersion` FROM `newsroom_workflow_bindings` WHERE `KindType` = 0) d
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "newsroom_post_workflows");

            migrationBuilder.DropIndex(
                name: "IX_newsroom_post_projects_PostKey",
                table: "newsroom_post_projects");

            migrationBuilder.DropColumn(
                name: "EndsAt",
                table: "newsroom_post_projects");

            migrationBuilder.DropColumn(
                name: "PostKey",
                table: "newsroom_post_projects");

            migrationBuilder.DropColumn(
                name: "PressId",
                table: "newsroom_post_projects");

            migrationBuilder.DropColumn(
                name: "WorkflowDefinitionId",
                table: "newsroom_post_projects");

            migrationBuilder.DropColumn(
                name: "WorkflowDefinitionVersion",
                table: "newsroom_post_projects");

            migrationBuilder.DropColumn(
                name: "WorkflowId",
                table: "newsroom_post_projects");

            migrationBuilder.DropColumn(
                name: "WorkflowIsSystem",
                table: "newsroom_post_projects");

            migrationBuilder.DropColumn(
                name: "WorkflowName",
                table: "newsroom_post_projects");

            migrationBuilder.DropColumn(
                name: "WorkflowNameAr",
                table: "newsroom_post_projects");
        }
    }
}
