using System.Net;
using System.Net.Sockets;
using System.Text;
using SanfBox.Infrastructure.Sources;

namespace SanfBox.Tests.Unit;

public sealed class StoreHttpCredentialTests
{
    [Fact]
    public async Task ATokenNeverFollowsARedirectToAnotherOrigin()
    {
        using var destination = new MiniServer();
        using var source = new MiniServer();

        // The first hop is asked for a token, and answers with a redirect to a different port - a different
        // origin - where a stranger is waiting for it.
        var target = destination.Url;
        source.Respond = $"HTTP/1.1 302 Found\r\nLocation: {target}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";

        var client = new StoreHttp(
            new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }),
            (_, _) => Task.FromResult<string?>(null));
        var response = await client.GetAsync(
            source.Url,
            new Dictionary<string, string> { ["Authorization"] = "Bearer provider-token-123" },
            CancellationToken.None);

        Assert.Null(response);
        Assert.Contains("Bearer provider-token-123", source.LastRequest ?? string.Empty, StringComparison.Ordinal);
        Assert.Null(destination.LastRequest);
    }

    [Fact]
    public async Task ATokenStaysOnItsOwnOrigin()
    {
        using var server = new MiniServer();
        var next = server.Url + "next";
        server.Respond = $"HTTP/1.1 302 Found\r\nLocation: {next}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
        server.RespondAfterFirst = "HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nok";

        var client = new StoreHttp(
            new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }),
            (_, _) => Task.FromResult<string?>(null));
        var response = await client.GetAsync(
            server.Url,
            new Dictionary<string, string> { ["Authorization"] = "Bearer provider-token-123" },
            CancellationToken.None);

        Assert.NotNull(response);
        Assert.Equal(200, response.StatusCode);
        Assert.Contains("Bearer provider-token-123", server.LastRequest ?? string.Empty, StringComparison.Ordinal);
    }

    /// <summary>A one-request-at-a-time HTTP server on this machine, so a redirect can be watched end to end.</summary>
    private sealed class MiniServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _loop;
        private int _served;

        public MiniServer()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            _loop = Task.Run(AcceptAsync);
        }

        public string Url => $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/";

        public string? LastRequest { get; private set; }

        public string Respond { get; set; } = "HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nok";

        public string? RespondAfterFirst { get; set; }

        private async Task AcceptAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync(_stop.Token);
                }
                catch (Exception)
                {
                    return;
                }

                using (client)
                {
                    var stream = client.GetStream();
                    var buffer = new byte[8192];
                    var read = await stream.ReadAsync(buffer, _stop.Token);
                    LastRequest = Encoding.ASCII.GetString(buffer, 0, read);

                    var response = _served++ == 0 || RespondAfterFirst is null ? Respond : RespondAfterFirst;
                    var bytes = Encoding.ASCII.GetBytes(response);
                    await stream.WriteAsync(bytes, _stop.Token);
                    await stream.FlushAsync(_stop.Token);
                }
            }
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
            try
            {
                _loop.Wait(TimeSpan.FromSeconds(1));
            }
            catch (AggregateException)
            {
                // A listener that was stopped mid-accept is the expected way this ends.
            }
        }
    }
}
