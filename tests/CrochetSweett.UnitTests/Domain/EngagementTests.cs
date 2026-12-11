using System.Globalization;
using System.Text.RegularExpressions;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Engagement;

namespace CrochetSweett.UnitTests.Domain;

public sealed class ContactMessageTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Valid_message_is_created_trimmed()
    {
        var message = ContactMessage.Create("  Ayşe  ", " ayse@example.com ", null, " Merhaba ", "tr", Now);

        Assert.Equal("Ayşe", message.Name);
        Assert.Equal("ayse@example.com", message.Email);
        Assert.Equal("Merhaba", message.Message);
        Assert.Null(message.OrderNumber);
        Assert.Equal("tr", message.Culture);
        Assert.Equal(Now, message.CreatedAt);
        Assert.False(message.IsHandled);
    }

    [Theory]
    [InlineData(null, "a@example.com", "hi", EngagementErrors.Name)]
    [InlineData("  ", "a@example.com", "hi", EngagementErrors.Name)]
    [InlineData("Ada", null, "hi", EngagementErrors.Email)]
    [InlineData("Ada", "not-an-email", "hi", EngagementErrors.Email)]
    [InlineData("Ada", "a@example.com", null, EngagementErrors.Message)]
    [InlineData("Ada", "a@example.com", "   ", EngagementErrors.Message)]
    public void Missing_or_invalid_field_fails_with_a_resource_key(string? name, string? email, string? text, string expectedKey)
    {
        var ex = Assert.Throws<DomainException>(() => ContactMessage.Create(name, email, null, text, "en", Now));

        Assert.Equal(expectedKey, ex.Message);
        Assert.StartsWith("Validation.", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Too_long_fields_fail_with_their_keys()
    {
        var name = Assert.Throws<DomainException>(() => ContactMessage.Create(new string('a', ContactMessage.NameMaxLength + 1), "a@example.com", null, "hi", "en", Now));
        var body = Assert.Throws<DomainException>(() => ContactMessage.Create("Ada", "a@example.com", null, new string('a', ContactMessage.MessageMaxLength + 1), "en", Now));
        var order = Assert.Throws<DomainException>(() => ContactMessage.Create("Ada", "a@example.com", new string('1', ContactMessage.OrderNumberMaxLength + 1), "hi", "en", Now));

        Assert.Equal(EngagementErrors.Name, name.Message);
        Assert.Equal(EngagementErrors.Message, body.Message);
        Assert.Equal(EngagementErrors.OrderNumber, order.Message);
    }

    [Fact]
    public void Unknown_culture_is_rejected()
    {
        Assert.Throws<DomainException>(() => ContactMessage.Create("Ada", "a@example.com", null, "hi", "de", Now));
    }

    [Fact]
    public void Order_number_is_upper_cased_even_under_turkish_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");

            var message = ContactMessage.Create("Ada", "a@example.com", " cs-2612-ixdi ", "hi", "en", Now);

            Assert.Equal("CS-2612-IXDI", message.OrderNumber);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Blank_order_number_becomes_null()
    {
        Assert.Null(ContactMessage.Create("Ada", "a@example.com", "  ", "hi", "en", Now).OrderNumber);
    }

    [Fact]
    public void Marking_handled_twice_keeps_the_first_time_and_can_be_undone()
    {
        var message = ContactMessage.Create("Ada", "a@example.com", null, "hi", "en", Now);

        message.MarkHandled(true, Now.AddHours(1));
        message.MarkHandled(true, Now.AddHours(5));

        Assert.True(message.IsHandled);
        Assert.Equal(Now.AddHours(1), message.HandledAt);

        message.MarkHandled(false, Now.AddHours(6));

        Assert.False(message.IsHandled);
        Assert.Null(message.HandledAt);
    }
}

public sealed partial class CustomRequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    [GeneratedRegex("^OS-[0-9]{4}-[A-HJ-NP-Z2-9]{5}$")]
    private static partial Regex NumberFormat();

    private static CustomRequestDraft Draft(
        string? name = "Can Yılmaz",
        string? email = "can@example.com",
        string? phone = null,
        int? productId = null,
        string? productName = null,
        string? description = "Mavi bir battaniye",
        string? country = null,
        string culture = "tr") =>
        new(name, email, phone, productId, productName, description, null, null, null, null, country, culture);

    [Fact]
    public void Number_uses_year_month_and_an_unambiguous_random_part()
    {
        var request = CustomRequest.Create(Draft(), [], Now);

        Assert.Matches(NumberFormat(), request.Number);
        Assert.StartsWith("OS-2612-", request.Number, StringComparison.Ordinal);
        Assert.Equal(CustomRequestStatus.New, request.Status);
    }

    [Fact]
    public void Regenerated_number_keeps_the_format_for_the_new_month()
    {
        var request = CustomRequest.Create(Draft(), [], Now);

        request.RegenerateNumber(new DateTimeOffset(2027, 1, 3, 0, 0, 0, TimeSpan.Zero));

        Assert.Matches(NumberFormat(), request.Number);
        Assert.StartsWith("OS-2701-", request.Number, StringComparison.Ordinal);
    }

    [Fact]
    public void Up_to_three_photos_are_kept_in_order_and_a_fourth_is_rejected()
    {
        CustomerPhoto Photo(string id) => new(id, 100, 100);

        var request = CustomRequest.Create(Draft(), [Photo("a"), Photo("b"), Photo("c")], Now);

        Assert.Equal(["a", "b", "c"], request.Photos.Select(p => p.PublicId));
        Assert.Equal([0, 1, 2], request.Photos.Select(p => p.SortOrder));

        var ex = Assert.Throws<DomainException>(() => CustomRequest.Create(Draft(), [Photo("a"), Photo("b"), Photo("c"), Photo("d")], Now));
        Assert.Equal(EngagementErrors.Photos, ex.Message);
    }

    [Theory]
    [InlineData(null, "can@example.com", "x", EngagementErrors.Name)]
    [InlineData("Can", "bad", "x", EngagementErrors.Email)]
    [InlineData("Can", "can@example.com", " ", EngagementErrors.Description)]
    public void Required_fields_fail_with_resource_keys(string? name, string? email, string? description, string expectedKey)
    {
        var ex = Assert.Throws<DomainException>(() => CustomRequest.Create(Draft(name: name, email: email, description: description), [], Now));

        Assert.Equal(expectedKey, ex.Message);
    }

    [Fact]
    public void Phone_is_optional_but_needs_seven_digits_when_given()
    {
        Assert.Null(CustomRequest.Create(Draft(phone: " "), [], Now).Phone);
        Assert.Equal("+49 151 1234 5678", CustomRequest.Create(Draft(phone: "+49 151 1234 5678"), [], Now).Phone);

        var ex = Assert.Throws<DomainException>(() => CustomRequest.Create(Draft(phone: "12-34"), [], Now));
        Assert.Equal(EngagementErrors.Phone, ex.Message);
    }

    [Fact]
    public void Country_is_upper_cased_and_inspiration_name_needs_a_product()
    {
        var request = CustomRequest.Create(Draft(country: " de ", productId: null, productName: "Ignored"), [], Now);
        var inspired = CustomRequest.Create(Draft(productId: 7, productName: "Sunburst Bag"), [], Now);

        Assert.Equal("DE", request.CountryCode);
        Assert.Null(request.ProductName);
        Assert.Equal("Sunburst Bag", inspired.ProductName);
        Assert.Equal(7, inspired.ProductId);
    }

    [Fact]
    public void Unknown_culture_is_rejected()
    {
        Assert.Throws<DomainException>(() => CustomRequest.Create(Draft(culture: "fr"), [], Now));
    }

    [Fact]
    public void Seller_updates_status_and_note()
    {
        var request = CustomRequest.Create(Draft(), [], Now);

        request.UpdateBySeller(CustomRequestStatus.InDiscussion, "  Fiyat 900 TL  ");

        Assert.Equal(CustomRequestStatus.InDiscussion, request.Status);
        Assert.Equal("Fiyat 900 TL", request.SellerNote);

        request.UpdateBySeller(CustomRequestStatus.Closed, "  ");

        Assert.Equal(CustomRequestStatus.Closed, request.Status);
        Assert.Null(request.SellerNote);
    }

    [Fact]
    public void Seller_update_rejects_unknown_status_and_too_long_note()
    {
        var request = CustomRequest.Create(Draft(), [], Now);

        Assert.Throws<DomainException>(() => request.UpdateBySeller((CustomRequestStatus)99, null));
        Assert.Throws<DomainException>(() => request.UpdateBySeller(CustomRequestStatus.New, new string('a', CustomRequest.SellerNoteMaxLength + 1)));
        Assert.Equal(CustomRequestStatus.New, request.Status);
    }
}

