using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class WorkflowsAndWorkload : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "newsroom_routing_rules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    ContentKind = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    UnitId = table.Column<Guid>(type: "char(36)", nullable: true),
                    UnitTag = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true),
                    Order = table.Column<int>(type: "int", nullable: false),
                    UpdatedBy = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_newsroom_routing_rules", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "newsroom_shift_attendance",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    ShiftId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    RoleKeyList = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    RolesAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CheckedInAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CheckedOutAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_newsroom_shift_attendance", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "newsroom_shift_records",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    ShiftId = table.Column<int>(type: "int", nullable: false),
                    SectionId = table.Column<int>(type: "int", nullable: true),
                    UnitId = table.Column<Guid>(type: "char(36)", nullable: true),
                    UnitPath = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    StartsAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    EndsAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Closed = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    SnapshotAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_newsroom_shift_records", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "newsroom_work_items",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Module = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Type = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    ItemId = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    State = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true),
                    StateKey = table.Column<string>(type: "varchar(129)", maxLength: 129, nullable: false),
                    AssigneeKind = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: true),
                    AssigneeId = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                    Removed = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    SourceAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_newsroom_work_items", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "newsroom_workflow_bindings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    KindType = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    UnitId = table.Column<Guid>(type: "char(36)", nullable: false),
                    UnitPath = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    DefinitionId = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    DefinitionVersion = table.Column<int>(type: "int", nullable: true),
                    UpdatedBy = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_newsroom_workflow_bindings", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_routing_rules_TenantId",
                table: "newsroom_routing_rules",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_routing_rules_TenantId_ContentKind",
                table: "newsroom_routing_rules",
                columns: new[] { "TenantId", "ContentKind" });

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_shift_attendance_TenantId",
                table: "newsroom_shift_attendance",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_shift_attendance_TenantId_ShiftId_UserId",
                table: "newsroom_shift_attendance",
                columns: new[] { "TenantId", "ShiftId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_shift_records_TenantId",
                table: "newsroom_shift_records",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_shift_records_TenantId_ShiftId",
                table: "newsroom_shift_records",
                columns: new[] { "TenantId", "ShiftId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_shift_records_TenantId_UnitId_Closed",
                table: "newsroom_shift_records",
                columns: new[] { "TenantId", "UnitId", "Closed" });

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_work_items_TenantId",
                table: "newsroom_work_items",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_work_items_TenantId_AssigneeId",
                table: "newsroom_work_items",
                columns: new[] { "TenantId", "AssigneeId" });

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_work_items_TenantId_Module_Type_ItemId",
                table: "newsroom_work_items",
                columns: new[] { "TenantId", "Module", "Type", "ItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_workflow_bindings_TenantId",
                table: "newsroom_workflow_bindings",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_newsroom_workflow_bindings_TenantId_KindType_Kind_UnitId",
                table: "newsroom_workflow_bindings",
                columns: new[] { "TenantId", "KindType", "Kind", "UnitId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "newsroom_routing_rules");

            migrationBuilder.DropTable(
                name: "newsroom_shift_attendance");

            migrationBuilder.DropTable(
                name: "newsroom_shift_records");

            migrationBuilder.DropTable(
                name: "newsroom_work_items");

            migrationBuilder.DropTable(
                name: "newsroom_workflow_bindings");
        }
    }
}
