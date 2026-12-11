using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using CrochetSweett.Application.Notifications;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CrochetSweett.Infrastructure.Email;

/// <summary>
/// .NET'in kendi SMTP istemcisi (ek paket yok). Hosting'in SMTP'si ya da Brevo/Mailgun gibi bir servisin SMTP bilgileriyle çalışır.
/// </summary>
internal sealed class SmtpEmailSender(IOptions<EmailOptions> options, AppDbContext db, IHostEnvironment environment) : IEmailSender
{
    private const int TimeoutMilliseconds = 15_000;

    private readonly EmailOptions _options = options.Value;

    public bool IsConfigured => _options.SmtpConfigured || _options.PickupConfigured;

    public bool IsLive => _options.SmtpConfigured;

    public async Task<string?> SellerAddressAsync(CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(_options.SellerAddress))
        {
            return _options.SellerAddress.Trim();
        }

        return await db.SiteProfiles.AsNoTracking().Select(p => p.ContactEmail).FirstOrDefaultAsync(cancellationToken);
    }

    public async Task SendAsync(EmailEnvelope email, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);
        if (!IsConfigured)
        {
            throw new InvalidOperationException("E-posta ayarlı değil (Email:Host/FromAddress ya da Email:PickupDirectory).");
        }

        var from = _options.FromAddress ?? "noreply@localhost";
        using var message = new MailMessage
        {
            From = new MailAddress(from, _options.FromName, Encoding.UTF8),
            Subject = email.Subject,
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8,
            HeadersEncoding = Encoding.UTF8,
        };
        message.To.Add(new MailAddress(email.To));
        if (email.ReplyTo is not null)
        {
            message.ReplyToList.Add(new MailAddress(email.ReplyTo));
        }

        // Düz metin + HTML (multipart/alternative): düz metin okuyan istemciler ve spam filtreleri için.
        message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(email.TextBody, Encoding.UTF8, MediaTypeNames.Text.Plain));
        message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(email.HtmlBody, Encoding.UTF8, MediaTypeNames.Text.Html));

        using var client = new SmtpClient { Timeout = TimeoutMilliseconds };
        if (_options.SmtpConfigured)
        {
            client.Host = _options.Host!;
            client.Port = _options.Port;
            client.EnableSsl = _options.EnableSsl;
            client.DeliveryMethod = SmtpDeliveryMethod.Network;
            if (!string.IsNullOrWhiteSpace(_options.UserName))
            {
                client.Credentials = new NetworkCredential(_options.UserName, _options.Password);
            }
        }
        else
        {
            var directory = Path.GetFullPath(_options.PickupDirectory!, environment.ContentRootPath);
            Directory.CreateDirectory(directory);
            client.DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory;
            client.PickupDirectoryLocation = directory;
        }

        await client.SendMailAsync(message, cancellationToken);
    }
}
