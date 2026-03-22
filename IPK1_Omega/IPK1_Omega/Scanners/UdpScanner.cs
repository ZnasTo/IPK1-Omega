using System.Net;
using System.Net.Sockets;
using IPK1_Omega.Models;
using IPK1_Omega.Utils.Enums;
using IPK1_Omega.Utils.IO;

namespace IPK1_Omega.Scanners;

public class UdpScanner(ProgramArgumentsModel args, IPAddress? sourceAddressV4, IPAddress? sourceAddressV6, IPAddress[] targetAddresses) : IScanner
{
    // Magic numbers and protocol-specific values extracted as constants
    private const int ReceiveBufferSize = 8192;
    private const int IcmpHeaderLength = 8;
    private const int Ipv4HeaderMinLength = 20;
    private const int Ipv6HeaderLength = 40;
    private const int UdpHeaderLength = 4;
    private const byte Icmpv4PortUnreachableType = 3;
    private const byte Icmpv4PortUnreachableCode = 3;
    private const byte Icmpv6PortUnreachableType = 1;
    private const byte Icmpv6PortUnreachableCode = 4;

    public async Task ScanAsync(CancellationToken cancellationToken = default)
    {
        var targetPorts = args.UdpPortNumbers.ToList();

        foreach (var targetAddress in targetAddresses)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var sourceAddress = GetSourceAddressForFamily(targetAddress.AddressFamily);
            if (sourceAddress == null)
            {
                continue;
            }

            using var udpSocket = new Socket(targetAddress.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
            udpSocket.Bind(new IPEndPoint(sourceAddress, 0));

            // Create raw socket for ICMP listening
            using var icmpSocket = targetAddress.AddressFamily == AddressFamily.InterNetwork
                ? new Socket(AddressFamily.InterNetwork, SocketType.Raw, ProtocolType.Icmp)
                : new Socket(AddressFamily.InterNetworkV6, SocketType.Raw, ProtocolType.IcmpV6);
            icmpSocket.Bind(new IPEndPoint(sourceAddress, 0));

            var probes = new List<ProbeInfoModel>();

            foreach (var targetPort in targetPorts)
            {
                var probe = new ProbeInfoModel(targetAddress, targetPort, 0);
                probes.Add(probe);

                // Send UDP packet
                var remoteEndpoint = new IPEndPoint(targetAddress, targetPort);
                await udpSocket.SendToAsync(Array.Empty<byte>(), SocketFlags.None, remoteEndpoint, cancellationToken);
            }

            // Listen for ICMP port unreachable responses
            await ReceiveIcmpResponsesAsync(icmpSocket, probes, args.Timeout, targetAddress, cancellationToken);

            // Mark remaining probes as open
            foreach (var probe in probes.Where(p => p.State == PortState.Pending))
            {
                probe.State = PortState.Open;
                OutputWriter.WriteUpdateMessage(targetAddress, probe.TargetPort, Protocol.Udp, probe.State);
            }
        }
    }

    private IPAddress? GetSourceAddressForFamily(AddressFamily family)
    {
        if (family == AddressFamily.InterNetwork)
        {
            return sourceAddressV4;
        }

        if (family == AddressFamily.InterNetworkV6)
        {
            return sourceAddressV6;
        }

        return null;
    }

    private async Task ReceiveIcmpResponsesAsync(Socket icmpSocket, List<ProbeInfoModel> probes, int timeoutMs, IPAddress targetAddress, CancellationToken cancellationToken)
    {
        var buffer = new byte[ReceiveBufferSize];
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeoutMs);

        while (!timeoutCts.IsCancellationRequested)
        {
            try
            {
                int received = await icmpSocket.ReceiveAsync(buffer, SocketFlags.None, timeoutCts.Token);
                if (received <= 0)
                {
                    continue;
                }

                // Parse ICMP response
                var icmpPort = TryParseIcmpPortUnreachable(buffer.AsSpan(0, received), icmpSocket.AddressFamily);
                if (icmpPort == null)
                {
                    continue;
                }

                var probe = probes.FirstOrDefault(p => p.TargetPort == icmpPort && p.State == PortState.Pending);
                if (probe == null)
                {
                    continue;
                }

                probe.State = PortState.Closed;
                OutputWriter.WriteUpdateMessage(targetAddress, probe.TargetPort, Protocol.Udp, probe.State);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut || ex.SocketErrorCode == SocketError.WouldBlock || ex.SocketErrorCode == SocketError.Interrupted)
            {
                break;
            }
        }
    }

    private static ushort? TryParseIcmpPortUnreachable(ReadOnlySpan<byte> packet, AddressFamily family)
    {
        if (packet.Length < IcmpHeaderLength)
            return null;

        byte icmpType = packet[0];
        byte icmpCode = packet[1];

        if (family == AddressFamily.InterNetwork)
        {
            // ICMPv4 port unreachable
            if (icmpType != Icmpv4PortUnreachableType || icmpCode != Icmpv4PortUnreachableCode)
                return null;

            // After 8-byte ICMP header comes the original IP header
            int embeddedIpOffset = IcmpHeaderLength;
            if (packet.Length < embeddedIpOffset + Ipv4HeaderMinLength)
                return null;

            int embeddedIpHeaderLen = (packet[embeddedIpOffset] & 0x0F) * 4;
            int embeddedUdpOffset = embeddedIpOffset + embeddedIpHeaderLen;

            // Need at least 4 bytes of UDP header
            if (packet.Length < embeddedUdpOffset + UdpHeaderLength)
                return null;

            ushort targetPort = (ushort)((packet[embeddedUdpOffset + 2] << 8) | packet[embeddedUdpOffset + 3]);
            return targetPort;
        }
        else if (family == AddressFamily.InterNetworkV6)
        {
            // ICMPv6 port unreachable
            if (icmpType != Icmpv6PortUnreachableType || icmpCode != Icmpv6PortUnreachableCode)
                return null;

            // After 8-byte ICMPv6 header comes the original IPv6 header
            int embeddedUdpOffset = IcmpHeaderLength + Ipv6HeaderLength;
            if (packet.Length < embeddedUdpOffset + UdpHeaderLength)
                return null;

            ushort targetPort = (ushort)((packet[embeddedUdpOffset + 2] << 8) | packet[embeddedUdpOffset + 3]);
            return targetPort;
        }

        return null;
    }

    // Test seam for parser unit tests; keeps production parser implementation unchanged.
    internal static ushort? ParseIcmpPortUnreachableForTests(byte[] packet, AddressFamily family)
    {
        return TryParseIcmpPortUnreachable(packet, family);
    }
}