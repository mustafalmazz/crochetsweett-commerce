using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Engagement;
using CrochetSweett.Domain.Ordering;

namespace CrochetSweett.UnitTests.Domain;

public sealed class CustomQuoteTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    private static CustomRequest Request() =>
        CustomRequest.Create(new CustomRequestDraft("Can Yılmaz", "can@example.com", null, null, null, "Mavi bir battaniye", null, null, null, null, "DE", "tr"), [], Now);

    private static Money Usd(decimal amount) => new(amount, Currency.USD);

    [Fact]
    public void First_quote_returns_a_key_and_stores_only_its_hash()
    {
        var request = Request();

        var key = request.SetQuote(Usd(120m), 14, "  Adaçayı yeşili  ", Now);

        Assert.False(string.IsNullOrWhiteSpace(key));
        Assert.Matches("^[A-Za-z0-9_-]{43}$", key);
        Assert.NotNull(request.QuoteTokenHash);
        Assert.DoesNotContain(key, request.QuoteTokenHash, StringComparison.Ordinal);
        Assert.Equal(Usd(120m), request.QuotePrice);
        Assert.Equal(14, request.QuoteProductionDays);
        Assert.Equal("Adaçayı yeşili", request.QuoteMessage);
        Assert.Equal(Now, request.QuotedAt);
        Assert.True(request.HasQuote);
    }

    [Fact]
    public void Updating_the_quote_returns_no_new_key_and_the_first_key_stays_valid()
    {
        var request = Request();
        var key = request.SetQuote(Usd(120m), 14, null, Now);
        var hash = request.QuoteTokenHash;

        var second = request.SetQuote(Usd(150m), 20, "Daha büyük", Now.AddHours(1));

        Assert.Null(second);
        Assert.Equal(hash, request.QuoteTokenHash);
        Assert.True(request.HasQuoteToken(key));
        Assert.Equal(Usd(150m), request.QuotePrice);
        Assert.Equal(Now.AddHours(1), request.QuotedAt);
    }

    [Fact]
    public void Different_requests_get_different_keys()
    {
        var first = Request().SetQuote(Usd(10m), 1, null, Now);
        var second = Request().SetQuote(Usd(10m), 1, null, Now);

        Assert.NotEqual(first, second);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    public void Price_must_be_positive(string amount)
    {
        var request = Request();

        Assert.Throws<DomainException>(() => request.SetQuote(Usd(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)), 7, null, Now));

        Assert.False(request.HasQuote);
        Assert.Null(request.QuoteTokenHash);
    }

    [Theory]
    [InlineData("10.001")]
    [InlineData("99.999")]
    public void Price_with_more_than_two_decimals_cannot_be_built_at_all(string amount)
    {
        // Money kendisi 2'den fazla ondalığı reddeder; SetQuote içindeki ondalık denetimi ikinci savunma hattıdır.
        Assert.Throws<ArgumentException>(() => Usd(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Theory]
    [InlineData("10")]
    [InlineData("10.5")]
    [InlineData("10.55")]
    [InlineData("0.01")]
    public void Prices_with_up_to_two_decimals_are_accepted(string amount)
    {
        var request = Request();

        var key = request.SetQuote(Usd(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)), 7, null, Now);

        Assert.NotNull(key);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(CustomRequest.MaxProductionDays + 1)]
    public void Production_days_outside_one_to_the_maximum_are_rejected(int days)
    {
        Assert.Throws<DomainException>(() => Request().SetQuote(Usd(50m), days, null, Now));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(CustomRequest.MaxProductionDays)]
    public void Production_days_at_the_limits_are_accepted(int days)
    {
        Assert.NotNull(Request().SetQuote(Usd(50m), days, null, Now));
    }

    [Fact]
    public void Too_long_message_is_rejected()
    {
        var message = new string('a', CustomRequest.QuoteMessageMaxLength + 1);

        Assert.Throws<DomainException>(() => Request().SetQuote(Usd(50m), 7, message, Now));
    }

    [Theory]
    [InlineData(CustomRequestStatus.New)]
    [InlineData(CustomRequestStatus.Closed)]
    public void Quoting_a_new_or_closed_request_moves_it_to_discussion(CustomRequestStatus before)
    {
        var request = Request();
        request.UpdateBySeller(before, null);

        request.SetQuote(Usd(50m), 7, null, Now);

        Assert.Equal(CustomRequestStatus.InDiscussion, request.Status);
    }

    [Theory]
    [InlineData(CustomRequestStatus.InDiscussion)]
    [InlineData(CustomRequestStatus.Accepted)]
    public void Quoting_keeps_the_other_statuses(CustomRequestStatus before)
    {
        var request = Request();
        request.UpdateBySeller(before, null);

        request.SetQuote(Usd(50m), 7, null, Now);

        Assert.Equal(before, request.Status);
    }

    [Fact]
    public void Paid_quote_is_accepted_and_can_no_longer_be_changed()
    {
        var request = Request();
        request.SetQuote(Usd(50m), 7, null, Now);
        request.LinkOrder(42);

        request.MarkQuotePaid();

        Assert.True(request.IsQuotePaid);
        Assert.Equal(CustomRequestStatus.Accepted, request.Status);
        Assert.Equal(42, request.OrderId);
        Assert.Throws<DomainException>(() => request.SetQuote(Usd(60m), 7, null, Now));
        Assert.Equal(Usd(50m), request.QuotePrice);
    }

    [Fact]
    public void Quote_key_matches_only_the_issued_key()
    {
        var request = Request();
        var key = request.SetQuote(Usd(50m), 7, null, Now)!;

        Assert.True(request.HasQuoteToken(key));
        Assert.False(request.HasQuoteToken(key + "x"));
        Assert.False(request.HasQuoteToken(key[..^1]));
        Assert.False(request.HasQuoteToken(key.ToUpperInvariant()));
        Assert.False(request.HasQuoteToken("wrong"));
        Assert.False(request.HasQuoteToken(null));
        Assert.False(request.HasQuoteToken(string.Empty));
    }

    [Fact]
    public void Request_without_a_quote_accepts_no_key()
    {
        var request = Request();

        Assert.False(request.HasQuoteToken("anything"));
        Assert.False(request.HasQuoteToken(null));
        Assert.False(request.HasQuote);
        Assert.Null(request.QuotePrice);
    }

    [Fact]
    public void Linking_an_order_does_not_mark_the_quote_paid()
    {
        var request = Request();
        request.SetQuote(Usd(50m), 7, null, Now);

        request.LinkOrder(7);
        request.LinkOrder(8);

        Assert.Equal(8, request.OrderId);
        Assert.False(request.IsQuotePaid);
        Assert.NotEqual(CustomRequestStatus.Accepted, request.Status);
    }

    [Fact]
    public void Protected_key_must_not_be_blank()
    {
        var request = Request();

        Assert.ThrowsAny<ArgumentException>(() => request.KeepProtectedQuoteToken(" "));
        request.KeepProtectedQuoteToken("cipher");
        Assert.Equal("cipher", request.ProtectedQuoteToken);
    }
}

