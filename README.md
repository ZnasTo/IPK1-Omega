# IPK Project 1 - L4 Scanner (OMEGA)

## Project Overview
This project is a simple TCP and UDP layer 4 network scanner implemented in C#. It allows scanning a specified hostname or IP address (IPv4/IPv6) for open, closed, or filtered ports.

## Build and Run Instructions

### Prerequisites
- .NET 10.0 SDK
- Nix (optional, for development environment)
- Root privileges (required for raw sockets)

### Build
To build the project, run:
```bash
make
```
This will produce an executable named `ipk-L4-scan` in the root directory.

### Run
The program must be run with `sudo` because it uses raw sockets for scanning.
```bash
sudo ./ipk-L4-scan -i INTERFACE [-u PORTS] [-t PORTS] HOST [-w TIMEOUT] [-h | --help]
```
Example:
```bash
sudo ./ipk-L4-scan -i eth0 -t 22,80,443 -u 53 vutbr.com
```

To list active interfaces:
```bash
./ipk-L4-scan -i
```

## Implemented Features
- **TCP SYN Scanning**: Sends SYN packets and analyzes responses (SYN+ACK for open, RST for closed, no response for filtered).
- **UDP Scanning**: Identifies closed ports via ICMP "Destination Unreachable" messages.
- **Support for IPv4 and IPv6**: Handles both address families based on DNS resolution.

## Design Decisions
- **Raw Sockets**: Used to gain full control over packet headers and perform SYN scans.
- **Asynchronous I/O**: The scanner uses C#'s `async/await` pattern to handle multiple port probes concurrently, significantly improving performance.
- **Modular Architecture**:
  - `TcpScanner` and `UdpScanner` implement the `IScanner` interface.
  - `ProgramArgumentsModel` handles command-line argument parsing.
  - Error handling is centralized in `Utils/ErrorHandeling`.
- **Testing in a separate project**: The test suite is organized in a separate project (`IPK1_Omega.Tests`) to maintain a clean separation between production code and tests.

## Testing

### Tests description
The project includes a comprehensive test suite using xUnit.

The automated tests cover:
1. **Arguments loading** Most of the tests are targeted at the ArgumentsLoader ensuring its proper function - (Note: these tests were AI generated) 
2. **Resolver tests** - Ensure that DNS and Interface resolution works correctly.
3. **Scanner parsing** - Verify that the scanner correctly parses and handles TCP and UDP responses, including edge cases like timeouts and unexpected packet types.
4. **Scanner Integration tests** - Verify that the TCP and UDP scanners correctly identify open, closed
   - scans loopback and also external address (scanme.nmap.org) to verify real-world behavior.

### Manual Test Procedure
1. **Environment**: Linux (Debian based) with .NET 10.0.
2. **Local Scan**:
   ```bash
   sudo ./ipk-L4-scan -i lo -t 22 localhost
   ```
   *Expected*: `127.0.0.1 22 tcp closed` or `open`.
3. **External Scan**:
   ```bash
   sudo ./ipk-L4-scan -i eth0 -t 80 scanme.nmap.org
   ```
   *Expected*: `45.33.32.156 80 tcp open`.



### Automated Tests
Run tests with:
```bash
sudo make test
```
*Note: Some integration tests may fail without root privileges as they attempt to open raw sockets.*

### Test Results
- **Unit Tests**: 44/52 tests pass in non-privileged environments.
- **Integration Tests**: 8/52 tests require `sudo` to pass, as they verify raw socket behavior.

## Known Limitations
- **Root Privileges**: Program **MUST** be run as root to use raw sockets for SYN and UDP scanning.
- **Interface Selection**: Requires an active network interface to be specified. (For test it is picked automatically)
- **UDP open marking** If the UDP port does not respond with ICMP unreachable messages, it may be incorrectly marked as open (this fulfills the requirement, yet still it is a limitation).
- **Loopback testing** For UDP loopback only IPv4 scanning is supported, IPv6 is not supported to avoid duplicate results, that can differ.

## References
- [Great overall resource](http://scanme.nmap.org/)
- [RFC 793](https://tools.ietf.org/html/rfc793) 
- [Nmap documentation](https://nmap.org/book/synscan.html) 
- [MSDN Socket Programming](https://learn.microsoft.com/en-us/dotnet/framework/network-programming/socket-code-examples)

