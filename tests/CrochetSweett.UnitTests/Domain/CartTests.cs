using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Shopping;

namespace CrochetSweett.UnitTests.Domain;

public sealed class CartTests
{
    [Fact]
    public void Same_product_and_options_in_any_order_merge_into_one_line()
    {
        var cart = Cart.Create();

        Assert.True(cart.Add(7, [40, 12], 1));
        Assert.True(cart.Add(7, [12, 40], 2));

        var item = Assert.Single(cart.Items);
        Assert.Equal(3, item.Quantity);
        Assert.Equal("12,40", item.OptionValueIds);
        Assert.Equal([12, 40], item.SelectedValueIds);
    }

    [Fact]
    public void Different_options_or_product_make_separate_lines()
    {
        var cart = Cart.Create();

        cart.Add(7, [12], 1);
        cart.Add(7, [13], 1);
        cart.Add(8, [12], 1);
        cart.Add(8, [], 2);

        Assert.Equal(4, cart.Items.Count);
        Assert.Equal(5, cart.TotalQuantity);
        Assert.Empty(cart.Items[3].SelectedValueIds);
    }

    [Fact]
    public void Quantity_is_capped_per_line_and_reported()
    {
        var cart = Cart.Create();

        Assert.True(cart.Add(1, [], Cart.MaxQuantityPerLine));
        Assert.False(cart.Add(1, [], 1));
        Assert.Equal(Cart.MaxQuantityPerLine, cart.Items[0].Quantity);

        Assert.False(cart.Add(2, [], Cart.MaxQuantityPerLine + 5));
        Assert.Equal(Cart.MaxQuantityPerLine, cart.Items[1].Quantity);
    }

    [Fact]
    public void Adding_zero_or_negative_is_rejected()
    {
        var cart = Cart.Create();

        Assert.Throws<DomainException>(() => cart.Add(1, [], 0));
        Assert.Throws<DomainException>(() => cart.Add(1, [], -3));
    }

    [Fact]
    public void Too_many_distinct_lines_throw_cart_full()
    {
        var cart = Cart.Create();
        for (var i = 0; i < Cart.MaxLines; i++)
        {
            cart.Add(i + 1, [], 1);
        }

        Assert.Throws<CartFullException>(() => cart.Add(999, [], 1));
        Assert.True(cart.Add(1, [], 1)); // var olan satır yine artırılabilir
    }

    [Fact]
    public void Set_quantity_updates_caps_and_zero_removes()
    {
        var cart = Cart.Create();
        cart.Add(1, [], 1);
        var item = cart.Items[0];

        Assert.True(cart.SetQuantity(item.Id, 4));
        Assert.Equal(4, item.Quantity);
        Assert.True(cart.SetQuantity(item.Id, 99));
        Assert.Equal(Cart.MaxQuantityPerLine, item.Quantity);
        Assert.False(cart.SetQuantity(item.Id + 12345, 1));
        Assert.True(cart.Remove(item.Id));
        Assert.Empty(cart.Items);
    }

    [Fact]
    public void New_carts_get_unguessable_distinct_ids()
    {
        Assert.NotEqual(Cart.Create().Id, Cart.Create().Id);
        Assert.NotEqual(Guid.Empty, Cart.Create().Id);
    }
}
