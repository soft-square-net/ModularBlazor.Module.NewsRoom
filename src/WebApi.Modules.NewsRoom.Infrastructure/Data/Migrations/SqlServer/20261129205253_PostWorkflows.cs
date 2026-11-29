using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class PostWorkflows : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EndsAt",
                schema: "newsroom",
                table: "post_projects",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PostKey",
                schema: "newsroom",
                table: "post_projects",
                type: "nvarchar(76)",
                maxLength: 76,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PressId",
                schema: "newsroom",
                table: "post_projects",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WorkflowDefinitionId",
                schema: "newsroom",
                table: "post_projects",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WorkflowDefinitionVersion",
                schema: "newsroom",
                table: "post_projects",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WorkflowId",
                schema: "newsroom",
                table: "post_projects",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "WorkflowIsSystem",
                schema: "newsroom",
                table: "post_projects",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "WorkflowName",
                schema: "newsroom",
                table: "post_projects",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WorkflowNameAr",
                schema: "newsroom",
                table: "post_projects",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "post_workflows",
                schema: "newsroom",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    PostKind = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    PressId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    DefinitionId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    DefinitionVersion = table.Column<int>(type: "int", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    NameAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    DefaultKey = table.Column<string>(type: "nvarchar(266)", maxLength: 266, nullable: true),
                    NeedsReview = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedBy = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_post_workflows", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_post_projects_PostKey",
                schema: "newsroom",
                table: "post_projects",
                column: "PostKey",
                unique: true,
                filter: "[PostKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_post_workflows_DefaultKey",
                schema: "newsroom",
                table: "post_workflows",
                column: "DefaultKey",
                unique: true,
                filter: "[DefaultKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_post_workflows_TenantId",
                schema: "newsroom",
                table: "post_workflows",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_post_workflows_TenantId_PostKind",
                schema: "newsroom",
                table: "post_workflows",
                columns: new[] { "TenantId", "PostKind" });

            // A post is one project's draft only. Should two projects already name one, the older keeps it.
            migrationBuilder.Sql(
                """
                UPDATE p
                SET p.[PostKey] = CONCAT(p.[TenantId], '/', p.[PostId])
                FROM [newsroom].[post_projects] p
                WHERE p.[PostId] IS NOT NULL AND NOT EXISTS (
                    SELECT 1 FROM [newsroom].[post_projects] o WHERE o.[TenantId] = p.[TenantId] AND o.[PostId] = p.[PostId] AND (o.[CreatedAt] < p.[CreatedAt] OR (o.[CreatedAt] = p.[CreatedAt] AND o.[Id] < p.[Id])))
                """);

            // Each distinct post binding becomes an entry for every press that waits for a tenant admin's check:
            // no post can choose it, and none is the default, until it is saved.
            migrationBuilder.Sql(
                """
                INSERT INTO [newsroom].[post_workflows]
                    ([TenantId], [PostKind], [PressId], [DefinitionId], [DefinitionVersion], [Name], [NeedsReview], [UpdatedBy], [CreatedAt], [UpdatedAt], [Version])
                SELECT d.[TenantId], d.[Kind], 'system', d.[DefinitionId], d.[DefinitionVersion], d.[DefinitionId], 1, 'upgrade', SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET(), 1
                FROM (SELECT DISTINCT [TenantId], [Kind], [DefinitionId], [DefinitionVersion] FROM [newsroom].[workflow_bindings] WHERE [KindType] = 0) d
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "post_workflows",
                schema: "newsroom");

            migrationBuilder.DropIndex(
                name: "IX_post_projects_PostKey",
                schema: "newsroom",
                table: "post_projects");

            migrationBuilder.DropColumn(
                name: "EndsAt",
                schema: "newsroom",
                table: "post_projects");

            migrationBuilder.DropColumn(
                name: "PostKey",
                schema: "newsroom",
                table: "post_projects");

            migrationBuilder.DropColumn(
                name: "PressId",
                schema: "newsroom",
                table: "post_projects");

            migrationBuilder.DropColumn(
                name: "WorkflowDefinitionId",
                schema: "newsroom",
                table: "post_projects");

            migrationBuilder.DropColumn(
                name: "WorkflowDefinitionVersion",
                schema: "newsroom",
                table: "post_projects");

            migrationBuilder.DropColumn(
                name: "WorkflowId",
                schema: "newsroom",
                table: "post_projects");

            migrationBuilder.DropColumn(
                name: "WorkflowIsSystem",
                schema: "newsroom",
                table: "post_projects");

            migrationBuilder.DropColumn(
                name: "WorkflowName",
                schema: "newsroom",
                table: "post_projects");

            migrationBuilder.DropColumn(
                name: "WorkflowNameAr",
                schema: "newsroom",
                table: "post_projects");
        }
    }
}
