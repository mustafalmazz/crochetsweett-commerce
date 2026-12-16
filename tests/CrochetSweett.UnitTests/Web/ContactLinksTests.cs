using CrochetSweett.Web.Areas.Admin.Controllers;

namespace CrochetSweett.UnitTests.Web;

public sealed class ContactLinksTests
{
    [Theory]
    [InlineData("0532 123 45 67", "TR", "905321234567")]
    [InlineData("532 123 45 67", "TR", "905321234567")]
    [InlineData("90 532 123 45 67", "TR", "905321234567")]
    [InlineData("+90 (532) 123-45-67", "TR", "905321234567")]
    [InlineData("+49 30 1234567", "DE", "49301234567")]
    [InlineData("0049 30 1234567", "DE", "49301234567")]
    [InlineData("+1 212-555-0100", "US", "12125550100")]
    public void WhatsApp_number_has_country_code_and_digits_only(string phone, string country, string expected) =>
        Assert.Equal(expected, ContactLinks.WhatsAppNumber(phone, country));

    [Theory]
    [InlineData("")]
    [InlineData("12-34")]
    [InlineData("yok")]
    public void Too_short_number_gives_no_whatsapp_link(string phone) =>
        Assert.Null(ContactLinks.WhatsAppNumber(phone, "DE"));

    [Theory]
    [InlineData("+49 30 1234567", "+49301234567")]
    [InlineData("0532 123 45 67", "05321234567")]
    public void Tel_keeps_plus_and_digits(string phone, string expected) =>
        Assert.Equal(expected, ContactLinks.Tel(phone));

    [Fact]
    public void Greeting_is_in_the_customers_language()
    {
        Assert.Contains("siparişiniz", ContactLinks.WhatsAppGreeting("CS-2612-ABCDE", "tr"), StringComparison.Ordinal);
        Assert.Contains("your order CS-2612-ABCDE", ContactLinks.WhatsAppGreeting("CS-2612-ABCDE", "en"), StringComparison.Ordinal);
    }
}
