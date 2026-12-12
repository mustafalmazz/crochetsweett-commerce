using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CrochetSweett.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HomeSlides : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "HomeSlides",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ImagePublicId = table.Column<string>(type: "varchar(200)", unicode: false, maxLength: 200, nullable: false),
                    ImageWidth = table.Column<int>(type: "int", nullable: false),
                    ImageHeight = table.Column<int>(type: "int", nullable: false),
                    Link = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    LinkTargetId = table.Column<int>(type: "int", nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Button_En = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Button_Tr = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Text_En = table.Column<string>(type: "nvarchar(220)", maxLength: 220, nullable: false),
                    Text_Tr = table.Column<string>(type: "nvarchar(220)", maxLength: 220, nullable: false),
                    Title_En = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Title_Tr = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HomeSlides", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HomeSlides_IsActive_SortOrder",
                table: "HomeSlides",
                columns: new[] { "IsActive", "SortOrder" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HomeSlides");
        }
    }
}
