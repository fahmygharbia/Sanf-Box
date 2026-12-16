using System.Net;
using System.Net.Sockets;

namespace SanfBox.Infrastructure.Sources;

/// <summary>
/// Refused by the egress guard: the address is inside this machine or a private network, or the name could not
/// be resolved at all. Both are refusals, because a name nobody could look up is not a name that was checked.
/// </summary>
public sealed class EgressRefusedException : Exception
{
    public EgressRefusedException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>
/// The connection half of the egress guard. Checking a name and then handing the name to a client that resolves
/// it again is not a check: the second answer can be a different address, and it is the one that gets connected
/// to. So the address is resolved once, every answer is checked, and the socket is opened to the address that
/// was checked. The request still carries its own host name, so the Host header and TLS SNI are the shop's.
/// </summary>
public sealed class GuardedConnection
{
    /// <summary>How a name becomes addresses. Injectable so a test can answer differently on a second lookup.</summary>
    public delegate Task<IPAddress[]> Resolver(string host, CancellationToken cancellationToken);

    private readonly Resolver _resolve;

    public GuardedConnection(Resolver? resolve = null) => _resolve = resolve ?? Dns.GetHostAddressesAsync;

    /// <summary>
    /// Opens the socket for one request. The address used is the one that was validated here, and the address
    /// actually reached is checked once more before the stream is handed over.
    /// </summary>
    public ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        return ConnectToAsync(context.DnsEndPoint.Host, context.DnsEndPoint.Port, cancellationToken);
    }

    /// <summary>The same connection, without the handler's context type, so a test can drive it.</summary>
    public async ValueTask<Stream> ConnectToAsync(string host, int port, CancellationToken cancellationToken)
    {
        var addresses = await ValidatedAddressesAsync(host, cancellationToken).ConfigureAwait(false);

        Exception? last = null;
        foreach (var address in addresses)
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, port), cancellationToken).ConfigureAwait(false);

                // The backstop: whatever the socket reached must be the address that was checked.
                if (socket.RemoteEndPoint is IPEndPoint reached && EgressGuard.IsRefused(reached.Address))
                {
                    throw new EgressRefusedException("الاتصال وصل لعنوان داخلي، فاتقفل.");
                }

                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (EgressRefusedException)
            {
                socket.Dispose();
                throw;
            }
            catch (SocketException error)
            {
                socket.Dispose();
                last = error;
            }
        }

        throw new EgressRefusedException("مقدرناش نوصل للعنوان ده.", last);
    }

    /// <summary>
    /// Every address this host may be connected to, resolved exactly once. An empty answer, a lookup that
    /// throws, or any answer inside the private network is a refusal - never a pass.
    /// </summary>
    public async Task<IReadOnlyList<IPAddress>> ValidatedAddressesAsync(string host, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            throw new EgressRefusedException("العنوان مفيهوش اسم موقع.");
        }

        if (IPAddress.TryParse(host.Trim('[', ']'), out var literal))
        {
            return EgressGuard.IsRefused(literal)
                ? throw new EgressRefusedException("العنوان ده بيشاور على شبكة داخلية، ومش بنجيب منه.")
                : [literal];
        }

        IPAddress[] resolved;
        try
        {
            resolved = await _resolve(host, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is SocketException or ArgumentException)
        {
            // A lookup that failed is a name nobody checked. Failing open here is how a name that answers
            // differently the second time gets in.
            throw new EgressRefusedException("معرفناش نترجم اسم الموقع ده، فمش بنجيب منه.", error);
        }

        if (resolved.Length == 0)
        {
            throw new EgressRefusedException("معرفناش نترجم اسم الموقع ده، فمش بنجيب منه.");
        }

        if (resolved.Any(EgressGuard.IsRefused))
        {
            throw new EgressRefusedException("العنوان ده بيشاور على شبكة داخلية، ومش بنجيب منه.");
        }

        return resolved;
    }
}
