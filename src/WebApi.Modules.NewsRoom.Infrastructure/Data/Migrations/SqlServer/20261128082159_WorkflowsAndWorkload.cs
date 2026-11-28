using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class WorkflowsAndWorkload : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "routing_rules",
                schema: "newsroom",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ContentKind = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    UnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UnitTag = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Order = table.Column<int>(type: "int", nullable: false),
                    UpdatedBy = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_routing_rules", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "shift_attendance",
                schema: "newsroom",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ShiftId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    RoleKeyList = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RolesAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CheckedInAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CheckedOutAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_shift_attendance", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "shift_records",
                schema: "newsroom",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ShiftId = table.Column<int>(type: "int", nullable: false),
                    SectionId = table.Column<int>(type: "int", nullable: true),
                    UnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UnitPath = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    StartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    EndsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Closed = table.Column<bool>(type: "bit", nullable: false),
                    SnapshotAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_shift_records", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "work_items",
                schema: "newsroom",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Module = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Type = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ItemId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    State = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    StateKey = table.Column<string>(type: "nvarchar(129)", maxLength: 129, nullable: false),
                    AssigneeKind = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: true),
                    AssigneeId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Removed = table.Column<bool>(type: "bit", nullable: false),
                    SourceAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_work_items", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "workflow_bindings",
                schema: "newsroom",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    KindType = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    UnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UnitPath = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    DefinitionId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    DefinitionVersion = table.Column<int>(type: "int", nullable: true),
                    UpdatedBy = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_workflow_bindings", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_routing_rules_TenantId",
                schema: "newsroom",
                table: "routing_rules",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_routing_rules_TenantId_ContentKind",
                schema: "newsroom",
                table: "routing_rules",
                columns: new[] { "TenantId", "ContentKind" });

            migrationBuilder.CreateIndex(
                name: "IX_shift_attendance_TenantId",
                schema: "newsroom",
                table: "shift_attendance",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_shift_attendance_TenantId_ShiftId_UserId",
                schema: "newsroom",
                table: "shift_attendance",
                columns: new[] { "TenantId", "ShiftId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_shift_records_TenantId",
                schema: "newsroom",
                table: "shift_records",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_shift_records_TenantId_ShiftId",
                schema: "newsroom",
                table: "shift_records",
                columns: new[] { "TenantId", "ShiftId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_shift_records_TenantId_UnitId_Closed",
                schema: "newsroom",
                table: "shift_records",
                columns: new[] { "TenantId", "UnitId", "Closed" });

            migrationBuilder.CreateIndex(
                name: "IX_work_items_TenantId",
                schema: "newsroom",
                table: "work_items",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_work_items_TenantId_AssigneeId",
                schema: "newsroom",
                table: "work_items",
                columns: new[] { "TenantId", "AssigneeId" });

            migrationBuilder.CreateIndex(
                name: "IX_work_items_TenantId_Module_Type_ItemId",
                schema: "newsroom",
                table: "work_items",
                columns: new[] { "TenantId", "Module", "Type", "ItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_workflow_bindings_TenantId",
                schema: "newsroom",
                table: "workflow_bindings",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_workflow_bindings_TenantId_KindType_Kind_UnitId",
                schema: "newsroom",
                table: "workflow_bindings",
                columns: new[] { "TenantId", "KindType", "Kind", "UnitId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "routing_rules",
                schema: "newsroom");

            migrationBuilder.DropTable(
                name: "shift_attendance",
                schema: "newsroom");

            migrationBuilder.DropTable(
                name: "shift_records",
                schema: "newsroom");

            migrationBuilder.DropTable(
                name: "work_items",
                schema: "newsroom");

            migrationBuilder.DropTable(
                name: "workflow_bindings",
                schema: "newsroom");
        }
    }
}
