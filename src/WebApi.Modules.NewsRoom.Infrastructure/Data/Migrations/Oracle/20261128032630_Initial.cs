using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "newsroom_integration_inbox",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    Type = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                    Source = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                    ProcessedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_newsroom_integration_inbox", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "newsroom_integration_outbox",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    Type = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    Envelope = table.Column<string>(type: "NCLOB", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                    Attempts = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    LastError = table.Column<string>(type: "NVARCHAR2(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_newsroom_integration_outbox", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "newsroom_proposals",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    AuthorId = table.Column<string>(type: "NVARCHAR2(128)", maxLength: 128, nullable: false),
                    UnitId = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    UnitPath = table.Column<string>(type: "NVARCHAR2(1000)", maxLength: 1000, nullable: false),
                    Title = table.Column<string>(type: "NVARCHAR2(300)", maxLength: 300, nullable: true),
                    ValuesJson = table.Column<string>(type: "NCLOB", nullable: false),
                    CategoryList = table.Column<string>(type: "NVARCHAR2(1300)", maxLength: 1300, nullable: true),
                    State = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    FormVersion = table.Column<int>(type: "NUMBER(10)", nullable: true),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                    DecidedBy = table.Column<string>(type: "NVARCHAR2(128)", maxLength: 128, nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                    DecisionNote = table.Column<string>(type: "NVARCHAR2(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    Version = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_newsroom_proposals", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_integration_inbox_ProcessedAt",
                table: "newsroom_integration_inbox",
                column: "ProcessedAt");

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_integration_outbox_SentAt_OccurredAt",
                table: "newsroom_integration_outbox",
                columns: new[] { "SentAt", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_proposals_TenantId",
                table: "newsroom_proposals",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_proposals_TenantId_AuthorId",
                table: "newsroom_proposals",
                columns: new[] { "TenantId", "AuthorId" });

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_proposals_TenantId_State",
                table: "newsroom_proposals",
                columns: new[] { "TenantId", "State" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "newsroom_integration_inbox");

            migrationBuilder.DropTable(
                name: "newsroom_integration_outbox");

            migrationBuilder.DropTable(
                name: "newsroom_proposals");
        }
    }
}
