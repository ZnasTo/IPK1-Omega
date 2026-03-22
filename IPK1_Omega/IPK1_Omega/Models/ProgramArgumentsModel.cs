namespace IPK1_Omega.Models
{
    public class ProgramArgumentsModel
    {
        public string? Interface { get; set; }
        public string? Host { get; set; }
        public int Timeout { get; set; } = 1000;
        public bool ShowHelp { get; set; }
        public bool ListInterfaces { get; set; }
        
        // TCP and UDP are 16-bit protocols => ushort in c#
        public List<ushort> TcpPortNumbers { get; set; } = new();
        public List<ushort> UdpPortNumbers { get; set; } = new();

        public bool IsValidForScanning => !string.IsNullOrWhiteSpace(Interface) &&
                                           !string.IsNullOrWhiteSpace(Host) &&
                                           (TcpPortNumbers.Count > 0 ||
                                            UdpPortNumbers.Count > 0);
    }
}
