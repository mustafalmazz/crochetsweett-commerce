using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CrochetSweett.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ImageFocus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AboutFocusX",
                table: "SiteProfile",
                type: "int",
                nullable: false,
                defaultValue: 50);

            migrationBuilder.AddColumn<int>(
                name: "AboutFocusY",
                table: "SiteProfile",
                type: "int",
                nullable: false,
                defaultValue: 50);

            migrationBuilder.AddColumn<int>(
                name: "FocusX",
                table: "HomeSlides",
                type: "int",
                nullable: false,
                defaultValue: 50);

            migrationBuilder.AddColumn<int>(
                name: "FocusY",
                table: "HomeSlides",
                type: "int",
                nullable: false,
                defaultValue: 50);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AboutFocusX",
                table: "SiteProfile");

            migrationBuilder.DropColumn(
                name: "AboutFocusY",
                table: "SiteProfile");

            migrationBuilder.DropColumn(
                name: "FocusX",
                table: "HomeSlides");

            migrationBuilder.DropColumn(
                name: "FocusY",
                table: "HomeSlides");
        }
    }
}
