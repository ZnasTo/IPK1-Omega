using IPK1_Omega.IO;
using IPK1_Omega.Utils;
using System.Net;
using System.Net.Sockets;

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
    ErrorHandler.ExitWithError("Invalid arguments for scanning");
}

var HostAdresses = Dns.GetHostAddresses(parsedArgs.Host);
var sourceIpAddress = InterfaceManager.GetSourceIpForInterface(parsedArgs.Interface, AddressFamily.InterNetwork);