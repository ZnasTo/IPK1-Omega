using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using IPK1_Omega.Models;
using IPK1_Omega.Utils.Enums;
using IPK1_Omega.Utils.IO;

namespace IPK1_Omega.Scanners;

public class TcpScanner(ProgramArgumentsModel args, IPAddress sourceAddress, IPAddress[] targetAddresses) : IScanner
{
    #region Fields and constants
    // User-available port range (IANA recommended)
    private const ushort UserAvailablePortMin = 49152;
    private const ushort UserAvailablePortMax = 65535;

    // TCP header length 
    private const int TcpHeaderLength = 20;

    // TCP window size
    private const ushort TcpWindowSize = 64240;
    private const int ReceiveBufferSize = 8192;

    private readonly Random _random = new();

    // Response parsing constants
    private const int MinIPv4HeaderLength = 20;
    private const int MinIPv6HeaderLength = 40;
    private const int PortFieldSize = 2;
    private const int TcpFlagsOffset = 13;
    private const byte IpHeaderLengthMask = 0x0F;
    private const int IpHeaderLengthMultiplier = 4;

    // TCP flag constants
    private const byte TcpSynAckFlags = 0x12;
    private const byte TcpRstFlag = 0x04;

    #endregion


    // Performs TCP SYN scan on specified target addresses and ports.
    // Sends a single SYN packet, waits for responses, and marks port states.
    public async Task ScanAsync(CancellationToken cancellationToken = default)
    {
        var targetPorts = args.TcpPortNumbers.ToList();

        foreach (var targetAddress in targetAddresses)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (targetAddress.AddressFamily != sourceAddress.AddressFamily)
            {
                continue;
            }

            using var tcpRawSocket = new Socket(targetAddress.AddressFamily, SocketType.Raw, ProtocolType.Tcp);

            if (targetAddress.AddressFamily == AddressFamily.InterNetwork)
            {
                tcpRawSocket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.HeaderIncluded, false);
            }

            tcpRawSocket.Bind(new IPEndPoint(sourceAddress, 0));

            var probes = new List<ProbeInfoModel>();

            foreach (var targetPort in targetPorts)
            {
                ushort sourcePort = GetUniqueSourcePort(probes);
                var probe = new ProbeInfoModel(targetAddress, targetPort, sourcePort);
                probes.Add(probe);

                // // Bind socket to probe's source port to ensure correct outgoing port
                // tcpRawSocket.Bind(new IPEndPoint(sourceAddress, sourcePort));
                await SendSynAsync(tcpRawSocket, probe, cancellationToken);
            }

            // First timeout window for initial SYN packets.
            await ReceiveResponsesAsync(tcpRawSocket, probes, args.Timeout, cancellationToken);

            // Send second SYN only for probes that are still unresolved after first timeout.
            var pendingAfterFirstTimeout = probes.Where(probe => probe.State == PortState.Pending).ToList();
            foreach (var probe in pendingAfterFirstTimeout)
            {
                await SendSynAsync(tcpRawSocket, probe, cancellationToken);
            }

            // Second timeout window for retransmitted SYN packets.
            await ReceiveResponsesAsync(tcpRawSocket, probes, args.Timeout, cancellationToken);

