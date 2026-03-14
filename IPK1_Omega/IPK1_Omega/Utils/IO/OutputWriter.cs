using System.Net;
using IPK1_Omega.Utils.Enums;

namespace IPK1_Omega.Utils.IO;

public static class OutputWriter
{
    public static void WriteUpdateMessage(IPAddress address, ushort port, Protocol protocol, PortState state)
    {
        Console.WriteLine($"{address} {port} {protocol.ToString().ToLower()} {state.ToString().ToLower()}");
    }
}