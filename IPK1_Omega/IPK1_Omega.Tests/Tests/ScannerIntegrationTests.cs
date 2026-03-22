using System.Net;
using System.Net.Sockets;
using IPK1_Omega.Models;
using IPK1_Omega.Scanners;
using IPK1_Omega.Utils.Managers;
using Xunit;

namespace IPK1_Omega.Tests.tests;

public class ScannerIntegrationTests
{
    private const string LocalHost = "127.0.0.1";
    private const string LoopbackInterface = "lo";

    [Fact]
    public async Task TcpScanner_LocalScan_RunsSuccessfully()
    {
        var args = new ProgramArgumentsModel
        {
            Host = LocalHost,
            Interface = LoopbackInterface,
            TcpPortNumbers = new List<ushort> { 22, 80 },
            Timeout = 500
        };

        var sourceAddress = IPAddress.Loopback;
        var targetAddresses = new[] { IPAddress.Loopback };

        var scanner = new TcpScanner(args, sourceAddress, targetAddresses);
        
        // This won't find open ports usually on localhost unless something is listening,
        var exception = await Record.ExceptionAsync(() => scanner.ScanAsync(TestContext.Current.CancellationToken));
        
        Assert.Null(exception);
    }

    [Fact]
    public async Task UdpScanner_LocalScan_RunsSuccessfully()
    {
        var args = new ProgramArgumentsModel
        {
            Host = LocalHost,
            Interface = LoopbackInterface,
            UdpPortNumbers = new List<ushort> { 53, 123 },
            Timeout = 500
        };

        var sourceAddressV4 = IPAddress.Loopback;
        var targetAddresses = new[] { IPAddress.Loopback };

        var scanner = new UdpScanner(args, sourceAddressV4, null, targetAddresses);
        
        var exception = await Record.ExceptionAsync(() => scanner.ScanAsync(TestContext.Current.CancellationToken));
        
        Assert.Null(exception);
    }


    [Fact]
    public async Task TcpScanner_MultiplePorts_RunsSuccessfully()
    {
        var args = new ProgramArgumentsModel
        {
            Host = LocalHost,
            Interface = LoopbackInterface,
            TcpPortNumbers = new List<ushort> { 22, 23, 25, 80, 443 },
            Timeout = 100
        };

        var scanner = new TcpScanner(args, IPAddress.Loopback, new[] { IPAddress.Loopback });
        await scanner.ScanAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task UdpScanner_MultiplePorts_RunsSuccessfully()
    {
        var args = new ProgramArgumentsModel
        {
            Host = LocalHost,
            Interface = LoopbackInterface,
            UdpPortNumbers = new List<ushort> { 53, 67, 68, 123, 161 },
            Timeout = 100
        };

        var scanner = new UdpScanner(args, IPAddress.Loopback, null, new[] { IPAddress.Loopback });
        await scanner.ScanAsync(TestContext.Current.CancellationToken);
    }

    
    // Using scanme.nmap.org as a test target (it is allowed to be scanned)
    [Fact]
    public async Task TcpScanner_ExternalHost_RunsSuccessfully()
    {
        string? activeInterface = InterfaceManager.GetFirstUpInterfaceWithIPv4();
        
        // Skip test if no active interface is found
        if (activeInterface == null) return;

        IPAddress? sourceAddress = InterfaceManager.GetSourceIpForInterface(activeInterface, AddressFamily.InterNetwork);
        if (sourceAddress == null) return;

        // scanme.nmap.org resolves to 45.33.32.156
        var targetIp = IPAddress.Parse("45.33.32.156");
        var args = new ProgramArgumentsModel
        {
            Host = "scanme.nmap.org",
            Interface = activeInterface,
            TcpPortNumbers = new List<ushort> { 80 },
            Timeout = 1000
        };

        var scanner = new TcpScanner(args, sourceAddress, new[] { targetIp });
        await scanner.ScanAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task UdpScanner_ExternalHost_RunsSuccessfully()
    {
        string? activeInterface = InterfaceManager.GetFirstUpInterfaceWithIPv4();
        if (activeInterface == null) return;

        IPAddress? sourceAddress = InterfaceManager.GetSourceIpForInterface(activeInterface, AddressFamily.InterNetwork);
        if (sourceAddress == null) return;

        var targetIp = IPAddress.Parse("45.33.32.156"); // scanme.nmap.org
        var args = new ProgramArgumentsModel
        {
            Host = "scanme.nmap.org",
            Interface = activeInterface,
            UdpPortNumbers = new List<ushort> { 53, 123 },
            Timeout = 1000
        };

        var scanner = new UdpScanner(args, sourceAddress, null, new[] { targetIp });
        await scanner.ScanAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CombinedScanner_ExternalHost_RunsSuccessfully()
    {
        string? activeInterface = InterfaceManager.GetFirstUpInterfaceWithIPv4();
        if (activeInterface == null) return;

        IPAddress? sourceAddress = InterfaceManager.GetSourceIpForInterface(activeInterface, AddressFamily.InterNetwork);
        if (sourceAddress == null) return;

        var targetIp = IPAddress.Parse("45.33.32.156"); // scanme.nmap.org
        var args = new ProgramArgumentsModel
        {
            Host = "scanme.nmap.org",
            Interface = activeInterface,
            TcpPortNumbers = new List<ushort> { 80 },
            UdpPortNumbers = new List<ushort> { 53 },
            Timeout = 1000
        };

        // Run TCP scan
        var tcpScanner = new TcpScanner(args, sourceAddress, new[] { targetIp });
        await tcpScanner.ScanAsync(TestContext.Current.CancellationToken);

        // Run UDP scan
        var udpScanner = new UdpScanner(args, sourceAddress, null, new[] { targetIp });
        await udpScanner.ScanAsync(TestContext.Current.CancellationToken);
    }
}
