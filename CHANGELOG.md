# Changelog
## Implemented
- Core scanner application (ipk-L4-scan) in C#.
- TCP SYN scanning with stealth behavior.
- UDP scanning utilizing ICMP unreachable messages for state detection.
- Asynchronous scanning for performance improvement.
- Full IPv4 and IPv6 support for target addresses.
- Automated unit and integration tests.
## Known Limitations
- Root privileges (sudo) are required due to the use of raw sockets for SYN scanning and UDP response monitoring.
- UDP scan reliability depends on the target system not rate-limiting ICMP responses.
- If the UDP port does not respond with ICMP unreachable messages, it will be incorrectly marked as open.
- For UDP loopback only IPv4 scanning is supported, IPv6 is not supported to avoid duplicate results, that can differ.