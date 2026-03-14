// using System.Net;
// using SharpPcap;
// using SharpPcap.LibPcap;
// using IPK1_Omega.Utils;
//
// namespace IPK1_Omega.IO;
//
// public class DeviceManager (int timeout)
// {
//
//     private void tmp(string interfaceName, IPAddress[] hosts)
//     {
//         
//         var device = GetDevice(interfaceName);
//         OpenDevice(device);
//         
//         // Source IP address needs to be on the same family as the host
//         foreach (var host in hosts) {
//             
//             // Find the IP on YOUR interface that matches the target's family
//             var sourceIp = device.Addresses
//                 .Select(a => a.Addr?.ipAddress)
//                 .FirstOrDefault(ip => ip?.AddressFamily == host.AddressFamily);
//
//             if (sourceIp == null) continue; // Interface doesn't support this protocol 
//
//             // Now you have a pair: (sourceIp, target)
//             // You will use these to build your headers.
//         }
//
//     }
//     
//     
//     private void OpenDevice(LibPcapLiveDevice device)
//     {
//         try
//         {
//             device.Open(DeviceModes.Promiscuous, timeout);
//         }
//         catch (Exception ex)
//         {
//             ErrorHandler.ExitWithError($"Failed to open interface '{device.Name}': {ex.Message}");
//         }
//         
//     }
//     
//     private LibPcapLiveDevice GetDevice(string interfaceName)
//     {
//         if (string.IsNullOrWhiteSpace(interfaceName))
//         {
//             throw new ArgumentNullException(nameof(interfaceName), "Interface cannot be null or empty.");
//         }
//
//         var devices = LibPcapLiveDeviceList.Instance;
//         
//         var device = devices.FirstOrDefault(d => d.Name == interfaceName);
//
//         if (device == null)
//         {
//             ErrorHandler.ExitWithError($"Interface '{interfaceName}' not found.");
//         }
//
//         return device;
//     }
//     
//
// }