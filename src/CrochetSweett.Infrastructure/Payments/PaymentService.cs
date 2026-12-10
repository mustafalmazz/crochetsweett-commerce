using CrochetSweett.Application.Payments;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CrochetSweett.Infrastructure.Payments;

/// <summary>
/// Ödeme akışı: her "öde" tıklaması yeni bir deneme (Payment, benzersiz conversationId) açar ve müşteri sağlayıcıya gider.
/// Dönüşte sonuç tarayıcıdan gelen hiçbir veriye güvenilmeden sağlayıcıya sorulur; deneme bu siparişe ait olmalı,
/// tutar ve para birimi sipariş toplamıyla eşleşmeli (domain denetler). Onaylanınca sipariş "Ödendi" olur ve sepet boşaltılır.
/// </summary>
internal sealed partial class PaymentService(
    AppDbContext db,
    IPaymentGateway gateway,
    TimeProvider time,
    ILogger<PaymentService> logger) : IPaymentService
{
    private const int ItemNameMaxLength = 100;

    public async Task<PaymentStart> StartAsync(string orderNumber, string? accessToken, PaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var order = await LoadAsync(orderNumber, accessToken, cancellationToken);
        if (order is null)
        {
            return PaymentStart.Fail(PaymentStartProblem.NotFound);
        }

        if (order.Status != OrderStatus.PendingPayment)
        {
            return PaymentStart.Fail(PaymentStartProblem.NotPayable);
        }

        if (!gateway.IsConfigured)
        {
            LogNotConfigured(logger);
            return PaymentStart.Fail(PaymentStartProblem.Unavailable);
        }

        var conversationId = Guid.NewGuid().ToString("N");
        order.StartPayment(gateway.Provider, conversationId);
        if (!await TrySaveAsync(cancellationToken))
        {
            return PaymentStart.Fail(PaymentStartProblem.Unavailable);
        }

        var started = await gateway.InitializeAsync(BuildRequest(order, conversationId, context), cancellationToken);
        if (!started.Success || started.PaymentPageUrl is null)
        {
            order.FailPayment(conversationId);
            await TrySaveAsync(cancellationToken);
            return PaymentStart.Fail(PaymentStartProblem.Unavailable);
        }

        return new PaymentStart(PaymentStartProblem.None, started.PaymentPageUrl);
    }

    public async Task<PaymentOutcome> CompleteAsync(string orderNumber, string? accessToken, string? providerToken, CancellationToken cancellationToken = default)
    {
        var order = await LoadAsync(orderNumber, accessToken, cancellationToken);
        if (order is null)
        {
            return PaymentOutcome.NotFound;
        }

        if (order.Status != OrderStatus.PendingPayment)
        {
            return order.Payments.Any(p => p.Status == PaymentStatus.Succeeded) ? PaymentOutcome.AlreadyPaid : PaymentOutcome.Failed;
        }

        if (string.IsNullOrWhiteSpace(providerToken))
        {
            return PaymentOutcome.Failed;
        }

        var result = await gateway.RetrieveAsync(providerToken, order.Culture, cancellationToken);
        var payment = result.ConversationId is null
            ? null
            : order.Payments.FirstOrDefault(p => string.Equals(p.ConversationId, result.ConversationId, StringComparison.Ordinal));
        if (payment is null || (result.BasketId is not null && !string.Equals(result.BasketId, order.Number, StringComparison.Ordinal)))
        {
            // Başka siparişin ya da geçersiz bir token'ın sonucu: hiçbir şey değiştirilmez.
            if (result.Status != GatewayPaymentStatus.Unknown)
            {
                LogForeignResult(logger, order.Number);
            }

            return result.Status == GatewayPaymentStatus.Unknown ? PaymentOutcome.Unconfirmed : PaymentOutcome.Failed;
        }

        switch (result.Status)
        {
            case GatewayPaymentStatus.Succeeded:
                return await ConfirmAsync(order, payment.ConversationId, result, cancellationToken);

            case GatewayPaymentStatus.Failed:
                order.FailPayment(payment.ConversationId);
                await TrySaveAsync(cancellationToken);
                return PaymentOutcome.Failed;

            case GatewayPaymentStatus.InReview:
                LogInReview(logger, order.Number, result.PaymentId);
                return PaymentOutcome.Unconfirmed;

            default:
                LogUnconfirmed(logger, order.Number, result.Error);
                return PaymentOutcome.Unconfirmed;
        }
    }

    private async Task<PaymentOutcome> ConfirmAsync(Order order, string conversationId, GatewayResult result, CancellationToken cancellationToken)
    {
        bool confirmed;
        try
        {
            confirmed = order.ConfirmPayment(conversationId, result.PaymentId!, result.Paid!.Value, time.GetUtcNow());
        }
        catch (DomainException ex)
        {
            // Para çekildi ama tutar tutmuyor: sipariş ödenmiş sayılmaz, satıcı iyzico panelinden incelemeli.
            LogAmountMismatch(logger, order.Number, result.PaymentId, ex.Message);
            await TrySaveAsync(cancellationToken);
            return PaymentOutcome.Unconfirmed;
        }

        if (!await TrySaveAsync(cancellationToken))
        {
            // Aynı dönüş eşzamanlı iki kez işlendi: diğeri kaydetti mi bak.
            db.ChangeTracker.Clear();
            var paid = await db.Orders.AsNoTracking().AnyAsync(o => o.Id == order.Id && o.Status != OrderStatus.PendingPayment, cancellationToken);
            return paid ? PaymentOutcome.AlreadyPaid : PaymentOutcome.Unconfirmed;
        }

        if (confirmed && order.CartId is { } cartId)
        {
            await db.Carts.Where(c => c.Id == cartId).ExecuteDeleteAsync(cancellationToken);
        }

        return confirmed ? PaymentOutcome.Paid : PaymentOutcome.AlreadyPaid;
    }

    private static GatewayCheckout BuildRequest(Order order, string conversationId, PaymentContext context)
    {
        var turkish = string.Equals(context.Culture, "tr", StringComparison.Ordinal);
        var items = order.Lines
            .OrderBy(l => l.Id)
            .Select(l => new GatewayItem(
                string.Create(System.Globalization.CultureInfo.InvariantCulture, $"L{l.Id}"),
                Truncate(l.OptionsText.Length == 0 ? l.ProductName : $"{l.ProductName} ({l.OptionsText})"),
                turkish ? "El yapımı örgü" : "Handmade crochet",
                new Money(l.UnitPrice, order.Currency) * l.Quantity))
            .ToList();

        // iyzico: sepet kalemlerinin toplamı ödenecek tutara eşit olmalı; kargo ayrı kalem (ücretsizse eklenmez, 0 tutar kabul edilmez).
        if (order.ShippingTotal > 0)
        {
            var label = turkish ? "Kargo" : "Shipping";
            items.Add(new GatewayItem("SHIPPING", label, label, order.ShippingMoney));
        }

        return new GatewayCheckout(
            conversationId,
            order.Number,
            order.TotalMoney,
            context.Culture,
            context.CallbackUrl,
            new GatewayBuyer(order.Number, order.Email, context.BuyerIp, order.ShippingAddress),
            items);
    }

    private static string Truncate(string value) => value.Length <= ItemNameMaxLength ? value : value[..ItemNameMaxLength];

    private async Task<Order?> LoadAsync(string orderNumber, string? accessToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(orderNumber) || string.IsNullOrEmpty(accessToken))
        {
            return null;
        }

        var normalized = orderNumber.Trim().ToUpperInvariant();
        var order = await db.Orders
            .Include(o => o.Lines)
            .Include(o => o.Payments)
            .AsSplitQuery()
            .FirstOrDefaultAsync(o => o.Number == normalized, cancellationToken);
        return order is not null && order.HasAccessToken(accessToken) ? order : null;
    }

    private async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Ödeme başlatılamadı: Iyzico:ApiKey / Iyzico:SecretKey ayarlanmamış.")]
    private static partial void LogNotConfigured(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sipariş {OrderNumber} için gelen ödeme sonucu bu siparişin bir denemesine ait değil; yok sayıldı.")]
    private static partial void LogForeignResult(ILogger logger, string orderNumber);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sipariş {OrderNumber} ödemesi iyzico incelemesinde (ödeme {PaymentId}); sonuç iyzico panelinden takip edilmeli.")]
    private static partial void LogInReview(ILogger logger, string orderNumber, string? paymentId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Sipariş {OrderNumber} ödeme sonucu doğrulanamadı: {Error}")]
    private static partial void LogUnconfirmed(ILogger logger, string orderNumber, string? error);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Sipariş {OrderNumber} için iyzico ödemesi {PaymentId} alındı ama onaylanmadı: {Reason}")]
    private static partial void LogAmountMismatch(ILogger logger, string orderNumber, string? paymentId, string reason);
}