public sealed class CustomOrderLineTests
{
    [Fact]
    public void Custom_line_has_no_product_and_a_single_unit_at_the_quoted_price()
    {
        var line = OrderLine.Custom("Özel sipariş OS-2612-ABCDE", "  Adaçayı yeşili  ", "uploads/x", new Money(120m, Currency.USD), 14);

        Assert.Null(line.ProductId);
        Assert.Equal(1, line.Quantity);
        Assert.Equal(120m, line.UnitPrice);
        Assert.Equal("Özel sipariş OS-2612-ABCDE", line.ProductName);
        Assert.Equal("Adaçayı yeşili", line.OptionsText);
        Assert.Equal("uploads/x", line.ImagePublicId);
        Assert.Equal(14, line.ProductionDaysMax);
    }

    [Fact]
    public void Long_name_and_details_are_truncated_to_the_column_sizes()
    {
        var line = OrderLine.Custom(new string('n', OrderLine.NameMaxLength + 50), new string('d', OrderLine.OptionsMaxLength + 50), null, new Money(10m, Currency.EUR), 3);

        Assert.Equal(OrderLine.NameMaxLength, line.ProductName.Length);
        Assert.Equal(OrderLine.OptionsMaxLength, line.OptionsText.Length);
        Assert.Null(line.ImagePublicId);
    }

    [Fact]
    public void Custom_line_without_details_is_allowed()
    {
        var line = OrderLine.Custom("Teklif", string.Empty, null, new Money(10m, Currency.TRY), 3);

        Assert.Equal(string.Empty, line.OptionsText);
    }

    [Fact]
    public void Null_details_are_rejected()
    {
        Assert.Throws<ArgumentNullException>(() => OrderLine.Custom("Teklif", null!, null, new Money(10m, Currency.TRY), 3));
    }

    [Fact]
    public void Order_placed_from_a_custom_line_totals_the_quote_plus_shipping()
    {
        var address = new Address("Ada Lovelace", "+49 30 1234567", "Unter den Linden 1", null, "Berlin", null, "10117", "DE");
        var line = OrderLine.Custom("Teklif", "x", null, new Money(100m, Currency.USD), 10);

        var (order, token) = Order.Place("en", "ada@example.com", address, [line], new Money(30m, Currency.USD), null, new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero));

        Assert.Equal(new Money(100m, Currency.USD), order.SubtotalMoney);
        Assert.Equal(new Money(130m, Currency.USD), order.TotalMoney);
        Assert.False(string.IsNullOrEmpty(token));
        Assert.Equal(10, order.ProductionDaysMax);
    }

    [Fact]
    public void Protected_access_token_is_kept_for_emails_and_must_not_be_blank()
    {
        var address = new Address("Ada Lovelace", "+49 30 1234567", "Unter den Linden 1", null, "Berlin", null, "10117", "DE");
        var line = OrderLine.Custom("Teklif", "x", null, new Money(100m, Currency.USD), 10);
        var (order, _) = Order.Place("en", "ada@example.com", address, [line], new Money(30m, Currency.USD), null, DateTimeOffset.UnixEpoch);

        Assert.ThrowsAny<ArgumentException>(() => order.KeepProtectedAccessToken(" "));
        order.KeepProtectedAccessToken("cipher");

        Assert.Equal("cipher", order.ProtectedAccessToken);
    }
}
