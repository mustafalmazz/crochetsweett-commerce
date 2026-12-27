using CrochetSweett.Application.Content;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Content;

namespace CrochetSweett.UnitTests.Domain;

public sealed class BusinessInfoTests
{
    private const string Body = "- Satıcı: {{SATICI_ADI}}\n- Vergi: {{VERGI_DAIRESI_NO}}\n- MERSİS numarası: {{MERSIS_NO}}\n- Kargo: {{KARGO_FIRMASI}}\n- İade: {{IADE_KARGO_KOSULU}}\n- Site: {{SITE_ADRESI}}";

    [Fact]
    public void Legal_marks_are_filled_and_the_optional_mersis_line_disappears()
    {
        var business = new BusinessInfo { LegalName = "  Deniz   Örnek ", TaxOffice = "Deneme", TaxNumber = "123 456 7890", ReturnCarrier = "Örnek Kargo" }.Normalize();

        var text = LegalMarks.Fill(Body, business, null, "ornek.test", turkish: true);

        Assert.Contains("Satıcı: Deniz Örnek\n", text, StringComparison.Ordinal);
        Assert.Contains("Vergi: Deneme / 1234567890\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("MERSİS", text, StringComparison.Ordinal);
        Assert.Contains("Kargo: satıcının seçtiği kargo firması\n", text, StringComparison.Ordinal);
        Assert.Contains("ürünü Örnek Kargo ile gönderirsiniz, kargo ücretini satıcı öder", text, StringComparison.Ordinal);
        Assert.EndsWith("Site: ornek.test", text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Customers_never_see_raw_marks_and_the_seller_sees_what_is_missing()
    {
        Assert.DoesNotContain("{{", LegalMarks.Fill(Body, BusinessInfo.Empty, null, "ornek.test", turkish: false), StringComparison.Ordinal);
        Assert.Equal(["ad soyad ya da unvan", "vergi dairesi ve numarası", "iade kargo firması", "{{YENI}}"], LegalMarks.Missing([Body, "{{YENI}} {{IADE_KARGO_KOSULU_EN}}"], BusinessInfo.Empty, null));
    }

    [Fact]
    public void Wrong_numbers_and_addresses_are_rejected()
    {
        Assert.Throws<DomainException>(() => new BusinessInfo { TaxNumber = "123" }.Normalize());
        Assert.Throws<DomainException>(() => new BusinessInfo { MersisNumber = "1234567890" }.Normalize());
        Assert.Throws<DomainException>(() => new BusinessInfo { KepAddress = "kep" }.Normalize());
        Assert.Throws<DomainException>(() => new BusinessInfo { Phone = "telefon" }.Normalize());
        Assert.Equal(BusinessInfo.Empty, new BusinessInfo { LegalName = " ", TaxNumber = "", Address = "\n" }.Normalize());
    }
}
