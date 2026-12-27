using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CrochetSweett.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BusinessInfo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BusinessAddress",
                table: "SiteProfile",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BusinessPhone",
                table: "SiteProfile",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HostingCompany",
                table: "SiteProfile",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "KepAddress",
                table: "SiteProfile",
                type: "nvarchar(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LegalName",
                table: "SiteProfile",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MersisNumber",
                table: "SiteProfile",
                type: "varchar(16)",
                unicode: false,
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReturnCarrier",
                table: "SiteProfile",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TaxNumber",
                table: "SiteProfile",
                type: "varchar(11)",
                unicode: false,
                maxLength: 11,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TaxOffice",
                table: "SiteProfile",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            // Para birimi seçimi yerine ülke seçimi geldi: kayıtlı çerez politikasındaki satır da değişir (satıcı metni değiştirmişse dokunulmaz).
            migrationBuilder.Sql("""
                UPDATE LegalDocuments SET BodyTr = REPLACE(BodyTr, N'- cs_currency: Seçtiğiniz para birimini (TL, USD, EUR) hatırlar. Para birimini değiştirdiğinizde oluşturulur. Süre: 1 yıl.', N'- cs_country: Seçtiğiniz gönderim ülkesini hatırlar; fiyatlar ve kargo buna göre gösterilir. Ülkeyi değiştirdiğinizde oluşturulur. Süre: 1 yıl.'), BodyEn = REPLACE(BodyEn, N'- cs_currency: remembers the currency you chose (TRY, USD, EUR). Created when you change the currency. Lasts 1 year.', N'- cs_country: remembers the shipping country you chose, so prices and shipping are shown for it. Created when you change the country. Lasts 1 year.') WHERE BodyTr LIKE '%cs[_]currency%';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BusinessAddress",
                table: "SiteProfile");

            migrationBuilder.DropColumn(
                name: "BusinessPhone",
                table: "SiteProfile");

            migrationBuilder.DropColumn(
                name: "HostingCompany",
                table: "SiteProfile");

            migrationBuilder.DropColumn(
                name: "KepAddress",
                table: "SiteProfile");

            migrationBuilder.DropColumn(
                name: "LegalName",
                table: "SiteProfile");

            migrationBuilder.DropColumn(
                name: "MersisNumber",
                table: "SiteProfile");

            migrationBuilder.DropColumn(
                name: "ReturnCarrier",
                table: "SiteProfile");

            migrationBuilder.DropColumn(
                name: "TaxNumber",
                table: "SiteProfile");

            migrationBuilder.DropColumn(
                name: "TaxOffice",
                table: "SiteProfile");
        }
    }
}
