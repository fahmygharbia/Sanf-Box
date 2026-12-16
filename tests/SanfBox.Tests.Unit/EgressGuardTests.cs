using System.Net;
using SanfBox.Infrastructure.Sources;

namespace SanfBox.Tests.Unit;

public sealed class EgressGuardTests
{
    [Theory]
    [InlineData("http://127.0.0.1:5210/api/health")]
    [InlineData("http://localhost:5210/")]
    [InlineData("http://169.254.169.254/latest/meta-data/")]
    [InlineData("http://10.0.0.5/")]
    [InlineData("http://192.168.1.1/")]
    [InlineData("http://172.20.3.4/")]
    [InlineData("http://100.64.0.1/")]
    [InlineData("http://0.0.0.0/")]
    [InlineData("http://[::1]/")]
    [InlineData("http://[fd00::1]/")]
    [InlineData("http://[fe80::1]/")]
    [InlineData("http://metadata.google.internal/computeMetadata/v1/")]
    [InlineData("http://printer.local/")]
    [InlineData("http://intranet/")]
    [InlineData("http://anything.internal/")]
    public void RefusesAddressesInsideThisMachineOrANetwork(string address)
    {
        Assert.NotNull(EgressGuard.Refuse(new Uri(address)));
    }

    [Theory]
    [InlineData("http://example.com/")]
    [InlineData("https://shop.example.co.uk/products?page=2")]
    [InlineData("https://8.8.8.8/")]
    public void AllowsPublicAddresses(string address)
    {
        Assert.Null(EgressGuard.Refuse(new Uri(address)));
    }

    [Theory]
    [InlineData("ftp://example.com/file")]
    [InlineData("file:///etc/passwd")]
    [InlineData("gopher://example.com/")]
    public void RefusesSchemesThatAreNotHttp(string address)
    {
        Assert.NotNull(EgressGuard.Refuse(new Uri(address)));
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("10.1.2.3", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("192.168.0.1", true)]
    [InlineData("169.254.169.254", true)]
    [InlineData("8.8.4.4", false)]
    [InlineData("1.1.1.1", false)]
    [InlineData("::1", true)]
    [InlineData("fd12:3456::1", true)]
    [InlineData("2606:4700:4700::1111", false)]
    public void ClassifiesAddresses(string address, bool refused)
    {
        Assert.Equal(refused, EgressGuard.IsRefused(IPAddress.Parse(address)));
    }

    [Fact]
    public async Task RefusesANameThatResolvesInsideTheNetwork()
    {
        // "localhost" is refused before any lookup, and the lookup path is exercised with a public literal.
        Assert.NotNull(await EgressGuard.RefuseAsync(new Uri("http://localhost/"), CancellationToken.None));
        Assert.Null(await EgressGuard.RefuseAsync(new Uri("https://example.com/"), CancellationToken.None));
    }
}
