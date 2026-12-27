using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace NetPilot;

internal interface INetwork
{
    List<Link> Read();
    Task<Probe[]> Measure(List<Link> links, bool enabled, string target, CancellationToken token);
}

internal sealed class WindowsNetwork : INetwork
{
    public List<Link> Read() => Enumerate(true);

    static List<Link> Enumerate(bool includeCounters)
    {
        var links = new List<Link>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                (!nic.Supports(NetworkInterfaceComponent.IPv4) && !nic.Supports(NetworkInterfaceComponent.IPv6))) continue;
            var props = nic.GetIPProperties();
            var addresses = props.UnicastAddresses.Select(a => a.Address).OrderBy(a => a.ToString()).ToArray();
            var sources = addresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork)
                .Select(a => BitConverter.ToUInt32(a.GetAddressBytes())).ToArray();
            int index = sources.Length == 0 ? 0 : props.GetIPv4Properties()?.Index ?? 0;
            Counters? bytes = null;
            try
            {
                if (includeCounters)
                {
                    var stats = nic.GetIPStatistics();
                    bytes = new(stats.BytesReceived, stats.BytesSent);
                }
            }
            catch (NetworkInformationException) { }
            links.Add(new(nic.Id, nic.Name, nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211
                ? "Wi-Fi" : nic.NetworkInterfaceType.ToString(), nic.OperationalStatus == OperationalStatus.Up,
                string.Join(", ", addresses.Select(x => x.ToString())),
                string.Join(", ", props.GatewayAddresses.Select(x => x.Address)), index, sources, bytes));
        }
        return links;
    }

    static bool Strong(List<Link> links) => links.Where(l => l.Up && l.Index != 0)
        .All(l => Native.Strong(l.Index));

    public async Task<Probe[]> Measure(List<Link> links, bool enabled, string target, CancellationToken token)
    {
        uint destination = BitConverter.ToUInt32(IPAddress.Parse(target).GetAddressBytes());
        bool safe = enabled && Strong(links);
        var results = new Probe[links.Count];
        var paths = new Native.Path?[links.Count];
        await Parallel.ForEachAsync(Enumerable.Range(0, links.Count),
            new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = token }, (i, _) =>
        {
            var link = links[i];
            var path = paths[i] = Native.Select(link, links, destination, out var failure);
            results[i] = !link.Up ? new(Reach.Down) :
                !enabled ? new(Reach.Disabled, Route: path?.ToString() ?? "") :
                !safe || link.Index == 0 ? new(Reach.Unverified) :
                path == null ? new(failure) : Native.Echo(path);
            return ValueTask.CompletedTask;
        });
        if (results.Any(x => x.Status is Reach.Online or Reach.Timeout))
        {
            var after = Enumerate(false);
            bool stillSafe = Strong(after);
            for (int i = 0; i < results.Length; i++)
            {
                if (results[i].Status is not (Reach.Online or Reach.Timeout)) continue;
                var current = after.Find(l => l.Id == links[i].Id);
                if (!stillSafe || current == null || current.Index != links[i].Index ||
                    Native.Select(current, after, destination, out _) != paths[i]) results[i] = new(Reach.Unverified);
            }
        }
        return results;
    }
}

// Windows SDK netioapi.h, x64. Only fields used here are projected.
// Reserve extra trailing space for output-only rows.
internal static class Native
{
    [StructLayout(LayoutKind.Explicit, Size = 28)]
    struct Address
    {
        [FieldOffset(0)] public ushort Family;
        [FieldOffset(4)] public uint Ip;
    }
    [StructLayout(LayoutKind.Explicit, Size = 128)]
    struct ForwardRow
    {
        [FieldOffset(0)] public ulong Luid;
        [FieldOffset(8)] public int Index;
        [FieldOffset(44)] public Address Next;
    }
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    struct InterfaceRow
    {
        [FieldOffset(0)] public ushort Family;
        [FieldOffset(16)] public int Index;
        [FieldOffset(42)] public byte WeakHostSend;
    }

    [DllImport("iphlpapi.dll")]
    static extern int GetIpInterfaceEntry(ref InterfaceRow row);
    [DllImport("iphlpapi.dll")]
    static extern int GetBestRoute2(nint luid, int index, nint source, in Address destination,
        uint options, out ForwardRow row, out Address best);
    [DllImport("iphlpapi.dll")]
    static extern nint IcmpCreateFile();
    [DllImport("iphlpapi.dll")]
    static extern bool IcmpCloseHandle(nint handle);
    [DllImport("iphlpapi.dll", SetLastError = true)]
    static extern uint IcmpSendEcho2Ex(nint handle, nint evt, nint apc, nint context, uint source,
        uint destination, byte[] request, ushort length, nint options, [Out] byte[] reply, uint size, uint timeout);

    internal record Path(ulong Luid, uint Source, uint Next, uint Target)
    {
        public override string ToString() => $"{new IPAddress(Source)} → " +
            (Next == 0 ? "" : $"{new IPAddress(Next)} → ") + new IPAddress(Target);
    }

    internal static bool Strong(int index)
    {
        var row = new InterfaceRow { Family = 2, Index = index };
        return GetIpInterfaceEntry(ref row) == 0 && row.WeakHostSend == 0;
    }

    internal static Path? Select(Link link, List<Link> links, uint destination, out Reach failure)
    {
        failure = Reach.Unverified;
        if (!link.Up || link.Index == 0) return null;
        if (links.Any(l => l.Sources.Contains(destination))) return null;
        var dest = new Address { Family = 2, Ip = destination };
        int result = GetBestRoute2(0, link.Index, 0, in dest, 0, out var row, out var best);
        if (result is 1168 or 1231) failure = Reach.NoRoute;
        if (result != 0 || best.Family != 2 || !OwnsSource(link, links, row.Index, best.Ip)) return null;
        return new(row.Luid, best.Ip, row.Next.Ip, destination);
    }

    internal static bool OwnsSource(Link link, List<Link> links, int routeIndex, uint ip) =>
        routeIndex == link.Index && ip != 0 && link.Sources.Contains(ip) &&
        !links.Any(l => l.Up && l.Id != link.Id && l.Sources.Contains(ip));

    internal static Probe Echo(Path path)
    {
        var handle = IcmpCreateFile();
        if (handle == -1 || handle == 0) return new(Reach.Unverified);
        try
        {
            var reply = new byte[512];
            var count = IcmpSendEcho2Ex(handle, 0, 0, 0, path.Source, path.Target, new byte[16], 16,
                0, reply, (uint)reply.Length, 800);
            int status = count == 0 ? Marshal.GetLastWin32Error() : BitConverter.ToInt32(reply, 4);
            if (status == 11010) return new(Reach.Timeout, Route: path.ToString());
            if (count > 0 && status == 0 && BitConverter.ToUInt32(reply) == path.Target)
                return new(Reach.Online, BitConverter.ToUInt32(reply, 8), path.ToString());
            return new(Reach.Unverified, Route: path.ToString());
        }
        finally { IcmpCloseHandle(handle); }
    }
}
