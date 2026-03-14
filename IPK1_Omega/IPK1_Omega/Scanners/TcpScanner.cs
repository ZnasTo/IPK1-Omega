using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using IPK1_Omega.Models;
using IPK1_Omega.Utils.Enums;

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
    private const int ReceiveTimeoutMs = 700;
    private const int MaxRetries = 1;

    private readonly Random _random = new();
    
    #endregion
    

    public async Task ScanAsync(CancellationToken cancellationToken = default)
    {
        ushort[] targetPorts = ExpandPortSpecifications(args.TcpPorts).ToArray();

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

            var probes = new Dictionary<ushort, ProbeInfoModel>();

            foreach (var targetPort in targetPorts)
            {
                ushort sourcePort = GetUniqueSourcePort(probes);
                var probe = new ProbeInfoModel(targetAddress, targetPort, sourcePort);
                probes[sourcePort] = probe;
                await SendSynAsync(tcpRawSocket, probe, cancellationToken);
            }

            for (int attempt = 0; attempt <= MaxRetries && HasPendingProbes(probes); attempt++)
            {
                await ReceiveResponsesAsync(tcpRawSocket, probes, cancellationToken);

                if (attempt >= MaxRetries)
                {
                    break;
                }

                foreach (var probe in probes.Values)
                {
                    if (probe.State == PortState.Pending)
                    {
                        await SendSynAsync(tcpRawSocket, probe, cancellationToken);
                    }
                }
            }

            foreach (var probe in probes.Values)
            {
                if (probe.State == PortState.Pending)
                {
                    probe.State = PortState.Filtered;
                }

                Console.WriteLine($"{targetAddress} {probe.TargetPort}/tcp {probe.State.ToString().ToLowerInvariant()}");
            }
        }
    }

    public byte[] CreateSynPacket(IPAddress srcIp, IPAddress dstIp, ushort srcPort, ushort dstPort)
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

    private static bool HasPendingProbes(Dictionary<ushort, ProbeInfoModel> probes)
    {
        return probes.Values.Any(p => p.State == PortState.Pending);
    }

    private async Task ReceiveResponsesAsync(Socket tcpRawSocket, Dictionary<ushort, ProbeInfoModel> probes, CancellationToken cancellationToken)
    {
        var buffer = new byte[ReceiveBufferSize];

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(ReceiveTimeoutMs);

        while (!timeoutCts.IsCancellationRequested)
        {
            try
            {
                int received = await tcpRawSocket.ReceiveAsync(buffer, SocketFlags.None, timeoutCts.Token);
                if (received <= 0)
                {
                    continue;
                }

                if (!TryParseTcpResponse(buffer.AsSpan(0, received), sourceAddress.AddressFamily, out var srcPort, out var dstPort, out var flags))
                {
                    continue;
                }

                if (!probes.TryGetValue(dstPort, out var probe))
                {
                    continue;
                }

                if (srcPort != probe.TargetPort || probe.State != PortState.Pending)
                {
                    continue;
                }

                bool synAck = (flags & 0x12) == 0x12;
                bool rst = (flags & 0x04) == 0x04;

                if (synAck)
                {
                    probe.State = PortState.Open;
                }
                else if (rst)
                {
                    probe.State = PortState.Closed;
                }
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

    private static bool TryParseTcpResponse(ReadOnlySpan<byte> packet, AddressFamily family, out ushort srcPort, out ushort dstPort, out byte flags)
    {
        srcPort = 0;
        dstPort = 0;
        flags = 0;

        int tcpOffset;

        if (family == AddressFamily.InterNetwork)
        {
            if (packet.Length < 20)
            {
                return false;
            }

            int ipHeaderLength = (packet[0] & 0x0F) * 4;
            if (packet.Length < ipHeaderLength + TcpHeaderLength)
            {
                return false;
            }

            tcpOffset = ipHeaderLength;
        }
        else if (family == AddressFamily.InterNetworkV6)
        {
            if (packet.Length < 40 + TcpHeaderLength)
            {
                return false;
            }

            tcpOffset = 40;
        }
        else
        {
            return false;
        }

        srcPort = BinaryPrimitives.ReadUInt16BigEndian(packet.Slice(tcpOffset, 2));
        dstPort = BinaryPrimitives.ReadUInt16BigEndian(packet.Slice(tcpOffset + 2, 2));
        flags = packet[tcpOffset + 13];

        return true;
    }

    private ushort GetUniqueSourcePort(Dictionary<ushort, ProbeInfoModel> probes)
    {
        ushort candidate;
        do
        {
            candidate = GetUserAvailablePort();
        } while (probes.ContainsKey(candidate));

        return candidate;
    }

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

    private static IEnumerable<ushort> ExpandPortSpecifications(IEnumerable<string> portSpecifications)
    {
        foreach (var specification in portSpecifications)
        {
            if (string.IsNullOrWhiteSpace(specification))
            {
                continue;
            }

            if (specification.Contains('-'))
            {
                string[] parts = specification.Split('-', 2, StringSplitOptions.TrimEntries);
                if (parts.Length != 2 ||
                    !ushort.TryParse(parts[0], out ushort start) ||
                    !ushort.TryParse(parts[1], out ushort end) ||
                    start > end)
                {
                    throw new ArgumentException($"Invalid TCP port range '{specification}'.");
                }

                for (ushort port = start; port <= end; port++)
                {
                    yield return port;
                    if (port == ushort.MaxValue)
                    {
                        break;
                    }
                }

                continue;
            }

            if (!ushort.TryParse(specification, out ushort singlePort))
            {
                throw new ArgumentException($"Invalid TCP port '{specification}'.");
            }

            yield return singlePort;
        }
    }

}