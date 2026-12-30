using System;
using System.IO;

namespace LumaDock
{
    // Synthetic responses only. Do not query a provider or examine the host's network.
    internal static class NetworkStatusTests
    {
        static int checks;
        static void Accept(string text,string address,string country)
        {
            var result=NetworkStatus.Parse(text);
            if(result.Address!=address || result.Country!=country)throw new Exception("Unexpected address or location");
            checks++;
        }
        static void Reject(string text)
        {
            try { NetworkStatus.Parse(text); }
            catch(InvalidDataException) { checks++;return; }
            throw new Exception("Unexpectedly accepted "+text);
        }
        static void Main()
        {
            Accept("fl=123\r\nip=192.0.2.45\r\ncolo=HKG\r\nloc=JP\r\n","192.0.2.45","JP");
            Accept("loc=gb\nip=2001:0db8:0000::1\ncolo=ORD","2001:db8::1","GB");
            Accept("ip=198.51.100.221\ncolo=HK","198.51.100.221",null);
            Accept("ip=::ffff:192.0.2.1\nloc=US","::ffff:192.0.2.1","US");
            foreach(var loc in new[]{"","XX","ZZ","T1","USA","1Z","<x>"})
                Accept("ip=203.0.113.8\nloc="+loc,"203.0.113.8",null);
            foreach(var value in new[]{"","127.0.0.1","::1","::","0.0.0.0","169.254.4.1","224.1.2.3","fe80::2","ff02::1",
                 "192.0.2.256","192.0.2","192.0.02.1","0xc0000201","3221225985","192.0.2.1:8080","192.0.2.1 ",
                 "::ffff:127.0.0.1","::ffff:0.0.0.0","::ffff:192.0.02.1","2001:db8::01.0.2.1",
                 "2001:db8::1%2","[2001:db8::1]","2001:db8:::2","host.invalid","<html>"})
                Reject("ip="+value+"\nloc=SG");
            Reject(null);
            Reject("loc=US\ncolo=NYC\nnotip=192.0.2.22");
            Reject("ip=192.0.2.1\nip=192.0.2.2");
            Reject("ip=192.0.2.1\nloc=US\nloc=CA");
            Reject("ip=192.0.2.1\n"+new string('x',4096));
            Console.WriteLine(checks+" network status checks passed");
        }
    }
}
