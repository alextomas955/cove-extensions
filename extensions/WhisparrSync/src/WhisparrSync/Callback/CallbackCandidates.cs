using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace WhisparrSync.Callback;

/// <summary>
/// The IPv4 addresses of this machine's network interfaces that are up and not loopback.
/// </summary>
internal delegate IReadOnlyList<IPAddress> MachineAddressSource();

/// <summary>The addresses Cove offers Whisparr for itself when the user entered none.</summary>
/// <remarks>
/// First the address the default webhook URL is built on, then this machine's private addresses at
/// the port the request arrived on. A Whisparr in a container cannot reach the host name a browser
/// used, and can often reach one of these. Never offer host.docker.internal: Cove with sign-in off
/// reads a call through it as one from outside this machine and turns sign-in on.
/// </remarks>
internal static class CallbackCandidates
{
    // Each candidate is one concurrent test request to Whisparr, and a Docker host can have a
    // bridge per network.
    internal const int MaxCandidates = 16;

    internal static IReadOnlyList<string> For(
        string first, string scheme, int localPort, IEnumerable<IPAddress> machineAddresses)
    {
        var candidates = new List<string> { first };
        // A server that serves requests from memory, as a test host does, has no local port.
        if (localPort > 0)
        {
            candidates.AddRange(machineAddresses
                .Where(IsPrivateIPv4)
                .Select(address => string.Create(
                    CultureInfo.InvariantCulture, $"{scheme}://{address}:{localPort}")));
        }

        return [.. candidates.Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxCandidates)];
    }

    internal static IReadOnlyList<IPAddress> OfThisMachine()
        =>
        [
            .. NetworkInterface.GetAllNetworkInterfaces()
                .Where(network => network.OperationalStatus == OperationalStatus.Up
                    && network.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(network => network.GetIPProperties().UnicastAddresses)
                .Select(unicast => unicast.Address)
                .Where(address => address.AddressFamily == AddressFamily.InterNetwork),
        ];

    // RFC 1918: 10.0.0.0/8, 172.16.0.0/12 and 192.168.0.0/16.
    internal static bool IsPrivateIPv4(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        var bytes = address.GetAddressBytes();
        return bytes[0] == 10
            || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
            || (bytes[0] == 192 && bytes[1] == 168);
    }
}
