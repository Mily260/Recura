using System.Net;
using System.Net.Sockets;
using Recura.Application.Notifications;

namespace Recura.Infrastructure.Notifications;

internal static class OutboundHttpHandlerFactory
{
    public static SocketsHttpHandler Create(
        WebhookUrlValidator urlValidator,
        Func<bool> allowLanHttp,
        bool allowPrivateHttps) =>
        new()
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ConnectCallback = async (context, cancellationToken) =>
            {
                Uri? requestUri = context.InitialRequestMessage?.RequestUri;
                WebhookUrlValidationResult validation = await urlValidator.ValidateAsync(
                    requestUri?.ToString(),
                    allowLanHttp(),
                    cancellationToken,
                    requireDnsResolution: true,
                    allowPrivateHttps: allowPrivateHttps);

                if (!validation.IsValid || validation.ResolvedAddresses is null || validation.ResolvedAddresses.Count == 0)
                {
                    throw new HttpRequestException(validation.ErrorMessage ?? "Outbound connection target is not allowed.");
                }

                // Pin socket connect directly to the validated IP(s) to eliminate DNS rebinding (TOCTOU) while preserving TLS SNI.
                Exception? lastError = null;
                foreach (IPAddress ip in validation.ResolvedAddresses)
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
