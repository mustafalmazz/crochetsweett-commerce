using CrochetSweett.Application.Activity;
using CrochetSweett.Application.Notifications;
using CrochetSweett.Application.Payments;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Email;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CrochetSweett.Infrastructure.Payments;

/// <summary>
/// Ödeme akışı: her "öde" tıklaması yeni bir deneme (Payment, benzersiz conversationId) açar ve müşteri sağlayıcıya gider.
/// Dönüşte sonuç tarayıcıdan gelen hiçbir veriye güvenilmeden sağlayıcıya sorulur; deneme bu siparişe ait olmalı,
/// tutar ve para birimi sipariş toplamıyla eşleşmeli (domain denetler). Onaylanınca sipariş "Ödendi" olur ve sepet boşaltılır.
/// Dönüşü hiç gelmeyen ya da sonucu kesinleşmeyen denemeler zamanlanmış işle (ReconcilePendingAsync) tekrar sorulur.
/// </summary>
internal sealed partial class PaymentService(
    AppDbContext db,
    IPaymentGateway gateway,
    IActivityLog activity,
    TimeProvider time,
    ILogger<PaymentService> logger) : IPaymentService
{
    private const int ItemNameMaxLength = 100;
    private const string ForeignResult = "Bu siparişe ait olmayan bir ödeme sonucu geldi; yok sayıldı";
    private const string Unconfirmed = "Ödeme sonucu iyzico'dan doğrulanamadı; tekrar sorulacak";

    /// <summary>Müşteri bu süre içinde hâlâ iyzico sayfasında olabilir; daha yeni denemeler zamanlanmış işte sorulmaz.</summary>
    private static readonly TimeSpan ReconcileAfter = TimeSpan.FromMinutes(20);

    /// <summary>Bir çalıştırmada en fazla bu kadar sipariş sorulur (hosting cron zaman aşımı).</summary>
    private const int ReconcileBatch = 50;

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
            await NoteAsync(ActivityLevel.Error, "Müşteri ödeme yapamadı: iyzico ayarları girilmemiş", order.Number);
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
            await NoteAsync(ActivityLevel.Error, "iyzico ödeme sayfası açılamadı", order.Number);
            return PaymentStart.Fail(PaymentStartProblem.Unavailable);
        }

        if (!string.IsNullOrWhiteSpace(started.Token))
        {
            order.AttachPaymentToken(conversationId, started.Token);
            await TrySaveAsync(cancellationToken);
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
        if (payment is null || !BelongsTo(order, result))
        {
            // Başka siparişin ya da geçersiz bir token'ın sonucu: hiçbir şey değiştirilmez.
            if (result.Status != GatewayPaymentStatus.Unknown)
            {
                LogForeignResult(logger, order.Number);
                await NoteAsync(ActivityLevel.Warning, ForeignResult, order.Number);
            }

            return result.Status == GatewayPaymentStatus.Unknown ? PaymentOutcome.Unconfirmed : PaymentOutcome.Failed;
        }

        return await ApplyAsync(order, payment, result, cancellationToken);
    }

    public async Task<PaymentReconciliation> ReconcilePendingAsync(CancellationToken cancellationToken = default)
    {
        if (!gateway.IsConfigured)
        {
            return new PaymentReconciliation(0, 0, 0);
        }

        var settledBefore = time.GetUtcNow() - ReconcileAfter;
        var orderIds = await db.Orders
            .AsNoTracking()
            .Where(o => o.Status == OrderStatus.PendingPayment
                && o.Payments.Any(p => p.Status == PaymentStatus.Pending && p.CreatedAt < settledBefore))
            .OrderBy(o => o.CreatedAt)
            .Select(o => o.Id)
            .Take(ReconcileBatch)
            .ToListAsync(cancellationToken);

        int confirmed = 0, failed = 0, unresolved = 0;
        foreach (var orderId in orderIds)
        {
            db.ChangeTracker.Clear();
            var order = await db.Orders
                .Include(o => o.Payments)
                .FirstAsync(o => o.Id == orderId, cancellationToken);

            var pending = order.Payments.Where(p => p.Status == PaymentStatus.Pending && p.CreatedAt < settledBefore).ToList();
            foreach (var payment in pending)
            {
                if (payment.ProviderToken is null)
                {
                    // Ödeme sayfası hiç açılmamış (token yok): bu deneme sonuçlanamaz.
                    order.FailPayment(payment.ConversationId);
                    await TrySaveAsync(cancellationToken);
                    failed++;
                    continue;
                }

                var result = await gateway.RetrieveAsync(payment.ProviderToken, order.Culture, cancellationToken);
                if ((result.ConversationId is not null && !string.Equals(result.ConversationId, payment.ConversationId, StringComparison.Ordinal))
                    || !BelongsTo(order, result))
                {
                    LogForeignResult(logger, order.Number);
                    await NoteAsync(ActivityLevel.Warning, ForeignResult, order.Number);
                    unresolved++;
                    continue;
                }

                switch (await ApplyAsync(order, payment, result, cancellationToken))
                {
                    case PaymentOutcome.Paid:
                    case PaymentOutcome.AlreadyPaid:
                        confirmed++;
                        break;
                    case PaymentOutcome.Failed:
                        failed++;
                        break;
                    default:
                        unresolved++;
                        break;
                }
            }
        }

        return new PaymentReconciliation(confirmed, failed, unresolved);
    }

    /// <summary>Sağlayıcının (bu denemeye ait olduğu doğrulanmış) sonucunu siparişe uygular.</summary>
    private async Task<PaymentOutcome> ApplyAsync(Order order, Payment payment, GatewayResult result, CancellationToken cancellationToken)
    {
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
                await NoteAsync(ActivityLevel.Warning, "Ödeme iyzico incelemesinde; sonuç gelince işlenecek", order.Number, result.PaymentId);
                return PaymentOutcome.Unconfirmed;

            default:
                LogUnconfirmed(logger, order.Number, result.Error);
                await NoteAsync(ActivityLevel.Warning, Unconfirmed, order.Number, result.PaymentId);
                return PaymentOutcome.Unconfirmed;
        }
    }

    private async Task<PaymentOutcome> ConfirmAsync(Order order, string conversationId, GatewayResult result, CancellationToken cancellationToken)
    {
        if (result.PaymentId is null || result.Paid is not { } paid)
        {
            LogUnconfirmed(logger, order.Number, "Ödeme kimliği ya da tutar yok.");
            await NoteAsync(ActivityLevel.Warning, Unconfirmed, order.Number, result.PaymentId);
            return PaymentOutcome.Unconfirmed;
        }

        var wasPending = order.Status == OrderStatus.PendingPayment;
        bool confirmed;
        try
        {
            confirmed = order.ConfirmPayment(conversationId, result.PaymentId, paid, time.GetUtcNow());
        }
        catch (DomainException ex)
        {
            // Para çekildi ama tutar tutmuyor: sipariş ödenmiş sayılmaz, satıcı iyzico panelinden incelemeli.
            LogAmountMismatch(logger, order.Number, result.PaymentId, ex.Message);
            await TrySaveAsync(cancellationToken);
            await NoteAsync(ActivityLevel.Error, "Para alındı ama tutar siparişle uyuşmuyor; iyzico panelinden kontrol edin", order.Number, result.PaymentId);
            return PaymentOutcome.Unconfirmed;
        }

        if (confirmed && wasPending)
        {
            // Onay e-postaları ve (tekliften geldiyse) teklifin "ödendi" işareti ödemeyle aynı kayıtta: ya hepsi ya hiçbiri.
            var now = time.GetUtcNow();
            db.Enqueue(EmailKind.OrderConfirmed, order.Id, order.Culture, order.Email, now);
            db.EnqueueForSeller(EmailKind.SellerNewOrder, order.Id, now);
            var quote = await db.CustomRequests.FirstOrDefaultAsync(r => r.OrderId == order.Id, cancellationToken);
            quote?.MarkQuotePaid();
        }

        if (!await TrySaveAsync(cancellationToken))
        {
            // Aynı sonuç eşzamanlı iki kez işlendi: diğeri kaydetti mi bak.
            db.ChangeTracker.Clear();
            var paidNow = await db.Orders.AsNoTracking().AnyAsync(o => o.Id == order.Id && o.Status != OrderStatus.PendingPayment, cancellationToken);
            return paidNow ? PaymentOutcome.AlreadyPaid : PaymentOutcome.Unconfirmed;
        }

        if (confirmed && !wasPending)
        {
            // Sipariş zaten ödenmişken ikinci bir deneme de başarılı: müşteri iki kez ödedi, birinin iadesi gerekir.
            LogDoublePayment(logger, order.Number, result.PaymentId);
            await NoteAsync(ActivityLevel.Error, "Sipariş iki kez ödendi; fazla ödemeyi iyzico panelinden iade edin", order.Number, result.PaymentId);
        }

        if (confirmed && wasPending && order.CartId is { } cartId)
        {
            await db.Carts.Where(c => c.Id == cartId).ExecuteDeleteAsync(cancellationToken);
        }

        return confirmed ? PaymentOutcome.Paid : PaymentOutcome.AlreadyPaid;
    }

    /// <summary>Satıcının göreceği işlem kaydı. Saatlik iş aynı durumu tekrar tekrar sorar; aynı uyarı günde bir yazılır.</summary>
    private Task NoteAsync(ActivityLevel level, string summary, string orderNumber, string? paymentId = null) =>
        activity.WriteAsync(new ActivityEntry(ActivityCategory.Payment, level, summary)
        {
            Subject = orderNumber,
            Changes = paymentId is null ? [] : [new ActivityChange("iyzico ödeme no", null, paymentId)],
            QuietFor = TimeSpan.FromDays(1),
        });

    private static bool BelongsTo(Order order, GatewayResult result) =>
        result.BasketId is null || string.Equals(result.BasketId, order.Number, StringComparison.Ordinal);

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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sipariş {OrderNumber} ödemesi iyzico incelemesinde (ödeme {PaymentId}); zamanlanmış iş tekrar soracak.")]
    private static partial void LogInReview(ILogger logger, string orderNumber, string? paymentId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Sipariş {OrderNumber} ödeme sonucu doğrulanamadı: {Error}")]
    private static partial void LogUnconfirmed(ILogger logger, string orderNumber, string? error);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Sipariş {OrderNumber} için iyzico ödemesi {PaymentId} alındı ama onaylanmadı: {Reason}")]
    private static partial void LogAmountMismatch(ILogger logger, string orderNumber, string? paymentId, string reason);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Sipariş {OrderNumber} iki kez ödendi (ikinci ödeme {PaymentId}); fazla ödemeyi iyzico panelinden iade edin.")]
    private static partial void LogDoublePayment(ILogger logger, string orderNumber, string? paymentId);
}
