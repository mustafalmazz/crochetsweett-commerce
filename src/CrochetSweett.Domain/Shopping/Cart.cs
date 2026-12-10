using System.Globalization;
using CrochetSweett.Domain.Common;

namespace CrochetSweett.Domain.Shopping;

/// <summary>
/// Misafir sepeti. Kimliği tahmin edilemez bir Guid'dir ve cookie'de taşınır. Fiyat SAKLANMAZ: her gösterimde
/// güncel fiyatla yeniden hesaplanır (fiyat sadece sipariş oluşturulurken kopyalanır).
/// Aynı ürün + aynı seçenekler tek satırda birleşir.
/// </summary>
public sealed class Cart : IAuditable
{
    /// <summary>El yapımı, siparişe göre üretim: bir satırda makul üst sınır.</summary>
    public const int MaxQuantityPerLine = 10;

    public const int MaxLines = 30;

    private readonly List<CartItem> _items = [];

    private Cart()
    {
    }

    public Guid Id { get; private set; }

    public IReadOnlyList<CartItem> Items => _items;

    public int TotalQuantity => _items.Sum(i => i.Quantity);

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static Cart Create() => new() { Id = Guid.NewGuid() };

    /// <summary>Satırı ekler ya da var olan satırın adedini artırır. Sınır aşılırsa adet sınıra çekilir ve false döner.</summary>
    public bool Add(int productId, IEnumerable<int> optionValueIds, int quantity)
    {
        ArgumentNullException.ThrowIfNull(optionValueIds);
        if (quantity < 1)
        {
            throw new DomainException("Adet en az 1 olmalı.");
        }

        var key = CartItem.KeyOf(optionValueIds);
        var existing = _items.FirstOrDefault(i => i.ProductId == productId && i.OptionValueIds == key);
        if (existing is null)
        {
            if (_items.Count >= MaxLines)
            {
                throw new CartFullException();
            }

            var added = new CartItem(productId, key, Math.Min(quantity, MaxQuantityPerLine));
            _items.Add(added);
            return quantity <= MaxQuantityPerLine;
        }

        var wanted = existing.Quantity + quantity;
        existing.Quantity = Math.Min(wanted, MaxQuantityPerLine);
        return wanted <= MaxQuantityPerLine;
    }

    /// <summary>0 satırı siler; üst sınırın üstü sınıra çekilir. Satır yoksa false.</summary>
    public bool SetQuantity(int itemId, int quantity)
    {
        var item = _items.FirstOrDefault(i => i.Id == itemId);
        if (item is null)
        {
            return false;
        }

        if (quantity <= 0)
        {
            _items.Remove(item);
        }
        else
        {
            item.Quantity = Math.Min(quantity, MaxQuantityPerLine);
        }

        return true;
    }

    public bool Remove(int itemId) => SetQuantity(itemId, 0);

    public void Clear() => _items.Clear();
}

public sealed class CartItem : Entity
{
    private CartItem()
    {
        OptionValueIds = string.Empty;
    }

    internal CartItem(int productId, string optionValueIds, int quantity)
    {
        ProductId = productId;
        OptionValueIds = optionValueIds;
        Quantity = quantity;
    }

    public int ProductId { get; private set; }

    /// <summary>Seçilen seçenek değerleri, sıralı ve virgülle ayrılmış ("12,40"). Aynı seçim her zaman aynı metni verir.</summary>
    public string OptionValueIds { get; private set; }

    public int Quantity { get; internal set; }

    public IReadOnlyList<int> SelectedValueIds =>
        OptionValueIds.Length == 0
            ? []
            : [.. OptionValueIds.Split(',').Select(s => int.Parse(s, NumberStyles.None, CultureInfo.InvariantCulture))];

    internal static string KeyOf(IEnumerable<int> ids) =>
        string.Join(',', ids.Distinct().Order().Select(id => id.ToString(CultureInfo.InvariantCulture)));
}

/// <summary>Sepette çok fazla farklı satır var (<see cref="Cart.MaxLines"/>).</summary>
public sealed class CartFullException : DomainException
{
    public CartFullException()
        : base("Sepet dolu.")
    {
    }

    public CartFullException(string message)
        : base(message)
    {
    }

    public CartFullException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
