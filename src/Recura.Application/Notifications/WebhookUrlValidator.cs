using System.Net;
using System.Net.Sockets;

namespace Recura.Application.Notifications;

public interface IDnsResolver
{
    Task<IPAddress[]> GetHostAddressesAsync(string host, CancellationToken cancellationToken);
}

public sealed class SystemDnsResolver : IDnsResolver
{
    public Task<IPAddress[]> GetHostAddressesAsync(string host, CancellationToken cancellationToken) =>
        Dns.GetHostAddressesAsync(host, cancellationToken);
}

public sealed record WebhookUrlValidationResult(bool IsValid, string? ErrorMessage)
{
    public static WebhookUrlValidationResult Valid { get; } = new(true, null);

    public static WebhookUrlValidationResult Invalid(string errorMessage) => new(false, errorMessage);
}

public sealed class WebhookUrlValidator(IDnsResolver dnsResolver)
{
    private static readonly IPAddress AwsMetadataIpv6 = IPAddress.Parse("fd00:ec2::254");

    public async Task<WebhookUrlValidationResult> ValidateAsync(
        string? url,
        bool allowLanHttp,
        CancellationToken cancellationToken,
        bool requireDnsResolution = false)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return WebhookUrlValidationResult.Invalid("Webhook URL is required.");
        }

        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? uri) || string.IsNullOrWhiteSpace(uri.DnsSafeHost))
        {
            return WebhookUrlValidationResult.Invalid("Webhook URL must be a valid absolute URL.");
        }

        bool isHttps = string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
        bool isHttp = string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase);

        if (!isHttps && !isHttp)
        {
            return WebhookUrlValidationResult.Invalid("Webhook URL must use the HTTPS or HTTP scheme.");
        }

        if (isHttp && !allowLanHttp)
        {
            return WebhookUrlValidationResult.Invalid(
                "HTTP webhooks are disabled. Use HTTPS or enable ALLOW_LAN_HTTP_WEBHOOKS for LAN endpoints.");
        }

        IPAddress[] addresses;
        if (IPAddress.TryParse(uri.DnsSafeHost, out IPAddress? literal))
        {
            addresses = [literal];
        }
        else
        {
            try
            {
                addresses = await dnsResolver.GetHostAddressesAsync(uri.DnsSafeHost, cancellationToken);
            }
            catch (SocketException)
            {
                if (isHttp)
                {
                    return WebhookUrlValidationResult.Invalid(
                        "Could not resolve webhook hostname to verify it belongs to a private LAN network.");
                }

                return requireDnsResolution
                    ? WebhookUrlValidationResult.Invalid("Could not resolve webhook hostname.")
                    : WebhookUrlValidationResult.Valid;
            }
        }

        if (addresses.Length == 0)
        {
            return isHttp || requireDnsResolution
                ? WebhookUrlValidationResult.Invalid("Webhook hostname did not resolve to any IP address.")
                : WebhookUrlValidationResult.Valid;
        }

        foreach (IPAddress rawIp in addresses)
        {
            IPAddress ip = Normalize(rawIp);

            if (IsMetadataOrLinkLocal(ip))
            {
                return WebhookUrlValidationResult.Invalid(
                    "Webhook URL must not target link-local or cloud metadata addresses.");
            }

            if (isHttp && !IsPrivateOrLoopback(ip))
            {
                return WebhookUrlValidationResult.Invalid(
                    "HTTP webhooks are only allowed for private LAN or loopback addresses.");
            }
        }

        return WebhookUrlValidationResult.Valid;
    }

    private static IPAddress Normalize(IPAddress address) =>
        address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    private static bool IsMetadataOrLinkLocal(IPAddress address)
    {
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            byte[] bytes = address.GetAddressBytes();
            return bytes[0] == 169 && bytes[1] == 254;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return address.IsIPv6LinkLocal || address.Equals(AwsMetadataIpv6);
        }

        return false;
    }

    private static bool IsPrivateOrLoopback(IPAddress address)
    {
        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            byte[] bytes = address.GetAddressBytes();
            return bytes[0] == 10
                   || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
                   || (bytes[0] == 192 && bytes[1] == 168);
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            byte[] bytes = address.GetAddressBytes();
            // Unique Local Address (fc00::/7)
            return (bytes[0] & 0xFE) == 0xFC;
        }

        return false;
    }
}
