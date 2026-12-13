using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CrochetSweett.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProductCraftHours : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CraftHours",
                table: "Products",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CraftHours",
                table: "Products");
        }
    }
}
