using System;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Chum.Net
{
    static class LanAddress
    {
        /// <summary>Discovery asks these ports, and a host whose first choice is taken uses the next one.</summary>
        public const int PortsToTry = 5;

        /// <summary>This machine's address as others on the local network see it, or null.</summary>
        public static string Own()
        {
            try
            {
                // Aiming a UDP socket somewhere sends nothing, but makes the system pick the network it would use.
                using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                s.Connect(IPAddress.Parse("192.0.2.1"), 9);
                if (s.LocalEndPoint is IPEndPoint here && !IPAddress.IsLoopback(here.Address) && !here.Address.Equals(IPAddress.Any)) return here.Address.ToString();
            }
            catch (SocketException) { /* a network without a way out: look at the interfaces instead */ }
            try
            {
                foreach (var card in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (card.OperationalStatus != OperationalStatus.Up || card.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var a in card.GetIPProperties().UnicastAddresses)
                        if (a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address)) return a.Address.ToString();
                }
            }
            catch (Exception) { /* not every device lets an app list its interfaces */ }
            return null;
        }

        /// <summary>Splits "host", "1.2.3.4:5000", "[::1]:5000" and bare IPv6. False when nothing sensible is left.</summary>
        public static bool Split(string text, ref int port, out string host)
        {
            host = (text ?? "").Trim();
            int colon = host.LastIndexOf(':');
            bool bracketed = host.StartsWith("[", StringComparison.Ordinal);
            if (colon >= 0 && (bracketed ? host.IndexOf(']') == colon - 1 : host.IndexOf(':') == colon))
            {
                if (!int.TryParse(host.Substring(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out port)) return false;
                host = host.Substring(0, colon);
            }
            host = host.Trim('[', ']', ' ');
            return host.Length > 0 && host.Length < 254 && port > 0 && port < 65536;
        }
    }
}
