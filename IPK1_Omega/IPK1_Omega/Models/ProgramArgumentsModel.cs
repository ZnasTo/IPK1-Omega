namespace IPK1_Omega.Models
{
    public class ProgramArgumentsModel
    {
        public string? Interface { get; set; }
        public string? TcpPorts { get; set; }
        public string? UdpPorts { get; set; }
        public string? Host { get; set; }
        public int Timeout { get; set; } = 1000;
        public bool ShowHelp { get; set; }
        public bool ListInterfaces { get; set; }
        
        public bool IsValidForScanning => !string.IsNullOrWhiteSpace(Interface) &&
                                           !string.IsNullOrWhiteSpace(Host) &&
                                           (!string.IsNullOrWhiteSpace(TcpPorts) ||
                                            !string.IsNullOrWhiteSpace(UdpPorts));
        //
        // public bool HasScanType => !string.IsNullOrWhiteSpace(TcpPorts) ||
        //                            !string.IsNullOrWhiteSpace(UdpPorts);
    }
}
