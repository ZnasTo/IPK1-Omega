using IPK1_Omega.IO;
using IPK1_Omega.Scanners;
using IPK1_Omega.Utils;
using System.Net;
using System.Net.Sockets;

// TODO: make it sudo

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

// Get the host and source IP address
var hostAdresses = Dns.GetHostAddresses(parsedArgs.Host);
var sourceIpAddress = InterfaceManager.GetSourceIpForInterface(parsedArgs.Interface, AddressFamily.InterNetwork);

// TCP scan
if (parsedArgs.TcpPortNumbers.Count > 0)
{
    var tcpScanner = new TcpScanner(parsedArgs, sourceIpAddress, hostAdresses);
    await tcpScanner.ScanAsync(cts.Token);
}


// TODO: Does the address family always match?
return 0;
