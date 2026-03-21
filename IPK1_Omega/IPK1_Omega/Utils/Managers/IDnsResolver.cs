using System.Net;

namespace IPK1_Omega.Utils.Managers;

public interface IDnsResolver
{
    IPAddress[] GetHostAddresses(string host);
}

