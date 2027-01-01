using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Stem.Cast
{
    public static class CastLanDiscovery
    {
        const int MaxTargets = 12;
        public static bool CaptureAllowed(bool active, double now, double heartbeat)
            => active && now >= heartbeat && now - heartbeat <= 4d;
        public static bool PrivateV4(IPAddress ip)
        {
            if (ip == null || ip.AddressFamily != AddressFamily.InterNetwork) return false;
            var b = ip.GetAddressBytes();
            return b[0] == 10 || b[0] == 192 && b[1] == 168 ||
                b[0] == 172 && b[1] >= 16 && b[1] <= 31;
        }
        public static IPAddress AndroidGateway(int littleEndian)
        {
            uint v = unchecked((uint) littleEndian);
            var ip = new IPAddress(new[]{(byte)v,(byte)(v>>8),(byte)(v>>16),(byte)(v>>24)});
            return PrivateV4(ip) ? ip : null;
        }
        public static IPAddress DirectedBroadcast(IPAddress address, IPAddress mask)
        {
            if (!PrivateV4(address) || mask == null || mask.AddressFamily != AddressFamily.InterNetwork)
                return null;
            var a = address.GetAddressBytes(); var m = mask.GetAddressBytes();
            int prefix=0; bool zero=false;
            foreach (byte octet in m)
                for (int bit=7; bit>=0; bit--)
                {
                    bool one = (octet & (1 << bit)) != 0;
                    if (one && zero) return null;
                    if (one) prefix++; else zero=true;
                }
            // No broadcast extending outside RFC1918, or point-to-point network.
            int privatePrefix = a[0] == 10 ? 8 : a[0] == 172 ? 12 : 16;
            if (prefix < privatePrefix || prefix > 30) return null;
            var b = new byte[4];
            for (int i=0;i<4;i++) b[i]=(byte)(a[i] | (255 ^ m[i]));
            return new IPAddress(b);
        }
        public static bool InSubnet(IPAddress local, IPAddress mask, IPAddress remote)
        {
            if (DirectedBroadcast(local,mask) == null || !PrivateV4(remote)) return false;
            var l=local.GetAddressBytes(); var r=remote.GetAddressBytes(); var m=mask.GetAddressBytes();
            for(int i=0;i<4;i++) if((l[i]&m[i]) != (r[i]&m[i])) return false;
            return !remote.Equals(local);
        }
        static void Add(List<IPAddress> list, IPAddress ip)
        {
            if (PrivateV4(ip) && !list.Contains(ip) && list.Count < MaxTargets-1) list.Add(ip);
        }
        public static List<IPAddress> Targets(IPAddress wifiGateway)
        {
            var list = new List<IPAddress>(MaxTargets);
            // Windows-hosted hotspot: Android DHCP gateway is the laptop.
            // A single known local endpoint, never a host scan.
            Add(list,wifiGateway);
            try
            {
                foreach(var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if(nic.OperationalStatus != OperationalStatus.Up ||
                       nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                       nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel ||
                       nic.NetworkInterfaceType == NetworkInterfaceType.Ppp) continue;
                    try
                    {
                        var props = nic.GetIPProperties();
                        foreach(var unicast in props.UnicastAddresses)
                        {
                            if (!PrivateV4(unicast.Address)) continue;
                            var mask=unicast.IPv4Mask;
                            var broadcast=DirectedBroadcast(unicast.Address,mask);
                            if(broadcast==null) continue;
                            try
                            {
                                foreach(var gateway in props.GatewayAddresses)
                                    if (InSubnet(unicast.Address, mask, gateway.Address)) Add(list,gateway.Address);
                            }
                            catch(Exception) { /* Android can disallow gateway enumeration. */ }
                            Add(list,broadcast);
                        }
                    }
                    catch(Exception) { /* Interface APIs are optional on Android. */ }
                }
            }
            catch(Exception) { /* Retain the DHCP and limited-broadcast paths. */ }
            list.Add(IPAddress.Broadcast);
            return list;
        }
    }
}
