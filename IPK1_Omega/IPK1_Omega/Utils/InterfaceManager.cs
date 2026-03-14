using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace IPK1_Omega.Utils;

public class InterfaceManager
{
    public static IPAddress GetSourceIpForInterface(string interfaceName, AddressFamily family)
    {
        var networkInterface = NetworkInterface.GetAllNetworkInterfaces()
            .FirstOrDefault(i => i.Name == interfaceName);

        if (networkInterface == null) 
        {
            ErrorHandler.ExitWithError($"Interface '{interfaceName}' not found.", ExitCode.InvalidProgramArguments);
        }

        return networkInterface.GetIPProperties().UnicastAddresses
            .Select(ua => ua.Address)
            .FirstOrDefault(a => a.AddressFamily == family);
    }
}