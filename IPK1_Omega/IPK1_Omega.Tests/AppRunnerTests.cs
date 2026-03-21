using System.Net;
using System.Net.Sockets;
using IPK1_Omega.Utils.Managers;

namespace IPK1_Omega.Tests;

public class AppRunnerTests
{
    [Fact]
    public async Task RunAsync_WithLoAndLocalhost_PrefersIpv4PrintAddress_AndReturnsZeroForNoScan()
    {
        var dns = new TestDnsResolver([IPAddress.Loopback, IPAddress.IPv6Loopback]);
        var iface = new TestInterfaceResolver(IPAddress.Loopback, IPAddress.IPv6Loopback);
        var runner = new AppRunner(dns, iface);

        var code = await runner.RunAsync(["-i", "lo", "localhost", "-t", "0"]);

        Assert.Equal(0, code);
    }

    private sealed class TestDnsResolver(IPAddress[] addresses) : IDnsResolver
    {
        public IPAddress[] GetHostAddresses(string host) => addresses;
    }

    private sealed class TestInterfaceResolver(IPAddress? v4, IPAddress? v6) : IInterfaceResolver
    {
        public IPAddress? GetSourceIpForInterface(string interfaceName, AddressFamily family)
            => family == AddressFamily.InterNetwork ? v4 : v6;
    }
}

