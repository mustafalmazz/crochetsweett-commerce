using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Content;

namespace CrochetSweett.UnitTests.Domain;

public sealed class HomeSlideTests
{
    private static readonly LocalizedText Title = new("Spring", "Bahar");

    private static HomeSlide NewSlide() => HomeSlide.Create("home/first", 1600, 900);

    [Fact]
    public void New_slide_is_active_and_keeps_its_photo()
    {
        var slide = NewSlide();

        Assert.True(slide.IsActive);
        Assert.Equal("home/first", slide.ImagePublicId);
        Assert.Equal(1600, slide.ImageWidth);
        Assert.Equal(900, slide.ImageHeight);
    }

    [Theory]
    [InlineData("", "Bahar")]
    [InlineData("Spring", "")]
    [InlineData("  ", "Bahar")]
    [InlineData("", "")]
    public void Title_is_required_in_both_languages(string en, string tr)
    {
        var slide = NewSlide();

        Assert.Throws<DomainException>(() =>
            slide.Update(new LocalizedText(en, tr), LocalizedText.Empty, LocalizedText.Empty, SlideLink.AllProducts, null, 0, true));
    }

    [Fact]
    public void Title_text_and_button_length_limits_are_enforced_in_either_language()
    {
        var slide = NewSlide();
        var longTitle = new string('a', HomeSlide.TitleMaxLength + 1);
        var longText = new string('b', HomeSlide.TextMaxLength + 1);
        var longButton = new string('c', HomeSlide.ButtonMaxLength + 1);

        Assert.Throws<DomainException>(() =>
            slide.Update(new LocalizedText(longTitle, "Bahar"), LocalizedText.Empty, LocalizedText.Empty, SlideLink.AllProducts, null, 0, true));
        Assert.Throws<DomainException>(() =>
            slide.Update(new LocalizedText("Spring", longTitle), LocalizedText.Empty, LocalizedText.Empty, SlideLink.AllProducts, null, 0, true));
        Assert.Throws<DomainException>(() =>
            slide.Update(Title, new LocalizedText(longText, string.Empty), LocalizedText.Empty, SlideLink.AllProducts, null, 0, true));
        Assert.Throws<DomainException>(() =>
            slide.Update(Title, LocalizedText.Empty, new LocalizedText(string.Empty, longButton), SlideLink.AllProducts, null, 0, true));
    }

    [Fact]
    public void Texts_exactly_at_the_limits_are_accepted()
    {
        var slide = NewSlide();

        slide.Update(
            new LocalizedText(new string('a', HomeSlide.TitleMaxLength), new string('b', HomeSlide.TitleMaxLength)),
            new LocalizedText(new string('c', HomeSlide.TextMaxLength), string.Empty),
            new LocalizedText(string.Empty, new string('d', HomeSlide.ButtonMaxLength)),
            SlideLink.AllProducts,
            null,
            0,
            true);

        Assert.Equal(HomeSlide.TitleMaxLength, slide.Title.En.Length);
    }

    [Theory]
    [InlineData(SlideLink.Category)]
    [InlineData(SlideLink.Product)]
    public void Category_and_product_links_need_a_target(SlideLink link)
    {
        var slide = NewSlide();

        Assert.Throws<DomainException>(() => slide.Update(Title, LocalizedText.Empty, LocalizedText.Empty, link, null, 0, true));
        Assert.Throws<DomainException>(() => slide.Update(Title, LocalizedText.Empty, LocalizedText.Empty, link, 0, 0, true));
        Assert.Throws<DomainException>(() => slide.Update(Title, LocalizedText.Empty, LocalizedText.Empty, link, -4, 0, true));
    }

    [Theory]
    [InlineData(SlideLink.Category)]
    [InlineData(SlideLink.Product)]
    public void Category_and_product_links_keep_their_target(SlideLink link)
    {
        var slide = NewSlide();

        slide.Update(Title, LocalizedText.Empty, LocalizedText.Empty, link, 7, 2, false);

        Assert.Equal(link, slide.Link);
        Assert.Equal(7, slide.LinkTargetId);
        Assert.Equal(2, slide.SortOrder);
        Assert.False(slide.IsActive);
    }

