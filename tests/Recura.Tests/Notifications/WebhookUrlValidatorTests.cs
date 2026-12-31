using System.Net;
using System.Net.Sockets;
using System.Text;
using Recura.Application.Notifications;
using Recura.Infrastructure.Notifications;

namespace Recura.Tests.Notifications;

public sealed class WebhookUrlValidatorTests
{
    private static WebhookUrlValidator CreateValidator(Dictionary<string, IPAddress[]> dnsMap) =>
        new(new FakeDnsResolver(dnsMap));

    [Theory]
    [InlineData("https://hooks.example.com/abc", false)]
    [InlineData("https://hooks.example.com/abc", true)]
    public async Task AllowsHttpsPublicEndpointsRegardlessOfLanSetting(string url, bool allowLanHttp)
    {
        WebhookUrlValidator validator = CreateValidator(new()
        {
            ["hooks.example.com"] = [IPAddress.Parse("93.184.216.34")],
        });

        WebhookUrlValidationResult result = await validator.ValidateAsync(url, allowLanHttp, CancellationToken.None);
        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("http://192.168.1.50:8080/hook")]
    [InlineData("http://10.0.0.5/ntfy")]
    [InlineData("http://172.18.0.4:80/message")]
    [InlineData("http://127.0.0.1:9000/hook")]
    [InlineData("http://[::1]:8080/hook")]
    public async Task LanHttpAllowedOnlyWhenEnabled(string url)
    {
        WebhookUrlValidator validator = CreateValidator([]);

        Assert.False((await validator.ValidateAsync(url, allowLanHttp: false, CancellationToken.None)).IsValid);
        Assert.True((await validator.ValidateAsync(url, allowLanHttp: true, CancellationToken.None)).IsValid);
    }

    [Fact]
    public async Task PublicHttpAlwaysRejectedEvenWhenLanHttpEnabled()
    {
        WebhookUrlValidator validator = CreateValidator(new()
        {
            ["hooks.example.com"] = [IPAddress.Parse("93.184.216.34")],
        });

        WebhookUrlValidationResult result = await validator.ValidateAsync(
            "http://hooks.example.com/hook",
            allowLanHttp: true,
            CancellationToken.None);
        Assert.False(result.IsValid);
    }

    [Theory]
    [InlineData("http://169.254.169.254/latest/meta-data")]
    [InlineData("https://169.254.169.254/latest/meta-data")]
    [InlineData("https://100.100.100.200/latest/meta-data")]
    [InlineData("https://[::ffff:169.254.169.254]/meta")]
    [InlineData("https://[::169.254.169.254]/meta")]
    [InlineData("https://[2002:a9fe:a9fe::]/meta")]
    [InlineData("https://[2001:0000:4136:e378::1]/meta")]
    [InlineData("https://[fec0::1]/meta")]
    [InlineData("https://198.18.0.1/meta")]
    [InlineData("https://240.0.0.1/meta")]
    [InlineData("https://[fd00:ec2::254]/meta")]
    [InlineData("ftp://example.com/file")]
    [InlineData("file:///etc/passwd")]
    public async Task AlwaysRejectsMetadataAndNonHttpSchemes(string url)
    {
        WebhookUrlValidator validator = CreateValidator([]);

        WebhookUrlValidationResult result = await validator.ValidateAsync(
            url,
            allowLanHttp: true,
            CancellationToken.None);
        Assert.False(result.IsValid);
    }

    [Fact]
    public async Task UnresolvableHttpHostnameIsRejectedEvenWhenLanHttpEnabled()
    {
        WebhookUrlValidator validator = CreateValidator([]);

        WebhookUrlValidationResult result = await validator.ValidateAsync(
            "http://unknown-lan-host.local/hook",
            allowLanHttp: true,
            CancellationToken.None);
        Assert.False(result.IsValid);
    }

    [Theory]
    [InlineData("http://push.example.com/sub")]
    [InlineData("https://127.0.0.1/sub")]
    [InlineData("https://192.168.1.10/sub")]
    [InlineData("https://10.0.0.1/sub")]
    [InlineData("https://100.64.0.1/sub")]
    [InlineData("https://[fc00::1]/sub")]
    [InlineData("https://[64:ff9b::1]/sub")]
    [InlineData("https://0.0.0.0/sub")]
    [InlineData("https://169.254.169.254/sub")]
    public async Task DisallowingPrivateHttpsRejectsNonPublicAndHttpEndpoints(string url)
    {
        WebhookUrlValidator validator = CreateValidator([]);

        WebhookUrlValidationResult result = await validator.ValidateAsync(
            url,
            allowLanHttp: false,
            CancellationToken.None,
            requireDnsResolution: true,
            allowPrivateHttps: false);
        Assert.False(result.IsValid);
    }

    [Fact]
    public async Task PublicHttpsPopulatesResolvedAddressesForPinning()
    {
        IPAddress expected = IPAddress.Parse("93.184.216.34");
        WebhookUrlValidator validator = CreateValidator(new()
        {
            ["push.example.com"] = [expected],
        });

        WebhookUrlValidationResult result = await validator.ValidateAsync(
            "https://push.example.com/sub",
            allowLanHttp: false,
            CancellationToken.None,
            requireDnsResolution: true,
            allowPrivateHttps: false);

        Assert.True(result.IsValid);
        Assert.NotNull(result.ResolvedAddresses);
        Assert.Equal([expected], result.ResolvedAddresses);
    }

    [Fact]
    public async Task OutboundHandlerLoopbackOriginModePinsOnlyLoopbackHttp()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        Task acceptTask = Task.Run(async () =>
        {
            using TcpClient accepted = await listener.AcceptTcpClientAsync();
            await using NetworkStream stream = accepted.GetStream();
            byte[] buffer = new byte[1024];
            _ = await stream.ReadAsync(buffer);
            byte[] response = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nok");
            await stream.WriteAsync(response);
        });

        WebhookUrlValidator nonLoopbackDns = CreateValidator(new()
        {
            ["localhost"] = [IPAddress.Parse("10.0.0.5")],
        });
        using HttpClient blockedNonLoopbackClient = new(OutboundHttpHandlerFactory.Create(
            nonLoopbackDns,
            () => true,
            allowPrivateHttps: true,
            allowLoopbackHttpOnlyForLoopbackOrigin: true));
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            blockedNonLoopbackClient.GetAsync($"http://192.168.1.50:{port}/oidc"));
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            blockedNonLoopbackClient.GetAsync($"http://localhost:{port}/oidc"));

        WebhookUrlValidator mixedDns = CreateValidator(new()
        {
            ["localhost"] = [IPAddress.Parse("10.0.0.5"), IPAddress.Loopback],
        });
        using SocketsHttpHandler handler = OutboundHttpHandlerFactory.Create(
            mixedDns,
            () => false,
            allowPrivateHttps: true,
            allowLoopbackHttpOnlyForLoopbackOrigin: true);
        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseProxy);
        Assert.Equal(TimeSpan.FromMinutes(2), handler.PooledConnectionLifetime);

        using HttpClient loopbackClient = new(handler);
        Assert.Equal("ok", await loopbackClient.GetStringAsync($"http://localhost:{port}/oidc"));
        await acceptTask;
    }

    private sealed class FakeDnsResolver(Dictionary<string, IPAddress[]> map) : IDnsResolver
    {
        public Task<IPAddress[]> GetHostAddressesAsync(string host, CancellationToken cancellationToken)
        {
            if (map.TryGetValue(host, out IPAddress[]? addresses))
            {
                return Task.FromResult(addresses);
            }

            throw new SocketException((int)SocketError.HostNotFound);
        }
    }
}
