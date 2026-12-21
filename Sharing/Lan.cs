using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Makaretu.Dns;

namespace MidiaViewer;

internal record Lan(IPAddress Address, IPAddress Mask, string Adapter)
{
    public static Lan? Home()
    {
        using var query = new ManagementObjectSearcher(@"root\StandardCimv2",
            "SELECT InterfaceIndex FROM MSFT_NetConnectionProfile WHERE NetworkCategory=1");
        using var profiles = query.Get();
        var indices = profiles.Cast<ManagementObject>().Select(p => Convert.ToInt32(p["InterfaceIndex"])).ToHashSet();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up ||
                nic.NetworkInterfaceType is not (NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)) continue;
            var props = nic.GetIPProperties();
            if (!indices.Contains(props.GetIPv4Properties()?.Index ?? -1)) continue;
            foreach (var u in props.UnicastAddresses)
            {
                if (u.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                byte[] a = u.Address.GetAddressBytes();
                if (a[0] == 10 || a[0] == 192 && a[1] == 168 || a[0] == 172 && a[1] is >=16 and <=31)
                    return new(u.Address, u.IPv4Mask, nic.Id);
            }
        }
        return null;
    }

    public bool Contains(IPAddress? peer)
    {
        if (peer?.AddressFamily != AddressFamily.InterNetwork) return false;
        var host = Address.GetAddressBytes();
        var mask = Mask.GetAddressBytes();
        var bytes = peer.GetAddressBytes();
        for (int i = 0; i < 4; i++)
            if (((host[i] ^ bytes[i]) & mask[i]) != 0) return false;
        return true;
    }
}

internal sealed class Beacon : IDisposable
{
    readonly MulticastService dns;
    readonly ServiceDiscovery discovery;

    public Beacon(Lan lan, ushort port)
    {
        dns = new(all => all.Where(n => n.Id == lan.Adapter));
        discovery = new(dns);
        try
        {
            dns.Start();
            var profile = new ServiceProfile("MidiaViewer-" + Environment.MachineName, "_midiaviewer._tcp", port, [lan.Address]);
            discovery.Advertise(profile);
            discovery.Announce(profile);
        }
        catch { Dispose(); throw; }
    }

    public void Dispose()
    {
        try { discovery.Unadvertise(); }
        finally { discovery.Dispose(); dns.Dispose(); }
    }
}
