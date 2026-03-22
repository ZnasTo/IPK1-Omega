using System.Net.NetworkInformation;
using IPK1_Omega.Models;
using IPK1_Omega.Utils;
using IPK1_Omega.Utils.ErrorHandeling;


namespace IPK1_Omega.IO
{

    public class ArgumentsLoader
    {
        private const int InterfaceColumnWidth = 16;
        private const int AddressColumnWidth = 40;

        public ProgramArgumentsModel Load(string[] args)
        {
            var arguments = new ProgramArgumentsModel();

            if (args.Length == 0)
            {
                PrintHelpMsg();
                arguments.ShowHelp = true;
                return arguments;
            }

            var argsList = args.ToList();

            if (argsList.Contains("-h") || argsList.Contains("--help"))
            {
                PrintHelpMsg();
                arguments.ShowHelp = true;
                return arguments;
            }

            // Parse all named arguments
            int i = 0;
            while (i < argsList.Count)
            {
                string arg = argsList[i];

                switch (arg)
                {
                    case "-i":
                        i = ParseInterface(argsList, i, arguments);
                        break;

                    case "-t":
                        i = ParseTcpPorts(argsList, i, arguments);
                        break;

                    case "-u":
                        i = ParseUdpPorts(argsList, i, arguments);
                        break;

                    case "-w":
                        i = ParseTimeout(argsList, i, arguments);
                        break;

                    default:
                        // If it doesn't start with -, it's the HOST parameter
                        if (!arg.StartsWith("-"))
                        {
                            arguments.Host ??= arg;
                        }
                        else
                        {
                            ErrorHandler.PrintError($"Unknown argument: {arg}");
                            PrintHelpMsg();
                            arguments.ShowHelp = true;
                            return arguments;
                        }
                        i++;
                        break;
                }
            }

            // If -i is only specified => list interfaces
            if (arguments.ListInterfaces && argsList.Count == 1)
            {
                return arguments;
            }

            if (!ValidateArguments(arguments))
            {
                arguments.ShowHelp = true;
            }

            return arguments;
        }

        private int ParseInterface(List<string> argsList, int index, ProgramArgumentsModel argumentsModel)
        {
            index++; 

            // Check if the next argument exists and is not a flag
            if (index < argsList.Count && !argsList[index].StartsWith("-"))
            {
                argumentsModel.Interface = argsList[index];
                return index + 1;
            }

            // -i without value => list interfaces
            argumentsModel.ListInterfaces = true;
            return index;
        }

