using System.Net;
using System.Net.Sockets;
using SanfBox.Infrastructure.Sources;

namespace SanfBox.Tests.Unit;

public sealed class GuardedConnectionTests
{
    [Fact]
    public async Task ANameIsResolvedOnceAndTheCheckedAddressIsTheOneConnectedTo()
    {
        // The rebinding case: the first answer is public, the second is this machine. A client that resolved
        // again would connect to 127.0.0.1; the guard must never ask a second time.
        var calls = 0;
        var connection = new GuardedConnection((_, _) =>
        {
            calls++;
            return Task.FromResult(calls == 1
                ? new[] { IPAddress.Parse("93.184.216.34") }
                : new[] { IPAddress.Parse("127.0.0.1") });
        });

        var addresses = await connection.ValidatedAddressesAsync("shop.example", CancellationToken.None);

        Assert.Equal(1, calls);
        Assert.Equal(IPAddress.Parse("93.184.216.34"), addresses[0]);
    }

    [Fact]
    public async Task AnAnswerInsideTheNetworkIsRefused()
    {
        var connection = new GuardedConnection((_, _) => Task.FromResult(new[] { IPAddress.Parse("10.0.0.7") }));

        await Assert.ThrowsAsync<EgressRefusedException>(
            () => connection.ValidatedAddressesAsync("internal.example", CancellationToken.None));
    }

    [Fact]
    public async Task AMixedAnswerIsRefusedEvenWhenOneAddressIsPublic()
    {
        var connection = new GuardedConnection((_, _) => Task.FromResult(new[]
        {
            IPAddress.Parse("93.184.216.34"),
            IPAddress.Parse("192.168.0.10"),
        }));

        await Assert.ThrowsAsync<EgressRefusedException>(
            () => connection.ValidatedAddressesAsync("mixed.example", CancellationToken.None));
    }

    [Fact]
    public async Task ALookupThatFailsIsARefusalNotAPass()
    {
        var connection = new GuardedConnection((_, _) => throw new SocketException((int)SocketError.HostNotFound));

        await Assert.ThrowsAsync<EgressRefusedException>(
            () => connection.ValidatedAddressesAsync("gone.example", CancellationToken.None));
    }

    [Fact]
    public async Task AnEmptyAnswerIsARefusal()
    {
        var connection = new GuardedConnection((_, _) => Task.FromResult(Array.Empty<IPAddress>()));

        await Assert.ThrowsAsync<EgressRefusedException>(
            () => connection.ValidatedAddressesAsync("empty.example", CancellationToken.None));
    }

    [Fact]
    public async Task ARefusedNameNeverOpensASocket()
    {
        // A real listener on this machine: if the guard connected before checking, the listener would accept.
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var connection = new GuardedConnection((_, _) => Task.FromResult(new[] { IPAddress.Loopback }));
            await Assert.ThrowsAsync<EgressRefusedException>(
                async () => await connection.ConnectToAsync("rebind.example", port, CancellationToken.None));

            using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => listener.AcceptTcpClientAsync(timeout.Token).AsTask());
        }
        finally
        {
            listener.Stop();
        }
    }
}
