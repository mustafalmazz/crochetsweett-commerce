using System.Globalization;
using CrochetSweett.Application.Notifications;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Web.Content;
using CrochetSweett.Web.Localization;
using CrochetSweett.Web.Pricing;
using Microsoft.Extensions.Localization;

namespace CrochetSweett.Web.Email;

/// <summary>
/// Giden kutusundaki kaydı e-postaya çevirir. Müşteri e-postaları siparişin/talebin dilinde (resx "Email.*"), satıcı
/// e-postaları Türkçe. İçerik gönderim anında kayıttan okunur; kayıt silinmişse null döner (e-posta atlanır).
/// </summary>
public sealed class EmailComposer(INotificationData data, IStringLocalizer<SharedResource> localizer)
{
    public async Task<EmailEnvelope?> ComposeAsync(PendingEmail email, string baseUrl, string? sellerAddress, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);
        var culture = string.Equals(email.Culture, SiteCultures.Turkish, StringComparison.Ordinal) ? SiteCultures.Turkish : SiteCultures.English;

        // Resx ve sayı biçimi bu metodun (ve çağırdıklarının) içinde müşterinin dilinde; async akışta geri yüklenir.
        var previous = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        var target = email.Recipient is null ? CultureInfo.GetCultureInfo(SiteCultures.Turkish) : CultureInfo.GetCultureInfo(culture);
        CultureInfo.CurrentCulture = target;
        CultureInfo.CurrentUICulture = target;
        try
        {
            return email.Kind switch
            {
                EmailKind.OrderConfirmed or EmailKind.OrderInProduction or EmailKind.OrderShipped =>
                    await data.OrderAsync(email.ReferenceId, cancellationToken) is { } order
                        ? CustomerOrder(email.Kind, order, email.Recipient, baseUrl, sellerAddress)
                        : null,
                EmailKind.CustomQuoteReady =>
                    await data.CustomRequestAsync(email.ReferenceId, cancellationToken) is { } quote && quote.QuoteKey is not null && quote.QuotePrice is not null
                        ? CustomerQuote(quote, email.Recipient, baseUrl, sellerAddress)
                        : null,
                EmailKind.SellerNewOrder when sellerAddress is not null =>
                    await data.OrderAsync(email.ReferenceId, cancellationToken) is { } order ? SellerOrder(order, sellerAddress, baseUrl) : null,
                EmailKind.SellerNewMessage when sellerAddress is not null =>
                    await data.MessageAsync(email.ReferenceId, cancellationToken) is { } message ? SellerMessage(message, sellerAddress, baseUrl) : null,
                EmailKind.SellerNewCustomRequest when sellerAddress is not null =>
                    await data.CustomRequestAsync(email.ReferenceId, cancellationToken) is { } request ? SellerRequest(request, sellerAddress, baseUrl) : null,
                EmailKind.SellerNewReview when sellerAddress is not null =>
                    await data.ReviewAsync(email.ReferenceId, cancellationToken) is { } review ? SellerReview(review, sellerAddress, baseUrl) : null,
                _ => null,
            };
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = previous;
        }
    }

    // ---- Müşteri

    private EmailEnvelope? CustomerOrder(EmailKind kind, OrderEmailData order, string? recipient, string baseUrl, string? seller)
    {
        var to = recipient ?? order.Email;
        var orderUrl = order.AccessKey is null ? null : $"{baseUrl}/{order.Culture}/orders/{Uri.EscapeDataString(order.Number)}?key={Uri.EscapeDataString(order.AccessKey)}";
        var layout = new EmailLayout().Eyebrow(T("Email.OrderLabel", order.Number));
        string subject;
        string preheader;

        switch (kind)
        {
            case EmailKind.OrderConfirmed:
                subject = T("Email.Confirmed.Subject", order.Number);
                preheader = T("Email.Confirmed.Preheader");
                layout.Heading(T("Email.Confirmed.Heading", FirstName(order.ShippingAddress.FullName)))
                    .Paragraph(T("Email.Confirmed.Body", Math.Max(order.ProductionDaysMax, 1)));
                AddButton(layout, orderUrl);
                layout.Items(Lines(order), Totals(order));
                layout.Facts([
                    (T("Email.ShipTo"), AddressText(order.ShippingAddress)),
                    (T("Email.Note"), order.CustomerNote),
                ]);

                // Mesafeli satış: sözleşmenin teyidi için ön bilgilendirme formu ve sözleşme bağlantıları.
                layout.Links(T("Email.Confirmed.Legal"), [
                    (T("Legal.Title.PreInformation"), LegalUrl(baseUrl, order.Culture, CrochetSweett.Domain.Content.LegalDocumentKind.PreInformation)),
                    (T("Legal.Title.DistanceSales"), LegalUrl(baseUrl, order.Culture, CrochetSweett.Domain.Content.LegalDocumentKind.DistanceSales)),
                    (T("Legal.Title.Returns"), LegalUrl(baseUrl, order.Culture, CrochetSweett.Domain.Content.LegalDocumentKind.Returns)),
                ]);
                break;

            case EmailKind.OrderInProduction:
                subject = T("Email.Production.Subject", order.Number);
                preheader = T("Email.Production.Preheader");
                layout.Heading(T("Email.Production.Heading"))
                    .Paragraph(T("Email.Production.Body", order.Number));
                AddButton(layout, orderUrl);
                break;

            case EmailKind.OrderShipped:
                subject = T("Email.Shipped.Subject", order.Number);
                preheader = T("Email.Shipped.Preheader");
                layout.Heading(T("Email.Shipped.Heading"))
                    .Paragraph(T("Email.Shipped.Body", order.Number))
                    .Facts([(T("Email.Carrier"), order.Carrier), (T("Email.Tracking"), order.TrackingNumber)]);
                AddButton(layout, orderUrl);
                layout.Small(T("Email.Shipped.Closing"));
                break;

            default:
                return null;
        }

        return Customer(layout, to, subject, preheader, order.Culture, baseUrl, seller);
    }

    private EmailEnvelope CustomerQuote(CustomRequestEmailData quote, string? recipient, string baseUrl, string? seller)
    {
        var url = baseUrl + SitePages.QuotePath(quote.Culture, quote.Number, quote.QuoteKey!);
        var layout = new EmailLayout()
            .Eyebrow(T("Email.Quote.Eyebrow"))
            .Heading(T("Email.Quote.Heading", FirstName(quote.Name)))
            .Paragraph(T("Email.Quote.Body"));
        if (!string.IsNullOrWhiteSpace(quote.QuoteMessage))
        {
            layout.Quote(quote.QuoteMessage);
        }

        layout.Facts([
            (T("Email.Quote.Price"), Price(quote.QuotePrice!.Value)),
            (T("Email.Quote.Days"), T("Email.Quote.DaysValue", quote.QuoteProductionDays ?? 0)),
            (T("Email.Quote.Request"), quote.Number),
        ]);
        layout.Button(T("Email.Quote.Button"), url).Small(T("Email.Quote.Closing"));
        return Customer(layout, recipient ?? quote.Email, T("Email.Quote.Subject", quote.Number), T("Email.Quote.Preheader"), quote.Culture, baseUrl, seller);
    }

    private EmailEnvelope Customer(EmailLayout layout, string to, string subject, string preheader, string culture, string baseUrl, string? seller)
    {
        var (html, text) = layout.Build("CrochetSweett", preheader, T("Email.Footer"), $"{baseUrl}/{culture}", culture);

        // Müşteri e-postayı yanıtlarsa satıcıya gitsin.
        return new EmailEnvelope(to, subject, html, text, seller);
    }

    private void AddButton(EmailLayout layout, string? orderUrl)
    {
        if (orderUrl is null)
        {
            layout.Small(T("Email.NoLink"));
        }
        else
        {
            layout.Button(T("Email.ViewOrder"), orderUrl);
        }
    }

    private static IEnumerable<(string, string?, string?, int, string)> Lines(OrderEmailData order) =>
        order.Lines.Select(l => (l.Name, (string?)l.Options, l.ImageUrl, l.Quantity, Price(l.LineTotal)));

    private IEnumerable<(string, string, bool)> Totals(OrderEmailData order) =>
    [
        (T("Email.Subtotal"), Price(order.Subtotal), false),
        (T("Email.Shipping"), order.Shipping.Amount == 0 ? T("Email.Free") : Price(order.Shipping), false),
        (T("Email.Total"), Price(order.Total), true),
    ];

    // ---- Satıcı (Türkçe)

    private static EmailEnvelope SellerOrder(OrderEmailData order, string to, string baseUrl)
    {
        var layout = new EmailLayout()
            .Eyebrow("Yeni sipariş")
            .Heading($"{order.Number} · {Price(order.Total)}")
            .Paragraph($"Ödeme alındı. Tahmini hazırlama süresi en fazla {Math.Max(order.ProductionDaysMax, 1).ToString(CultureInfo.InvariantCulture)} gün.")
            .Items(order.Lines.Select(l => (l.Name, (string?)l.Options, l.ImageUrl, l.Quantity, Price(l.LineTotal))), [
                ("Ara toplam", Price(order.Subtotal), false),
                ("Kargo", Price(order.Shipping), false),
                ("Toplam", Price(order.Total), true),
            ])
            .Facts([
                ("Müşteri", order.ShippingAddress.FullName),
                ("E-posta", order.Email),
                ("Telefon", order.ShippingAddress.Phone),
                ("Adres", AddressText(order.ShippingAddress)),
                ("Müşteri notu", order.CustomerNote),
                ("Dil", order.Culture == SiteCultures.Turkish ? "Türkçe" : "İngilizce"),
            ])
            .Button("Siparişi aç", $"{baseUrl}/admin/Orders/Detail/{order.Id.ToString(CultureInfo.InvariantCulture)}");
        return Seller(layout, to, $"Yeni sipariş: {order.Number} ({Price(order.Total)})", "Ödemesi alınmış yeni bir sipariş var.", baseUrl, replyTo: order.Email);
    }

    private static EmailEnvelope SellerMessage(MessageEmailData message, string to, string baseUrl)
    {
        var layout = new EmailLayout()
            .Eyebrow("İletişim formu")
            .Heading($"{message.Name} size yazdı")
            .Quote(message.Message)
            .Facts([
                ("E-posta", message.Email),
                ("Sipariş no", message.OrderNumber),
                ("Dil", message.Culture == SiteCultures.Turkish ? "Türkçe" : "İngilizce"),
            ])
            .Small("Bu e-postayı yanıtlarsanız cevabınız doğrudan müşteriye gider.")
            .Button("Mesajlara git", $"{baseUrl}/admin/Messages");
        return Seller(layout, to, $"Yeni mesaj: {message.Name}", Shorten(message.Message), baseUrl, replyTo: message.Email);
    }

    private static EmailEnvelope SellerRequest(CustomRequestEmailData request, string to, string baseUrl)
    {
        var country = request.CountryCode is null ? null : Countries.Find(request.CountryCode)?.Tr ?? request.CountryCode;
        var layout = new EmailLayout()
            .Eyebrow($"Özel sipariş talebi · {request.Number}")
            .Heading($"{request.Name} özel bir parça istiyor")
            .Quote(request.Description)
            .Facts([
                ("İlham ürünü", request.ProductName),
                ("Renkler", request.Colors),
                ("Ölçü", request.Size),
                ("Bütçe", request.Budget),
                ("Ne zamana", request.NeededBy),
                ("Ülke", country),
                ("E-posta", request.Email),
                ("Telefon", request.Phone),
                ("Fotoğraf", request.PhotoCount > 0 ? request.PhotoCount.ToString(CultureInfo.InvariantCulture) + " adet (talep sayfasında)" : null),
            ])
            .Small("Talep sayfasından fiyat teklifi gönderebilirsiniz; müşteri bağlantıdan adresini girip öder.")
            .Button("Talebi aç", $"{baseUrl}/admin/CustomRequests/Detail/{request.Id.ToString(CultureInfo.InvariantCulture)}");
        return Seller(layout, to, $"Yeni özel sipariş talebi: {request.Number}", Shorten(request.Description), baseUrl, replyTo: request.Email);
    }

    private static EmailEnvelope SellerReview(ReviewEmailData review, string to, string baseUrl)
    {
        var stars = new string('★', review.Rating) + new string('☆', 5 - review.Rating);
        var layout = new EmailLayout()
            .Eyebrow("Onay bekleyen yorum")
            .Heading($"{review.ProductName} · {stars}")
            .Quote(review.Body)
            .Facts([
                ("Yazan", review.AuthorName),
                ("Sipariş", review.OrderNumber),
                ("Fotoğraf", review.PhotoCount > 0 ? review.PhotoCount.ToString(CultureInfo.InvariantCulture) + " adet" : null),
            ])
            .Small("Yorum siz onaylayana kadar sitede görünmez.")
            .Button("Yorumlara git", $"{baseUrl}/admin/Reviews");
        return Seller(layout, to, $"Yeni yorum ({review.Rating.ToString(CultureInfo.InvariantCulture)}/5): {review.ProductName}", Shorten(review.Body), baseUrl, replyTo: null);
    }

    private static EmailEnvelope Seller(EmailLayout layout, string to, string subject, string preheader, string baseUrl, string? replyTo)
    {
        var (html, text) = layout.Build("CrochetSweett", preheader, "Bu bildirim CrochetSweett yönetim panelinden otomatik gönderildi.", baseUrl, SiteCultures.Turkish);
        return new EmailEnvelope(to, subject, html, text, replyTo);
    }

    // ---- Yardımcılar

    private string T(string key, params object[] args) => args.Length == 0 ? localizer[key].Value : localizer[key, args].Value;

    private static string LegalUrl(string baseUrl, string culture, CrochetSweett.Domain.Content.LegalDocumentKind kind) =>
        $"{baseUrl}/{culture}/legal/{LegalPages.For(kind).SlugIn(culture)}";

    private static string Price(Money money) => MoneyFormatter.Format(money, CultureInfo.CurrentCulture);

    private static string FirstName(string fullName)
    {
        var trimmed = fullName.Trim();
        var space = trimmed.IndexOf(' ', StringComparison.Ordinal);
        return space > 0 ? trimmed[..space] : trimmed;
    }

    private static string AddressText(Address address)
    {
        var country = Countries.Find(address.CountryCode);
        var turkish = string.Equals(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, SiteCultures.Turkish, StringComparison.Ordinal);
        var countryName = country is null ? address.CountryCode : (turkish ? country.Tr : country.En);
        var cityLine = string.Join(" ", new[] { address.PostalCode, address.City, address.Region }.Where(p => !string.IsNullOrWhiteSpace(p)));
        return string.Join("\n", new[] { address.FullName, address.Line1, address.Line2, cityLine, countryName }.Where(p => !string.IsNullOrWhiteSpace(p)));
    }

    private static string Shorten(string text) => text.Length <= 140 ? text : text[..140] + "…";
}
