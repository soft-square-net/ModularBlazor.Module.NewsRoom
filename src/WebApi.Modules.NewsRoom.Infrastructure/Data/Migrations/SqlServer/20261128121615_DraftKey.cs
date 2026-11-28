using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class DraftKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "DraftKeyed",
                schema: "newsroom",
                table: "post_projects",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DraftKeyed",
                schema: "newsroom",
                table: "post_projects");
        }
    }
}