        // Takes care of dynamic port specifications (e.g. "123-456")
        private static IEnumerable<ushort> ExpandPortSpecifications(IEnumerable<string> portSpecifications)
        {
            foreach (var specification in portSpecifications)
            {
                if (string.IsNullOrWhiteSpace(specification))
                {
                    continue;
                }

                ushort start = 0;
                ushort end = 0;

                if (specification.Contains('-'))
                {
                    string[] parts = specification.Split('-', 2, StringSplitOptions.TrimEntries);

                    if (parts.Length != 2 ||
                        !ushort.TryParse(parts[0], out start) ||
                        !ushort.TryParse(parts[1], out end) ||
                        start > end)
                    {
                        ErrorHandler.ExitWithError($"Invalid TCP/UDP port range '{specification}'.", ExitCode.InvalidProgramArguments);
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
                    ErrorHandler.ExitWithError($"Invalid TCP/UDP port '{specification}'.", ExitCode.InvalidProgramArguments);
                }

                // Couldn't do this in C :D
                yield return singlePort;
            }
        }

        private int ParseTcpPorts(List<string> argsList, int index, ProgramArgumentsModel argumentsModel)
        {
            index++;

            if (index >= argsList.Count || argsList[index].StartsWith("-"))
            {
                ErrorHandler.PrintError("-t requires a port specification");
                return index;
            }

            var tcpPortSpecs = argsList[index]
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
            argumentsModel.TcpPortNumbers = ExpandPortSpecifications(tcpPortSpecs).ToList();
            return index + 1;
        }

        private int ParseUdpPorts(List<string> argsList, int index, ProgramArgumentsModel argumentsModel)
        {
            index++;

            if (index >= argsList.Count || argsList[index].StartsWith("-"))
            {
                ErrorHandler.PrintError("-u requires a port specification");
                return index;
            }

            var udpPortSpecs = argsList[index]
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
            argumentsModel.UdpPortNumbers = ExpandPortSpecifications(udpPortSpecs).ToList();
            return index + 1;
        }

        private int ParseTimeout(List<string> argsList, int index, ProgramArgumentsModel argumentsModel)
        {
            index++;

            if (index >= argsList.Count || argsList[index].StartsWith("-"))
            {
                ErrorHandler.PrintError("-w requires a timeout value in milliseconds");
                return index;
            }

            if (int.TryParse(argsList[index], out int timeout) && timeout > 0)
            {
                argumentsModel.Timeout = timeout;
                return index + 1;
            }

            ErrorHandler.PrintError($"Invalid timeout value '{argsList[index]}'. Must be a positive integer (milliseconds)");
            return index + 1;
        }

        private bool ValidateArguments(ProgramArgumentsModel argumentsModel)
        {
            // If listing interfaces, no other validation needed
            if (argumentsModel.ListInterfaces)
            {
                return true;
            }

            // For scanning, require interface and host
            if (string.IsNullOrWhiteSpace(argumentsModel.Interface))
            {
                ErrorHandler.PrintError("-i INTERFACE is required");
                return false;
            }

            if (string.IsNullOrWhiteSpace(argumentsModel.Host))
            {
                ErrorHandler.PrintError("HOST parameter is required");
                return false;
            }

            // Require at least one scan type
            if (argumentsModel.TcpPortNumbers.Count == 0 &&
                argumentsModel.UdpPortNumbers.Count == 0)
            {
                ErrorHandler.PrintError("At least one of -t PORTS or -u PORTS must be specified");
                return false;
            }

            return true;
        }
        
        public void PrintHelpMsg()
        {
            const string helpMsg = """
            Usage: ipk-L4-scan -i INTERFACE [-u PORTS] [-t PORTS] HOST [-w TIMEOUT] [-h | --help]

            Options:
              -i INTERFACE      Network interface to scan through (e.g., eth0, lo)
                                If specified without a value and no other parameters,
                                lists active network interfaces
              -t PORTS          TCP port numbers to scan
                                Formats: -t 22 (single port)
                                         -t 80,443 (multiple ports)
                                         -t 1-65535 (port range)
              -u PORTS          UDP port numbers to scan
                                Same format as -t option
              HOST              Target hostname or IP address (IPv4 or IPv6)
                                Example: localhost, 127.0.0.1, www.vutbr.cz, 2001:67c:1220:809::93e5:917
              -w TIMEOUT        Timeout in milliseconds to wait for response
                                Default: 1000 (one second)
              -h, --help        Show this help message and exit
            """;

            Console.WriteLine(helpMsg);
        }
        
        public void PrintActiveInterfaces()
        {
            try
            {
                var interfaces = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(ni => ni.OperationalStatus == OperationalStatus.Up)
                    .OrderBy(ni => ni.Name)
                    .ToList();

                if (!interfaces.Any())
                {
                    Console.WriteLine("No active network interfaces found.");
                    return;
                }

                Console.WriteLine("Active network interfaces:");
                foreach (var ni in interfaces)
                {
                    var addresses = ni.GetIPProperties().UnicastAddresses
                        .Select(a => a.Address.ToString())
                        .ToList();

                    var addressList = addresses.Any() ? string.Join(", ", addresses) : "No IP addresses";
                    Console.WriteLine($"  {ni.Name,-InterfaceColumnWidth} {addressList,-AddressColumnWidth} ({ni.Description})");
                }
            }
            catch (Exception ex)
            {
                ErrorHandler.PrintError($"Error listing network interfaces: {ex.Message}");
            }
        }
        

    }
}

