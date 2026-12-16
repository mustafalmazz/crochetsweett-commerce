using System.Xml.Linq;
using CrochetSweett.Infrastructure.Pricing;

namespace CrochetSweett.UnitTests.Infrastructure;

public sealed class TcmbRateSourceTests
{
    private const string Sample = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Tarih_Date Tarih="15.12.2026" Date="12/15/2026" Bulten_No="2026/240">
          <Currency CrossOrder="0" Kod="USD" CurrencyCode="USD">
            <Unit>1</Unit><Isim>ABD DOLARI</Isim><ForexBuying>40.5012</ForexBuying><ForexSelling>40.5742</ForexSelling>
          </Currency>
          <Currency CrossOrder="9" Kod="EUR" CurrencyCode="EUR">
            <Unit>1</Unit><Isim>EURO</Isim><ForexBuying>44.0110</ForexBuying><ForexSelling>44.0903</ForexSelling>
          </Currency>
        </Tarih_Date>
        """;

    [Fact]
    public void Reads_selling_rates_and_derives_the_dollar_euro_parity()
    {
        var rates = TcmbRateSource.Parse(XDocument.Parse(Sample), DateTimeOffset.UnixEpoch);

        Assert.Equal(40.5742m, rates.UsdTry);
        Assert.Equal(Math.Round(40.5742m / 44.0903m, 6), rates.UsdEur);
        Assert.Equal(new DateTimeOffset(2026, 12, 15, 15, 30, 0, TimeSpan.FromHours(3)), rates.At);
    }

    [Fact]
    public void Missing_currency_is_an_error() =>
        Assert.Throws<FormatException>(() => TcmbRateSource.Parse(XDocument.Parse("<Tarih_Date Date=\"12/15/2026\"></Tarih_Date>"), DateTimeOffset.UnixEpoch));
}
