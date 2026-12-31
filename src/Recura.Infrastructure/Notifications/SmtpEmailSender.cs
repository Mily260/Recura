using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Recura.Infrastructure.Notifications;

public interface IEmailSender
{
    bool IsConfigured { get; }

    /// <summary>Sends a plain-text e-mail. Throws when delivery fails.</summary>
    Task SendAsync(string recipient, string subject, string body, CancellationToken cancellationToken);
}

public sealed class SmtpEmailSender(IOptions<SmtpOptions> optionsAccessor) : IEmailSender
{
    public bool IsConfigured => optionsAccessor.Value.IsConfigured;

    public async Task SendAsync(string recipient, string subject, string body, CancellationToken cancellationToken)
    {
        SmtpOptions options = optionsAccessor.Value;
        if (!options.IsConfigured)
        {
            throw new InvalidOperationException("SMTP is not configured on this server.");
        }

        using MimeMessage message = new();
        message.From.Add(MailboxAddress.Parse(options.From.Trim()));
        message.To.Add(MailboxAddress.Parse(recipient));
        message.Subject = subject;
        message.Body = new TextPart("plain") { Text = body };

        using SmtpClient client = new()
        {
            Timeout = 15_000,
        };
        // Require TLS/STARTTLS by default; plaintext is only allowed when explicitly opted in (e.g. local Mailpit sandbox).
        SecureSocketOptions socketOptions = options.UseSsl
            ? SecureSocketOptions.SslOnConnect
            : options.AllowInsecurePlaintext
                ? SecureSocketOptions.StartTlsWhenAvailable
                : SecureSocketOptions.StartTls;

        await client.ConnectAsync(options.Host.Trim(), options.Port, socketOptions, cancellationToken);

        if (!string.IsNullOrWhiteSpace(options.Username))
        {
            await client.AuthenticateAsync(options.Username, options.Password, cancellationToken);
        }

        await client.SendAsync(FormatOptions.Default, new SmtpSendRequest(message), cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);
    }
}
