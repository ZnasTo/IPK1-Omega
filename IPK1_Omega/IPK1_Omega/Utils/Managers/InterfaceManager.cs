using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace IPK1_Omega.Utils.Managers;

public interface IInterfaceResolver
{
    IPAddress? GetSourceIpForInterface(string interfaceName, AddressFamily family);
}

public class InterfaceResolver : IInterfaceResolver
{
    public IPAddress? GetSourceIpForInterface(string interfaceName, AddressFamily family)
    {
        return InterfaceManager.GetSourceIpForInterface(interfaceName, family);
    }
}

public class InterfaceManager 
{
    public static IPAddress? GetSourceIpForInterface(string interfaceName, AddressFamily family)
    {
        var networkInterface = NetworkInterface.GetAllNetworkInterfaces()
            .FirstOrDefault(i => i.Name == interfaceName);

        return networkInterface?.GetIPProperties().UnicastAddresses
            .Select(ua => ua.Address)
            .FirstOrDefault(a => a.AddressFamily == family);
    }
}