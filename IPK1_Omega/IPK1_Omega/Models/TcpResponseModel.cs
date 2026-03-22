namespace IPK1_Omega.Models
{

    public class TcpResponseModel(ushort sourcePort, ushort destinationPort, byte flags)
    {
        public ushort SourcePort { get; } = sourcePort;
        public ushort DestinationPort { get; } = destinationPort;
        public byte Flags { get; } = flags;
    }
}

