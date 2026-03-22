using System.Net;
using IPK1_Omega.Utils.Enums;

namespace IPK1_Omega.Models;

public class ProbeInfoModel(IPAddress targetAddress, ushort targetPort, ushort sourcePort)
{
    public IPAddress TargetAddress { get; } = targetAddress;
    public ushort TargetPort { get; } = targetPort;
    public ushort SourcePort { get; } = sourcePort;
    public PortState State { get; set; } = PortState.Pending;
}