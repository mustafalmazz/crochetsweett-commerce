using CrochetSweett.Application.Notifications;
using CrochetSweett.Infrastructure.Email;

namespace CrochetSweett.UnitTests.Infrastructure;

public sealed class OutboxEmailTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    private static OutboxEmail Email(string? recipient = "ada@example.com") =>
        OutboxEmail.Create(EmailKind.OrderConfirmed, 5, "en", recipient, Now);

    [Fact]
    public void New_email_is_pending_and_due_immediately()
    {
        var email = Email();

        Assert.Equal(OutboxStatus.Pending, email.Status);
        Assert.Equal(Now, email.DueAt);
        Assert.Equal(Now, email.CreatedAt);
        Assert.Equal(0, email.Attempts);
        Assert.Null(email.SentAt);
        Assert.Equal(EmailKind.OrderConfirmed, email.Kind);
        Assert.Equal(5, email.ReferenceId);
        Assert.Equal("ada@example.com", email.Recipient);
    }

    [Fact]
    public void Seller_email_has_no_recipient()
    {
        Assert.Null(Email(recipient: null).Recipient);
    }

    [Fact]
    public void Failure_counts_the_attempt_and_waits_attempts_squared_minutes()
    {
        var email = Email();

        for (var attempt = 1; attempt < OutboxEmail.MaxAttempts; attempt++)
        {
            var failedAt = Now.AddHours(attempt);
            email.MarkFailed("SMTP kapalı", failedAt);

            Assert.Equal(attempt, email.Attempts);
            Assert.Equal(failedAt.AddMinutes(attempt * attempt), email.DueAt);
            Assert.Equal(OutboxStatus.Pending, email.Status);
            Assert.Equal("SMTP kapalı", email.LastError);
        }
    }

    [Fact]
    public void Email_is_given_up_on_the_eighth_failure()
    {
        var email = Email();
        for (var i = 0; i < OutboxEmail.MaxAttempts - 1; i++)
        {
            email.MarkFailed("hata", Now);
        }

        Assert.Equal(OutboxStatus.Pending, email.Status);

        email.MarkFailed("hata", Now);

        Assert.Equal(8, OutboxEmail.MaxAttempts);
        Assert.Equal(OutboxStatus.Failed, email.Status);
        Assert.Equal(OutboxEmail.MaxAttempts, email.Attempts);
    }

    [Fact]
    public void Long_error_text_is_cut_to_a_thousand_characters()
    {
        var email = Email();

        email.MarkFailed(new string('x', 5000), Now);

        Assert.Equal(1000, email.LastError!.Length);
    }

    [Fact]
    public void Requeue_resets_attempts_and_makes_a_failed_email_due_again()
    {
        var email = Email();
        for (var i = 0; i < OutboxEmail.MaxAttempts; i++)
        {
            email.MarkFailed("hata", Now);
        }

        var later = Now.AddDays(1);
        email.Requeue(later);

        Assert.Equal(OutboxStatus.Pending, email.Status);
        Assert.Equal(0, email.Attempts);
        Assert.Equal(later, email.DueAt);
        Assert.Null(email.SentAt);
    }

    [Fact]
    public void Sent_email_records_the_time_and_clears_the_last_error()
    {
        var email = Email();
        email.MarkFailed("geçici hata", Now);

        email.MarkSent(Now.AddMinutes(2));

        Assert.Equal(OutboxStatus.Sent, email.Status);
        Assert.Equal(Now.AddMinutes(2), email.SentAt);
        Assert.Null(email.LastError);
    }

    [Fact]
    public void Skipped_email_keeps_the_reason()
    {
        var email = Email(recipient: null);

        email.MarkSkipped("Satıcı e-posta adresi yok", Now);

        Assert.Equal(OutboxStatus.Skipped, email.Status);
        Assert.Equal("Satıcı e-posta adresi yok", email.LastError);
    }
}
