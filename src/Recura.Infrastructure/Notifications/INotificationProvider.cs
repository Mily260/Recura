using Recura.Application.Notifications;
using Recura.Domain.Notifications;
using Recura.Domain.Users;
using Recura.Infrastructure.Auth;

namespace Recura.Infrastructure.Notifications;

public sealed record NotificationDeliveryResult(bool Success, string? ErrorMessage = null)
{
    public static NotificationDeliveryResult Succeeded { get; } = new(true);

    public static NotificationDeliveryResult Failed(string errorMessage) => new(false, errorMessage);
}

public interface INotificationProvider
{
    NotificationChannelType ChannelType { get; }

    Task<NotificationDeliveryResult> SendAsync(
        User user,
        NotificationChannel channel,
        NotificationPayload payload,
        CancellationToken cancellationToken);
}

public static class NotificationSecretHelper
{
    private const string EncryptedPrefix = "v1:";

    public static string? EncryptIfPresent(string? value, ISecretProtector protector)
    {
        ArgumentNullException.ThrowIfNull(protector);
        return string.IsNullOrWhiteSpace(value) ? null : protector.Encrypt(value.Trim());
    }

    public static string? ProtectStoredIfPlaintext(string? value, ISecretProtector protector)
    {
        ArgumentNullException.ThrowIfNull(protector);
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string trimmed = value.Trim();
        return trimmed.StartsWith(EncryptedPrefix, StringComparison.Ordinal)
            ? trimmed
            : protector.Encrypt(trimmed);
    }

    /// <summary>Decrypts v1-protected secrets; returns legacy plaintext values untouched for migration compatibility.</summary>
    public static string? DecryptOrPlaintext(string? storedValue, ISecretProtector? protector)
    {
        if (string.IsNullOrWhiteSpace(storedValue) || protector is null)
        {
            return storedValue;
        }

        string trimmed = storedValue.Trim();
        return trimmed.StartsWith(EncryptedPrefix, StringComparison.Ordinal)
            ? protector.Decrypt(trimmed)
            : trimmed;
    }
}
