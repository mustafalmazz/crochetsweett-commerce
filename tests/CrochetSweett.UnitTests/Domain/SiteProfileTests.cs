using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Content;

namespace CrochetSweett.UnitTests.Domain;

public sealed class SiteProfileTests
{
    [Theory]
    [InlineData("+90 532 123 45 67", "905321234567")]
    [InlineData("0532 123 45 67", "905321234567")]
    [InlineData("05321234567", "905321234567")]
    [InlineData("0090 532 123 45 67", "905321234567")]
    [InlineData("905321234567", "905321234567")]
    [InlineData("+1 (555) 123-4567", "15551234567")]
    [InlineData("+49 30 1234567", "49301234567")]
    public void WhatsApp_number_is_reduced_to_international_digits(string typed, string expected)
    {
        var profile = SiteProfile.Create();

        profile.UpdateContact(typed, null, null);

        Assert.Equal(expected, profile.WhatsAppNumber);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_contact_values_clear_the_channels(string? blank)
    {
        var profile = SiteProfile.Create();
        profile.UpdateContact("+90 532 123 45 67", "merhaba@example.com", "crochetsweett");

        profile.UpdateContact(blank, blank, blank);

        Assert.Null(profile.WhatsAppNumber);
        Assert.Null(profile.ContactEmail);
        Assert.Null(profile.InstagramHandle);
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("+90 532")]
    [InlineData("1234567890123456")]
    [InlineData("+90 532 123 45 6x")]
    [InlineData("call me")]
    public void WhatsApp_number_that_is_too_short_too_long_or_has_letters_is_rejected(string typed)
    {
        var profile = SiteProfile.Create();

        Assert.Throws<DomainException>(() => profile.UpdateContact(typed, null, null));
    }

    [Theory]
    [InlineData("@crochetsweett", "crochetsweett")]
    [InlineData("  crochet.sweett_1  ", "crochet.sweett_1")]
    [InlineData("https://www.instagram.com/crochetsweett/", "crochetsweett")]
    [InlineData("instagram.com/crochetsweett", "crochetsweett")]
    [InlineData("HTTPS://WWW.INSTAGRAM.COM/@Crochet", "Crochet")]
    public void Instagram_handle_loses_at_sign_url_and_trailing_slash(string typed, string expected)
    {
        var profile = SiteProfile.Create();

        profile.UpdateContact(null, null, typed);

        Assert.Equal(expected, profile.InstagramHandle);
    }

    [Theory]
    [InlineData("bad name")]
    [InlineData("https://instagram.com/crochetsweett?hl=en")]
    [InlineData("@")]
    [InlineData("a-b")]
    [InlineData("abcdefghijklmnopqrstuvwxyz12345")] // 31 karakter
    public void Invalid_instagram_handle_is_rejected(string typed)
    {
        var profile = SiteProfile.Create();

        Assert.Throws<DomainException>(() => profile.UpdateContact(null, null, typed));
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("a@b")]
    [InlineData("two words@example.com")]
    public void Invalid_contact_email_is_rejected(string typed)
    {
        var profile = SiteProfile.Create();

        Assert.Throws<DomainException>(() => profile.UpdateContact(null, typed, null));
    }

    [Fact]
    public void Contact_email_is_trimmed()
    {
        var profile = SiteProfile.Create();

        profile.UpdateContact(null, "  merhaba@example.com ", null);

        Assert.Equal("merhaba@example.com", profile.ContactEmail);
    }

    [Fact]
    public void About_page_needs_both_languages()
    {
        var profile = SiteProfile.Create();
        Assert.False(profile.HasAbout);

        profile.UpdateAbout("Hikayemiz", null);
        Assert.False(profile.HasAbout);

        profile.UpdateAbout("Hikayemiz", "Our story");
        Assert.True(profile.HasAbout);
    }

    [Fact]
    public void About_text_is_normalized_and_length_limited()
    {
        var profile = SiteProfile.Create();

        profile.UpdateAbout("  satir1\r\nsatir2  ", "one\r\ntwo");

        Assert.Equal("satir1\nsatir2", profile.AboutTr);
        Assert.Equal("one\ntwo", profile.AboutEn);
        Assert.Throws<DomainException>(() => profile.UpdateAbout(new string('a', SiteProfile.AboutMaxLength + 1), "x"));
    }

    [Fact]
    public void Replacing_the_about_image_returns_the_previous_public_id()
    {
        var profile = SiteProfile.Create();

        Assert.Null(profile.SetAboutImage("about/one", 800, 600));
        Assert.Equal("about/one", profile.SetAboutImage("about/two", 1000, 700));
        Assert.Equal("about/two", profile.SetAboutImage(null, 0, 0));
        Assert.Null(profile.AboutImagePublicId);
        Assert.Null(profile.AboutImageWidth);
    }

    [Fact]
    public void New_profile_about_focus_is_centered()
    {
        var profile = SiteProfile.Create();

        Assert.Equal(50, profile.AboutFocusX);
        Assert.Equal(50, profile.AboutFocusY);
    }

    [Theory]
    [InlineData(20, 80, 20, 80)]
    [InlineData(0, 100, 0, 100)]
    [InlineData(-5, 140, 0, 100)]
    [InlineData(int.MinValue, int.MaxValue, 0, 100)]
    public void About_focus_is_clamped_to_0_100(int x, int y, int expectedX, int expectedY)
    {
        var profile = SiteProfile.Create();

        profile.SetAboutFocus(x, y);

        Assert.Equal(expectedX, profile.AboutFocusX);
        Assert.Equal(expectedY, profile.AboutFocusY);
    }

    [Fact]
    public void Setting_the_about_image_resets_focus_to_center()
    {
        var profile = SiteProfile.Create();
        profile.SetAboutImage("about/one", 800, 600);
        profile.SetAboutFocus(10, 90);

        profile.SetAboutImage("about/two", 1000, 700);

        Assert.Equal(50, profile.AboutFocusX);
        Assert.Equal(50, profile.AboutFocusY);
    }
}

public sealed class FaqItemTests
{
    [Fact]
    public void Question_and_answer_need_both_languages()
    {
        var complete = new LocalizedText("Question?", "Soru?");
        var missingTr = new LocalizedText("Answer", string.Empty);

        Assert.Throws<DomainException>(() => FaqItem.Create(complete, missingTr, 0));
        Assert.Throws<DomainException>(() => FaqItem.Create(new LocalizedText("Question?", string.Empty), new LocalizedText("A", "C"), 0));
    }

    [Fact]
    public void Too_long_question_or_answer_is_rejected()
    {
        var answer = new LocalizedText("A", "C");

        Assert.Throws<DomainException>(() => FaqItem.Create(new LocalizedText(new string('q', FaqItem.QuestionMaxLength + 1), "Soru"), answer, 0));
        Assert.Throws<DomainException>(() => FaqItem.Create(new LocalizedText("Q", "S"), new LocalizedText(new string('a', FaqItem.AnswerMaxLength + 1), "C"), 0));
    }

    [Fact]
    public void Answer_line_breaks_are_normalized()
    {
        var item = FaqItem.Create(new LocalizedText("Q", "S"), new LocalizedText(" one\r\ntwo ", " bir\r\niki "), 3);

        Assert.Equal("one\ntwo", item.Answer.En);
        Assert.Equal("bir\niki", item.Answer.Tr);
        Assert.Equal(3, item.SortOrder);
    }
}
