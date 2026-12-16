using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CrochetSweett.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ImageCrop : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CropHeight",
                table: "ProductImages",
                type: "decimal(6,5)",
                precision: 6,
                scale: 5,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CropWidth",
                table: "ProductImages",
                type: "decimal(6,5)",
                precision: 6,
                scale: 5,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CropX",
                table: "ProductImages",
                type: "decimal(6,5)",
                precision: 6,
                scale: 5,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CropY",
                table: "ProductImages",
                type: "decimal(6,5)",
                precision: 6,
                scale: 5,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CropHeight",
                table: "ProductImages");

            migrationBuilder.DropColumn(
                name: "CropWidth",
                table: "ProductImages");

            migrationBuilder.DropColumn(
                name: "CropX",
                table: "ProductImages");

            migrationBuilder.DropColumn(
                name: "CropY",
                table: "ProductImages");
        }
    }
}
