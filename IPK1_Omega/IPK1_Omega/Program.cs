using IPK1_Omega.IO;
using IPK1_Omega.Scanners;
using IPK1_Omega.Utils;
using System.Net;
using System.Net.Sockets;
using IPK1_Omega.Utils.ErrorHandeling;
using IPK1_Omega.Utils.Managers;

// TODO: commits, test in nix

// In Program.cs

try
{
    return await new AppRunner(new DnsResolver(), new InterfaceResolver()).RunAsync(args);
}
catch (Exception ex)
{
    ErrorHandler.ExitWithError(ex.Message, ExitCode.UnexpectedError);
    return (int)ExitCode.UnexpectedError; // This line is unreachable, but required for compilation
}

public class AppRunner(IDnsResolver dnsResolver, IInterfaceResolver interfaceResolver)
{
    public async Task<int> RunAsync(string[] args)
    {
        // Handle Ctrl+C
        var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        // Handle SIGTERM
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            cts.Cancel();
        };

        // Parse command-line arguments
        var loader = new ArgumentsLoader();
        var parsedArgs = loader.Load(args);

        // Handle help flag
        if (parsedArgs.ShowHelp)
        {
            Environment.Exit(0);
        }

        // List interfaces
        if (parsedArgs.ListInterfaces)
        {
            loader.PrintActiveInterfaces();
            Environment.Exit(0);
        }

        // Validate arguments for scanning
        if (!parsedArgs.IsValidForScanning)
        {
            ErrorHandler.ExitWithError("Invalid arguments for scanning", ExitCode.InvalidProgramArguments);
        }

        IPAddress[] hostAdresses = [];
            
        // Get the host and source IP addresses
        try
        {
            hostAdresses = dnsResolver.GetHostAddresses(parsedArgs.Host);
        }
        catch (Exception e)
        {
            ErrorHandler.ExitWithError("Unable to resolve host address", ExitCode.InvalidProgramArguments);
        }

        // Get the source IP addresses for the specified interface
        IPAddress? sourceIpAddressV4 = interfaceResolver.GetSourceIpForInterface(parsedArgs.Interface, AddressFamily.InterNetwork);
        IPAddress? sourceIpAddressV6 = interfaceResolver.GetSourceIpForInterface(parsedArgs.Interface, AddressFamily.InterNetworkV6);

        if (sourceIpAddressV4 == null && sourceIpAddressV6 == null)
        {
            ErrorHandler.ExitWithError("No usable source IP address found for the selected interface.", ExitCode.InvalidProgramArguments);
        }

        var sourceIpAddress = sourceIpAddressV4 ?? sourceIpAddressV6!;

        // TCP scan
        if (parsedArgs.TcpPortNumbers.Count > 0)
        {
            var tcpScanner = new TcpScanner(parsedArgs, sourceIpAddress, hostAdresses);
            await tcpScanner.ScanAsync(cts.Token);
        }

        if (parsedArgs.Interface is "lo" or "localhost")
        {
            hostAdresses = hostAdresses // Purge the IPv6 loopback address, because in the examples, only the IPv4 loopback address is used for scanning
                .Where(ip => ip.AddressFamily != AddressFamily.InterNetworkV6)
                .ToArray();
        }

        // UDP scan
        if (parsedArgs.UdpPortNumbers.Count > 0)
        {
            var udpScanner = new UdpScanner(parsedArgs, sourceIpAddressV4, sourceIpAddressV6, hostAdresses);
            await udpScanner.ScanAsync(cts.Token);
        }

        return 0;
    }
}
