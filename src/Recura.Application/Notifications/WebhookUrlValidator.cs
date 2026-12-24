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

public sealed record WebhookUrlValidationResult(
    bool IsValid,
    string? ErrorMessage,
    IReadOnlyList<IPAddress>? ResolvedAddresses = null)
{
    public static WebhookUrlValidationResult Valid { get; } = new(true, null);

    public static WebhookUrlValidationResult ValidWith(IReadOnlyList<IPAddress> addresses) =>
        new(true, null, addresses);

    public static WebhookUrlValidationResult Invalid(string errorMessage) => new(false, errorMessage);
}

public sealed class WebhookUrlValidator(IDnsResolver dnsResolver)
{
    private static readonly IPAddress AwsMetadataIpv6 = IPAddress.Parse("fd00:ec2::254");

    public async Task<WebhookUrlValidationResult> ValidateAsync(
        string? url,
        bool allowLanHttp,
        CancellationToken cancellationToken,
        bool requireDnsResolution = false,
        bool allowPrivateHttps = true)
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
                if (isHttp || !allowPrivateHttps)
                {
                    return WebhookUrlValidationResult.Invalid(
                        "Could not resolve target hostname to verify its network address.");
                }

                return requireDnsResolution
                    ? WebhookUrlValidationResult.Invalid("Could not resolve webhook hostname.")
                    : WebhookUrlValidationResult.Valid;
            }
        }

        if (addresses.Length == 0)
        {
            return isHttp || requireDnsResolution || !allowPrivateHttps
                ? WebhookUrlValidationResult.Invalid("Webhook hostname did not resolve to any IP address.")
                : WebhookUrlValidationResult.Valid;
        }

        List<IPAddress> normalizedAddresses = new(addresses.Length);
        foreach (IPAddress rawIp in addresses)
        {
            IPAddress ip = Normalize(rawIp);

            if (IsMetadataLinkLocalOrSpecial(ip))
            {
                return WebhookUrlValidationResult.Invalid(
                    "Target URL must not target link-local, metadata, unspecified, multicast, or NAT64 addresses.");
            }

            if (isHttp && !IsPrivateOrLoopback(ip))
            {
                return WebhookUrlValidationResult.Invalid(
                    "HTTP webhooks are only allowed for private LAN or loopback addresses.");
            }

            if (!allowPrivateHttps && IsPrivateOrLoopback(ip))
            {
                return WebhookUrlValidationResult.Invalid(
                    "Target URL must not resolve to a private or loopback address.");
            }

            normalizedAddresses.Add(ip);
        }

        return WebhookUrlValidationResult.ValidWith(normalizedAddresses);
    }

    private static IPAddress Normalize(IPAddress address) =>
        address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    private static bool IsMetadataLinkLocalOrSpecial(IPAddress address)
    {
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            byte[] bytes = address.GetAddressBytes();
            // 0.0.0.0/8 (unspecified), 169.254.0.0/16 (link-local/metadata), 224.0.0.0/4 (multicast), 255.255.255.255 (broadcast).
            return bytes[0] == 0
                   || (bytes[0] == 169 && bytes[1] == 254)
                   || bytes[0] is >= 224 and <= 239
                   || (bytes[0] == 255 && bytes[1] == 255 && bytes[2] == 255 && bytes[3] == 255);
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.Equals(IPAddress.IPv6Any) ||
                address.IsIPv6LinkLocal ||
                address.IsIPv6Multicast ||
                address.Equals(AwsMetadataIpv6))
            {
                return true;
            }

            // Block NAT64 well-known (64:ff9b::/96) and local-use (64:ff9b:1::/48) prefixes to prevent IPv4 filter bypass.
            byte[] bytes = address.GetAddressBytes();
            bool isNat64Prefix = bytes[0] == 0x00 && bytes[1] == 0x64 && bytes[2] == 0xFF && bytes[3] == 0x9B;
            if (isNat64Prefix)
            {
                bool isWellKnown96 = bytes[4] == 0 && bytes[5] == 0 && bytes[6] == 0 && bytes[7] == 0 &&
                                     bytes[8] == 0 && bytes[9] == 0 && bytes[10] == 0 && bytes[11] == 0;
                bool isLocalUse48 = bytes[4] == 0x00 && bytes[5] == 0x01;
                if (isWellKnown96 || isLocalUse48)
                {
                    return true;
                }
            }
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
