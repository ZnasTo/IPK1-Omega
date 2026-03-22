using System.Net;

namespace IPK1_Omega.Utils.Managers;

public class DnsResolver : IDnsResolver
{
    public IPAddress[] GetHostAddresses(string host)
    {
        return Dns.GetHostAddresses(host);
    }
}

