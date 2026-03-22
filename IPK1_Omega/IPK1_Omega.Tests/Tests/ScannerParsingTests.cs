using System.Net.Sockets;
using IPK1_Omega.Scanners;

namespace IPK1_Omega.Tests.Tests;

public class ScannerParsingTests
{
    [Fact]
    public void TcpParser_Ipv4SynAckPacket_ReturnsPortsAndFlags()
    {
        byte[] packet = BuildIpv4TcpPacket(srcPort: 80, dstPort: 54321, flags: 0x12);

        var result = TcpScanner.ParseTcpResponseForTests(packet, AddressFamily.InterNetwork);

        Assert.NotNull(result);
        Assert.Equal((ushort)80, result!.SourcePort);
        Assert.Equal((ushort)54321, result.DestinationPort);
        Assert.Equal((byte)0x12, result.Flags);
    }

    [Fact]
    public void TcpParser_Ipv6RstPacket_ReturnsPortsAndFlags()
    {
        byte[] packet = BuildIpv6TcpPacket(srcPort: 22, dstPort: 50000, flags: 0x04);

        var result = TcpScanner.ParseTcpResponseForTests(packet, AddressFamily.InterNetworkV6);

        Assert.NotNull(result);
        Assert.Equal((ushort)22, result!.SourcePort);
        Assert.Equal((ushort)50000, result.DestinationPort);
        Assert.Equal((byte)0x04, result.Flags);
    }

    [Fact]
    public void TcpParser_TooShortIpv4Packet_ReturnsNull()
    {
        byte[] packet = new byte[10];

        var result = TcpScanner.ParseTcpResponseForTests(packet, AddressFamily.InterNetwork);

        Assert.Null(result);
    }

    [Fact]
    public void TcpParser_UnsupportedFamily_ReturnsNull()
    {
        byte[] packet = BuildIpv4TcpPacket(srcPort: 80, dstPort: 12345, flags: 0x12);

        var result = TcpScanner.ParseTcpResponseForTests(packet, AddressFamily.Unspecified);

        Assert.Null(result);
    }

    [Fact]
    public void UdpParser_Icmpv4PortUnreachable_ReturnsEmbeddedDestinationPort()
    {
        byte[] packet = BuildIcmpv4PortUnreachable(embeddedDstPort: 53);

        var result = UdpScanner.ParseIcmpPortUnreachableForTests(packet, AddressFamily.InterNetwork);

        Assert.NotNull(result);
        Assert.Equal((ushort)53, result!.Value);
    }

    [Fact]
    public void UdpParser_Icmpv6PortUnreachable_ReturnsEmbeddedDestinationPort()
    {
        byte[] packet = BuildIcmpv6PortUnreachable(embeddedDstPort: 5353);

        var result = UdpScanner.ParseIcmpPortUnreachableForTests(packet, AddressFamily.InterNetworkV6);

        Assert.NotNull(result);
        Assert.Equal((ushort)5353, result!.Value);
    }

    [Fact]
    public void UdpParser_WrongIcmpCode_ReturnsNull()
    {
        byte[] packet = BuildIcmpv4PortUnreachable(embeddedDstPort: 53);
        packet[1] = 0; // wrong code

        var result = UdpScanner.ParseIcmpPortUnreachableForTests(packet, AddressFamily.InterNetwork);

        Assert.Null(result);
    }

    [Fact]
    public void UdpParser_TruncatedEmbeddedUdpHeader_ReturnsNull()
    {
        byte[] packet = BuildIcmpv4PortUnreachable(embeddedDstPort: 67);
        byte[] truncated = packet[..(packet.Length - 1)];

        var result = UdpScanner.ParseIcmpPortUnreachableForTests(truncated, AddressFamily.InterNetwork);

        Assert.Null(result);
    }

    private static byte[] BuildIpv4TcpPacket(ushort srcPort, ushort dstPort, byte flags)
    {
        const int ipv4HeaderLength = 20;
        const int tcpHeaderLength = 20;
        var packet = new byte[ipv4HeaderLength + tcpHeaderLength];

        packet[0] = 0x45; // version + IHL=5

        packet[ipv4HeaderLength + 0] = (byte)(srcPort >> 8);
        packet[ipv4HeaderLength + 1] = (byte)(srcPort & 0xFF);
        packet[ipv4HeaderLength + 2] = (byte)(dstPort >> 8);
        packet[ipv4HeaderLength + 3] = (byte)(dstPort & 0xFF);
        packet[ipv4HeaderLength + 13] = flags;

        return packet;
    }

    private static byte[] BuildIpv6TcpPacket(ushort srcPort, ushort dstPort, byte flags)
    {
        const int ipv6HeaderLength = 40;
        const int tcpHeaderLength = 20;
        var packet = new byte[ipv6HeaderLength + tcpHeaderLength];

        packet[0] = 0x60; // version 6

        packet[ipv6HeaderLength + 0] = (byte)(srcPort >> 8);
        packet[ipv6HeaderLength + 1] = (byte)(srcPort & 0xFF);
        packet[ipv6HeaderLength + 2] = (byte)(dstPort >> 8);
        packet[ipv6HeaderLength + 3] = (byte)(dstPort & 0xFF);
        packet[ipv6HeaderLength + 13] = flags;

        return packet;
    }

    private static byte[] BuildIcmpv4PortUnreachable(ushort embeddedDstPort)
    {
        const int icmpHeaderLength = 8;
        const int embeddedIpv4HeaderLength = 20;
        const int embeddedUdpHeaderBytesUsed = 4;

        var packet = new byte[icmpHeaderLength + embeddedIpv4HeaderLength + embeddedUdpHeaderBytesUsed];

        packet[0] = 3; // destination unreachable
        packet[1] = 3; // port unreachable

        int ipOffset = icmpHeaderLength;
        packet[ipOffset] = 0x45; // IPv4 + IHL=5

        int udpOffset = icmpHeaderLength + embeddedIpv4HeaderLength;
        packet[udpOffset + 2] = (byte)(embeddedDstPort >> 8);
        packet[udpOffset + 3] = (byte)(embeddedDstPort & 0xFF);

        return packet;
    }

    private static byte[] BuildIcmpv6PortUnreachable(ushort embeddedDstPort)
    {
        const int icmpHeaderLength = 8;
        const int embeddedIpv6HeaderLength = 40;
        const int embeddedUdpHeaderBytesUsed = 4;

        var packet = new byte[icmpHeaderLength + embeddedIpv6HeaderLength + embeddedUdpHeaderBytesUsed];

        packet[0] = 1; // destination unreachable
        packet[1] = 4; // port unreachable

        int udpOffset = icmpHeaderLength + embeddedIpv6HeaderLength;
        packet[udpOffset + 2] = (byte)(embeddedDstPort >> 8);
        packet[udpOffset + 3] = (byte)(embeddedDstPort & 0xFF);

        return packet;
    }
}
