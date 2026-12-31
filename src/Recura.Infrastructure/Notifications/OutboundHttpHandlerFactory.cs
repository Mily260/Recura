using System.Net;
using System.Net.Sockets;
using Recura.Application.Notifications;

namespace Recura.Infrastructure.Notifications;

public static class OutboundHttpHandlerFactory
{
    public static SocketsHttpHandler Create(
        WebhookUrlValidator urlValidator,
        Func<bool> allowLanHttp,
        bool allowPrivateHttps,
        bool allowLoopbackHttpOnlyForLoopbackOrigin = false) =>
        new()
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ConnectCallback = async (context, cancellationToken) =>
            {
                Uri? requestUri = context.InitialRequestMessage?.RequestUri;
                bool isLoopbackHttp = allowLoopbackHttpOnlyForLoopbackOrigin
                    && requestUri is not null
                    && string.Equals(requestUri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                    && requestUri.IsLoopback;
                bool effectiveAllowLanHttp = allowLoopbackHttpOnlyForLoopbackOrigin
                    ? isLoopbackHttp
                    : allowLanHttp();

                WebhookUrlValidationResult validation = await urlValidator.ValidateAsync(
                    requestUri?.ToString(),
                    effectiveAllowLanHttp,
                    cancellationToken,
                    requireDnsResolution: true,
                    allowPrivateHttps: allowPrivateHttps);

                if (!validation.IsValid || validation.ResolvedAddresses is null || validation.ResolvedAddresses.Count == 0)
                {
                    throw new HttpRequestException(validation.ErrorMessage ?? "Outbound connection target is not allowed.");
                }

                IReadOnlyList<IPAddress> allowedIps = isLoopbackHttp
                    ? validation.ResolvedAddresses.Where(IPAddress.IsLoopback).ToList()
                    : validation.ResolvedAddresses;
                if (allowedIps.Count == 0)
                {
                    throw new HttpRequestException("Outbound loopback HTTP target resolved to a non-loopback address.");
                }

                // Pin socket connect directly to the validated IP(s) to eliminate DNS rebinding (TOCTOU) while preserving TLS SNI.
                Exception? lastError = null;
                foreach (IPAddress ip in allowedIps)
                {
                    Socket socket = new(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
                    {
                        NoDelay = true,
                    };

                    try
                    {
                        await socket.ConnectAsync(ip, context.DnsEndPoint.Port, cancellationToken);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch (Exception ex) when (ex is SocketException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
                    {
                        socket.Dispose();
                        lastError = ex;
                    }
                    catch
                    {
                        socket.Dispose();
                        throw;
                    }
                }

                throw new HttpRequestException("Failed to connect to validated outbound host.", lastError);
            },
        };
}
