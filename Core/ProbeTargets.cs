using System.Net;
using System.Net.Sockets;

namespace NetPilot;

public static class ProbeTargets
{
    public const string Primary = "1.1.1.1";

    // Accept only canonical dotted IPv4 literals. No DNS requests or legacy numeric forms.
    public static bool IsValidSecondary(string value)
    {
        if (!IPAddress.TryParse(value, out var address) || address.AddressFamily != AddressFamily.InterNetwork ||
            address.ToString() != value || value == Primary) return false;
        var bytes = address.GetAddressBytes();
        return bytes[0] is > 0 and < 224 and not 127 && !(bytes[0] == 169 && bytes[1] == 254);
    }
}
