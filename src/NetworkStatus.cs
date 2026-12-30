using System;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;

namespace LumaDock
{
    internal sealed class NetworkStatus
    {
        // The framework proxy follows system settings and owns change
        // notifications. Share those watchers, not the HTTP connections.
        static readonly object proxyLock=new object();
        static IWebProxy proxy;
        internal static IWebProxy SystemProxy {
            get {
                lock(proxyLock){
                    if(proxy==null){
                        var system=WebRequest.GetSystemWebProxy();
                        system.Credentials=null;
                        proxy=system;
                    }
                    return proxy;
                }
            }
        }
        internal readonly string Address,Country;
        NetworkStatus(string address,string country) { Address=address;Country=country; }

        [DllImport("iphlpapi.dll")]
        static extern uint GetBestInterfaceEx(byte[] destination,out int index);

        // A local route-table query for documentation addresses sends no packets.
        static int Route(string destination)
        {
            var endpoint=new IPEndPoint(IPAddress.Parse(destination),0).Serialize();
            var bytes=new byte[endpoint.Size];
            for(int i=0;i<bytes.Length;i++)bytes[i]=endpoint[i];
            int index;
            return GetBestInterfaceEx(bytes,out index)==0?index:-1;
        }

        static readonly string[] Virtual={"virtual","vethernet","hyper-v","vmware","vmnet","wintun","wireguard",
            "clash","mihomo","sing-box","singbox","tunnel","tap-","vpn","tailscale","zerotier","loopback","虚拟","虛擬"};
        internal static string LocalAddress()
        {
            int route4=Route("192.0.2.1"),route6=Route("2001:db8::1"),best=-1;
            string result=null;
            foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()) {
                if(nic.OperationalStatus!=OperationalStatus.Up || nic.NetworkInterfaceType==NetworkInterfaceType.Loopback ||
                   nic.NetworkInterfaceType==NetworkInterfaceType.Tunnel || nic.NetworkInterfaceType==NetworkInterfaceType.Ppp)continue;
                string name=(nic.Name+" "+nic.Description).ToLowerInvariant();
                if(name.StartsWith("tun") || Array.Exists(Virtual,name.Contains))continue;
                try {
                    var props=nic.GetIPProperties();
                    foreach(var entry in props.UnicastAddresses) {
                        var ip=entry.Address;
                        if(entry.DuplicateAddressDetectionState!=DuplicateAddressDetectionState.Preferred || !Usable(ip))continue;
                        bool v4=ip.AddressFamily==AddressFamily.InterNetwork;
                        bool primary=v4?props.GetIPv4Properties().Index==route4:props.GetIPv6Properties().Index==route6;
                        int score=(v4?4:0)+(primary?2:0);
                        foreach(var gateway in props.GatewayAddresses)
                            if(gateway.Address.AddressFamily==ip.AddressFamily) {score++;break;}
                        if(score>best) {best=score;result=ip.ToString();}
                    }
                } catch(NetworkInformationException) { } // The interface may have gone away.
            }
            return result;
        }

        static bool Usable(IPAddress ip)
        {
            if(ip.IsIPv4MappedToIPv6)ip=ip.MapToIPv4();
            if(IPAddress.IsLoopback(ip))return false;
            if(ip.AddressFamily==AddressFamily.InterNetworkV6)
                return !ip.Equals(IPAddress.IPv6Any) && !ip.IsIPv6LinkLocal && !ip.IsIPv6Multicast;
            byte[] b=ip.GetAddressBytes();
            return b[0]>0 && b[0]<224 && !(b[0]==169 && b[1]==254);
        }

        internal static NetworkStatus Parse(string trace)
        {
            if(String.IsNullOrEmpty(trace) || trace.Length>4096)throw new InvalidDataException();
            string raw=null,loc=null;
            foreach(var part in trace.Split('\n')) {
                string line=part.TrimEnd('\r');
                if(line.StartsWith("ip=",StringComparison.Ordinal)) {
                    if(raw!=null)throw new InvalidDataException();
                    raw=line.Substring(3);
                } else if(line.StartsWith("loc=",StringComparison.Ordinal)) {
                    if(loc!=null)throw new InvalidDataException();
                    loc=line.Substring(4).ToUpperInvariant();
                }
            }
            IPAddress ip;
            if(String.IsNullOrEmpty(raw) || raw.Length>45 || !IPAddress.TryParse(raw,out ip) || !Usable(ip))
                throw new InvalidDataException();
            foreach(char c in raw)if(c!=':' && c!='.' && !Uri.IsHexDigit(c))throw new InvalidDataException();
            // TryParse also accepts legacy forms such as a single decimal number.
            if(ip.AddressFamily==AddressFamily.InterNetwork && raw!=ip.ToString())throw new InvalidDataException();
            if(ip.AddressFamily==AddressFamily.InterNetworkV6 && raw.Contains(".") &&
                raw.Substring(raw.LastIndexOf(':')+1)!=ip.MapToIPv4().ToString())throw new InvalidDataException();
            if(loc==null || loc.Length!=2 || loc[0]<'A' || loc[0]>'Z' || loc[1]<'A' || loc[1]>'Z' ||
               loc=="XX" || loc=="ZZ")loc=null;
            return new NetworkStatus(ip.ToString(),loc);
        }

        internal static NetworkStatus Lookup()
        {
            if(ServicePointManager.SecurityProtocol!=SecurityProtocolType.SystemDefault)
                ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            var request=WebRequest.CreateHttp("https://www.cloudflare.com/cdn-cgi/trace");
            // A pooled CONNECT tunnel can still point at the previous node.
            request.ConnectionGroupName="LumaDock.Exit";
            request.KeepAlive=false;
            request.AllowAutoRedirect=false;
            request.CachePolicy=new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
            request.Timeout=5000;request.ReadWriteTimeout=3000;
            request.UseDefaultCredentials=false;
            request.Proxy=SystemProxy;
            try {
                using(var response=(HttpWebResponse)request.GetResponse()) {
                    if(response.StatusCode!=HttpStatusCode.OK || response.ContentLength>4096)throw new InvalidDataException();
                    using(var stream=response.GetResponseStream()) {
                        var data=new byte[4097];
                        int n,total=0;
                        while((n=stream.Read(data,total,data.Length-total))>0)
                            if((total+=n)>4096)throw new InvalidDataException();
                        return Parse(Encoding.ASCII.GetString(data,0,total));
                    }
                }
            } catch(WebException ex) {if(ex.Response!=null)ex.Response.Close();throw;}
        }
    }
}