    [Theory]
    [InlineData(SlideLink.AllProducts)]
    [InlineData(SlideLink.CustomOrder)]
    public void Other_links_drop_any_target(SlideLink link)
    {
        var slide = NewSlide();
        slide.Update(Title, LocalizedText.Empty, LocalizedText.Empty, SlideLink.Product, 7, 0, true);

        slide.Update(Title, LocalizedText.Empty, LocalizedText.Empty, link, 7, 0, true);

        Assert.Null(slide.LinkTargetId);
    }

    [Fact]
    public void Unknown_link_value_is_rejected()
    {
        var slide = NewSlide();

        Assert.Throws<DomainException>(() => slide.Update(Title, LocalizedText.Empty, LocalizedText.Empty, (SlideLink)99, null, 0, true));
    }

    [Fact]
    public void Failed_update_leaves_the_slide_unchanged()
    {
        var slide = NewSlide();
        slide.Update(Title, LocalizedText.Empty, LocalizedText.Empty, SlideLink.CustomOrder, null, 1, true);

        Assert.Throws<DomainException>(() =>
            slide.Update(new LocalizedText("x", string.Empty), LocalizedText.Empty, LocalizedText.Empty, SlideLink.AllProducts, null, 5, false));

        Assert.Equal("Spring", slide.Title.En);
        Assert.Equal(SlideLink.CustomOrder, slide.Link);
        Assert.Equal(1, slide.SortOrder);
        Assert.True(slide.IsActive);
    }

    [Fact]
    public void Replacing_the_photo_returns_the_previous_public_id()
    {
        var slide = NewSlide();

        var previous = slide.ReplaceImage("home/second", 800, 600);

        Assert.Equal("home/first", previous);
        Assert.Equal("home/second", slide.ImagePublicId);
        Assert.Equal(800, slide.ImageWidth);
        Assert.Equal(600, slide.ImageHeight);
    }

    [Fact]
    public void New_slide_focus_is_centered()
    {
        var slide = NewSlide();

        Assert.Equal(50, slide.FocusX);
        Assert.Equal(50, slide.FocusY);
    }

    [Theory]
    [InlineData(20, 80, 20, 80)]
    [InlineData(0, 100, 0, 100)]
    [InlineData(-5, 140, 0, 100)]
    [InlineData(int.MinValue, int.MaxValue, 0, 100)]
    public void Focus_is_clamped_to_0_100(int x, int y, int expectedX, int expectedY)
    {
        var slide = NewSlide();

        slide.SetFocus(x, y);

        Assert.Equal(expectedX, slide.FocusX);
        Assert.Equal(expectedY, slide.FocusY);
    }

    [Fact]
    public void Replacing_the_photo_resets_focus_to_center()
    {
        var slide = NewSlide();
        slide.SetFocus(10, 90);

        slide.ReplaceImage("home/second", 800, 600);

        Assert.Equal(50, slide.FocusX);
        Assert.Equal(50, slide.FocusY);
    }

    [Fact]
    public void Failed_photo_replacement_keeps_the_focus()
    {
        var slide = NewSlide();
        slide.SetFocus(10, 90);

        Assert.Throws<DomainException>(() => slide.ReplaceImage(" ", 800, 600));

        Assert.Equal(10, slide.FocusX);
        Assert.Equal(90, slide.FocusY);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Replacing_the_photo_with_a_blank_id_fails_and_keeps_the_old_one(string blank)
    {
        var slide = NewSlide();

        Assert.Throws<DomainException>(() => slide.ReplaceImage(blank, 800, 600));
        Assert.Throws<DomainException>(() => HomeSlide.Create(blank, 800, 600));

        Assert.Equal("home/first", slide.ImagePublicId);
        Assert.Equal(1600, slide.ImageWidth);
    }

    [Theory]
    [InlineData(0, 600)]
    [InlineData(800, 0)]
    [InlineData(-1, -1)]
    public void Replacing_the_photo_with_bad_dimensions_fails(int width, int height)
    {
        var slide = NewSlide();

        Assert.Throws<DomainException>(() => slide.ReplaceImage("home/second", width, height));

        Assert.Equal("home/first", slide.ImagePublicId);
    }
}
