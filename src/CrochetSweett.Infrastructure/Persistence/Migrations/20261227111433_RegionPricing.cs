using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CrochetSweett.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RegionPricing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "ShippingZones",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "USD");

            migrationBuilder.AddColumn<decimal>(
                name: "PricePercent",
                table: "ShippingZones",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "IsManual",
                table: "ProductPrices",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "ProductRegionPrices",
                columns: table => new
                {
                    ShippingZoneId = table.Column<int>(type: "int", nullable: false),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductRegionPrices", x => new { x.ProductId, x.ShippingZoneId });
                    table.ForeignKey(
                        name: "FK_ProductRegionPrices_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Kargo bölgeleri artık fiyat bölgesi de: Türkiye TL, Avrupa euro, diğerleri dolar. Karma bölgelerden İngiltere, Kanada ve
            // Avustralya ayrılır; ayrılan bölge kargo ücretini geldiği bölgeden alır, fiyat farkı 0 başlar (fiyatlar değişmez).
            // Yeni sütunlar aynı toplu işte tanınmadığı için EXEC (idempotent betik de çalışsın).
            migrationBuilder.Sql("""
                EXEC(N'
                UPDATE ShippingZones SET Currency = ''TRY'' WHERE '','' + CountryCodes + '','' LIKE ''%,TR,%'';
                UPDATE ShippingZones SET Currency = ''EUR'' WHERE '','' + CountryCodes + '','' LIKE ''%,DE,%'' AND Currency = ''USD'';

                DECLARE @split TABLE (Code char(2), Name nvarchar(100));
                INSERT INTO @split VALUES (''CA'', N''Kanada''), (''GB'', N''İngiltere''), (''AU'', N''Avustralya'');
                DECLARE @code char(2), @name nvarchar(100), @from int, @codes varchar(1000), @new int;
                DECLARE pieces CURSOR LOCAL STATIC FOR SELECT Code, Name FROM @split;
                OPEN pieces;
                FETCH NEXT FROM pieces INTO @code, @name;
                WHILE @@FETCH_STATUS = 0
                BEGIN
                    SELECT @from = NULL, @codes = NULL;
                    SELECT TOP 1 @from = Id, @codes = CountryCodes FROM ShippingZones
                    WHERE '','' + CountryCodes + '','' LIKE ''%,'' + @code + '',%'' OR CountryCodes = ''''
                    ORDER BY CASE WHEN CountryCodes = '''' THEN 1 ELSE 0 END;

                    IF @from IS NOT NULL AND @codes <> @code
                    BEGIN
                        SET @codes = REPLACE('','' + @codes + '','', '','' + @code + '','', '','');
                        IF LEN(@codes) > 2
                            UPDATE ShippingZones SET CountryCodes = SUBSTRING(@codes, 2, LEN(@codes) - 2) WHERE Id = @from;
                        INSERT INTO ShippingZones (Name, CountryCodes, SortOrder, Currency, PricePercent, CreatedAt, UpdatedAt)
                        SELECT @name, @code, SortOrder, ''USD'', 0, SYSUTCDATETIME(), UpdatedAt FROM ShippingZones WHERE Id = @from;
                        SET @new = SCOPE_IDENTITY();
                        INSERT INTO ShippingRates (ShippingZoneId, Currency, Amount, FreeAbove)
                        SELECT @new, Currency, Amount, FreeAbove FROM ShippingRates WHERE ShippingZoneId = @from;
                    END;
                    FETCH NEXT FROM pieces INTO @code, @name;
                END;
                CLOSE pieces;
                DEALLOCATE pieces;

                UPDATE ShippingZones SET Name = N''ABD'' WHERE CountryCodes = ''US'' AND Name = N''ABD ve Kanada'';
                UPDATE ShippingZones SET SortOrder = CASE
                    WHEN Currency = ''TRY'' THEN 1 WHEN '','' + CountryCodes + '','' LIKE ''%,US,%'' THEN 2 WHEN CountryCodes = ''CA'' THEN 3 WHEN CountryCodes = ''GB'' THEN 4
                    WHEN Currency = ''EUR'' THEN 5 WHEN CountryCodes = ''AU'' THEN 6 WHEN CountryCodes = '''' THEN 9 ELSE 7 END;
                ')
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProductRegionPrices");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "ShippingZones");

            migrationBuilder.DropColumn(
                name: "PricePercent",
                table: "ShippingZones");

            migrationBuilder.DropColumn(
                name: "IsManual",
                table: "ProductPrices");
        }
    }
}