            // Mark probes unresolved even after second timeout as filtered.
            foreach (var probe in probes.Where(probe => probe.State == PortState.Pending))
            {
                probe.State = PortState.Filtered;
                OutputWriter.WriteUpdateMessage(probe.TargetAddress, probe.TargetPort, Protocol.Tcp, probe.State);
            }
        }
    }

    private byte[] CreateSynPacket(IPAddress srcIp, IPAddress dstIp, ushort srcPort, ushort dstPort)
    {
        byte[] packet = new byte[TcpHeaderLength]; // TCP header without options

        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(0, 2), srcPort); // source port
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(2, 2), dstPort); // destination port
        BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(4, 4), (uint)_random.Next(int.MinValue, int.MaxValue)); // initial sequence number
        BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(8, 4), 0); // ACK number (unused for first SYN)
        packet[12] = 0x50; // data offset=5 (20 B header), reserved bits=0
        packet[13] = 0x02; // SYN flag
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(14, 2), TcpWindowSize); // advertised receive window
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(16, 2), 0); // checksum placeholder
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(18, 2), 0); // urgent pointer (used only with URG)

        ushort checksum = CalculateChecksum(srcIp, dstIp, packet);
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(16, 2), checksum); // final TCP checksum

        return packet;
    }

    private async Task SendSynAsync(Socket tcpRawSocket, ProbeInfoModel probe, CancellationToken cancellationToken)
    {
        byte[] synPacket = CreateSynPacket(sourceAddress, probe.TargetAddress, probe.SourcePort, probe.TargetPort);
        EndPoint remoteEndpoint = new IPEndPoint(probe.TargetAddress, probe.TargetPort);
        await tcpRawSocket.SendToAsync(synPacket, SocketFlags.None, remoteEndpoint, cancellationToken);
    }


    // Listens for incoming TCP responses and updates the state of probes based on the received packets.
    private async Task ReceiveResponsesAsync(Socket tcpRawSocket, List<ProbeInfoModel> probes, int timeoutMs, CancellationToken cancellationToken)
    {
        var buffer = new byte[ReceiveBufferSize];

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeoutMs);

        while (!timeoutCts.IsCancellationRequested)
        {
            try
            {
                // Receive packet from socket
                int received = await tcpRawSocket.ReceiveAsync(buffer, SocketFlags.None, timeoutCts.Token);
                if (received <= 0)
                {
                    // No data received, skip
                    continue;
                }

                var tcpResponse = TryParseTcpResponse(buffer.AsSpan(0, received), sourceAddress.AddressFamily);
                if (tcpResponse == null)
                {
                    // Parsing failed, skip
                    continue;
                }

                var probe = probes.FirstOrDefault(p => p.SourcePort == tcpResponse.DestinationPort && p.State == PortState.Pending);

                if (probe == null)
                {
                    // No matching pending probe, skip
                    continue;
                }

                bool synAck = (tcpResponse.Flags & TcpSynAckFlags) == TcpSynAckFlags;
                bool rst = (tcpResponse.Flags & TcpRstFlag) != 0;

                if (synAck)
                {
                    probe.State = PortState.Open;
                    OutputWriter.WriteUpdateMessage(probe.TargetAddress, probe.TargetPort, Protocol.Tcp, probe.State);
                }
                else if (rst)
                {
                    probe.State = PortState.Closed;
                    OutputWriter.WriteUpdateMessage(probe.TargetAddress, probe.TargetPort, Protocol.Tcp, probe.State);
                }
            }
            catch (OperationCanceledException)
            {
                // Timeout or cancellation
                break;
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut || ex.SocketErrorCode == SocketError.WouldBlock || ex.SocketErrorCode == SocketError.Interrupted)
            {
                // Socket timeout or interruption
                break;
            }
        }
    }

    // Parses a raw TCP response packet and extracts the source port, destination port, and TCP flags.
    private static TcpResponseModel? TryParseTcpResponse(ReadOnlySpan<byte> packet, AddressFamily family)
    {
        int tcpOffset;

        // Handle IPv4 packets
        if (family == AddressFamily.InterNetwork)
        {
            if (packet.Length < MinIPv4HeaderLength)
            {
                return null;
            }

            int ipHeaderLength = (packet[0] & IpHeaderLengthMask) * IpHeaderLengthMultiplier;
            // Ensure enough bytes for TCP header after IP header
            if (packet.Length < ipHeaderLength + TcpHeaderLength)
            {
                return null;
            }

            tcpOffset = ipHeaderLength;
        }
        // Handle IPv6 packets
        else if (family == AddressFamily.InterNetworkV6)
        {
            if (packet.Length < MinIPv6HeaderLength + TcpHeaderLength)
            {
                return null;
            }

            tcpOffset = MinIPv6HeaderLength;
        }
        else
        {
            // Unsupported address family
            return null;
        }

        ushort srcPort = BinaryPrimitives.ReadUInt16BigEndian(packet.Slice(tcpOffset, PortFieldSize));
        ushort dstPort = BinaryPrimitives.ReadUInt16BigEndian(packet.Slice(tcpOffset + PortFieldSize, PortFieldSize));
        byte flags = packet[tcpOffset + TcpFlagsOffset];

        return new TcpResponseModel(srcPort, dstPort, flags);
    }

    // Finds unused source port for a probe
    private ushort GetUniqueSourcePort(List<ProbeInfoModel> probes)
    {
        ushort candidate;
        do
        {
            candidate = GetUserAvailablePort();
        } while (probes.Any(p => p.SourcePort == candidate));

        return candidate;
    }

    // Randomly selects a port form the available range
    // NOTE: This is not perfect a lot of collisions can happen, but it is good enough for our purposes
    private ushort GetUserAvailablePort()
    {

        return (ushort)_random.Next(UserAvailablePortMin, UserAvailablePortMax);
    }

    private ushort CalculateChecksum(IPAddress srcIp, IPAddress dstIp, byte[] tcpHeader)
    {
        byte[] pseudoHeader = BuildPseudoHeader(srcIp, dstIp, tcpHeader.Length); // required by TCP checksum
        byte[] data = new byte[pseudoHeader.Length + tcpHeader.Length];

        Buffer.BlockCopy(pseudoHeader, 0, data, 0, pseudoHeader.Length);
        Buffer.BlockCopy(tcpHeader, 0, data, pseudoHeader.Length, tcpHeader.Length);


        // ----------------------- Checksum calculation -----------------------
        uint sum = 0;

        for (int i = 0; i < data.Length; i += 2)
        {
            if (i + 1 < data.Length)
            {
                sum += BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(i, 2));
            }
            else
            {
                sum += (uint)(data[i] << 8);
            }
        }

        while ((sum >> 16) != 0)
        {
            sum = (sum & 0xFFFF) + (sum >> 16);
        }

        // ----------------------- End of checksum calculation ----------------

        return (ushort)~sum; // one's complement (like in ISU :D)
    }

    private static byte[] BuildPseudoHeader(IPAddress srcIp, IPAddress dstIp, int tcpLength)
    {
        if (srcIp.AddressFamily != dstIp.AddressFamily)
        {
            // Can this even happen?
            throw new ArgumentException("Source and destination IP families must match.");
        }

        if (srcIp.AddressFamily == AddressFamily.InterNetwork)
        {
            byte[] pseudo = new byte[12];
            srcIp.GetAddressBytes().CopyTo(pseudo, 0); // source IP
            dstIp.GetAddressBytes().CopyTo(pseudo, 4); // destination IP
            pseudo[8] = 0; // reserved
            pseudo[9] = (byte)ProtocolType.Tcp; // protocol number
            BinaryPrimitives.WriteUInt16BigEndian(pseudo.AsSpan(10, 2), (ushort)tcpLength); // TCP length
            return pseudo;
        }

        if (srcIp.AddressFamily == AddressFamily.InterNetworkV6)
        {
            byte[] pseudo = new byte[40];
            srcIp.GetAddressBytes().CopyTo(pseudo, 0); // source IP
            dstIp.GetAddressBytes().CopyTo(pseudo, 16); // destination IP
            BinaryPrimitives.WriteUInt32BigEndian(pseudo.AsSpan(32, 4), (uint)tcpLength); // upper-layer packet length
            pseudo[36] = 0; // reserved
            pseudo[37] = 0; // reserved
            pseudo[38] = 0; // reserved
            pseudo[39] = (byte)ProtocolType.Tcp; // next header 
            return pseudo;
        }

        throw new NotSupportedException("Only IPv4 and IPv6 are supported.");
    }

    // Test seam for parser unit tests; keeps production parser implementation unchanged.
    internal static TcpResponseModel? ParseTcpResponseForTests(byte[] packet, AddressFamily family)
    {
        return TryParseTcpResponse(packet, family);
    }
}