public sealed class ProductReviewTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    private static ProductReview Review(int rating = 5, string? author = "Ada", string? body = "Harika", string culture = "en", IReadOnlyCollection<CustomerPhoto>? photos = null) =>
        ProductReview.Create(1, 2, 3, rating, author, body, "DE", culture, photos ?? []);

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(-1)]
    public void Rating_outside_one_to_five_is_rejected(int rating)
    {
        var ex = Assert.Throws<DomainException>(() => Review(rating));

        Assert.Equal(EngagementErrors.Rating, ex.Message);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void Boundary_ratings_are_accepted_and_start_pending(int rating)
    {
        var review = Review(rating);

        Assert.Equal(rating, review.Rating);
        Assert.Equal(ReviewStatus.Pending, review.Status);
        Assert.Null(review.PublishedAt);
    }

    [Fact]
    public void Author_and_body_are_required_with_resource_keys()
    {
        Assert.Equal(EngagementErrors.Name, Assert.Throws<DomainException>(() => Review(author: " ")).Message);
        Assert.Equal(EngagementErrors.ReviewBody, Assert.Throws<DomainException>(() => Review(body: null)).Message);
        Assert.Equal(
            EngagementErrors.ReviewBody,
            Assert.Throws<DomainException>(() => Review(body: new string('a', ProductReview.BodyMaxLength + 1))).Message);
    }

    [Fact]
    public void More_than_three_photos_are_rejected()
    {
        var photos = Enumerable.Range(0, 4).Select(i => new CustomerPhoto("p" + i, 10, 10)).ToList();

        Assert.Equal(EngagementErrors.Photos, Assert.Throws<DomainException>(() => Review(photos: photos)).Message);
    }

    [Fact]
    public void Approving_sets_the_published_time_only_once()
    {
        var review = Review();

        review.Approve(Now);
        review.Reject();
        review.Approve(Now.AddDays(2));

        Assert.Equal(ReviewStatus.Approved, review.Status);
        Assert.Equal(Now, review.PublishedAt);
    }

    [Fact]
    public void Rejecting_does_not_publish()
    {
        var review = Review();

        review.Reject();

        Assert.Equal(ReviewStatus.Rejected, review.Status);
        Assert.Null(review.PublishedAt);
    }

    [Fact]
    public void Reply_is_trimmed_and_blank_removes_it()
    {
        var review = Review();

        review.Reply("  Thank you!  ");
        Assert.Equal("Thank you!", review.SellerReply);

        review.Reply("   ");
        Assert.Null(review.SellerReply);

        Assert.Throws<DomainException>(() => review.Reply(new string('a', ProductReview.ReplyMaxLength + 1)));
    }

    [Fact]
    public void Unknown_culture_is_rejected()
    {
        Assert.Throws<DomainException>(() => Review(culture: "xx"));
    }
}

public sealed class FreeShippingProgressTests
{
    private static FreeShippingProgress Progress(decimal threshold, decimal remaining) =>
        new(new Money(threshold, Currency.USD), new Money(remaining, Currency.USD));

    [Fact]
    public void Nothing_remaining_means_reached_and_full_bar()
    {
        var progress = Progress(100m, 0m);

        Assert.True(progress.Reached);
        Assert.Equal(100, progress.PercentStep);
    }

    [Theory]
    [InlineData(100, 100, 0)]
    [InlineData(100, 99, 0)]
    [InlineData(100, 90, 10)]
    [InlineData(100, 35, 60)]
    [InlineData(100, 10, 90)]
    [InlineData(100, 1, 90)]
    [InlineData(150, 50, 60)]
    public void Percent_is_rounded_down_to_a_multiple_of_ten(decimal threshold, decimal remaining, int expected)
    {
        var progress = Progress(threshold, remaining);

        Assert.False(progress.Reached);
        Assert.Equal(expected, progress.PercentStep);
    }
}
