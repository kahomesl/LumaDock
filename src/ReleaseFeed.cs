using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace LumaDock
{
    internal sealed class ReleaseFeed
    {
        internal const string FileName="LumaDock-Win11-x64.zip";
        const string Latest="https://api.github.com/repos/kahomesl/LumaDock/releases/latest";
        const string Releases="https://github.com/kahomesl/LumaDock/releases/download/";
        const int MaxZip=16*1024*1024, MaxJson=1024*1024;
        internal readonly Version Version;
        internal readonly string Hash;
        internal readonly string Body;
        internal readonly int Size;
        readonly Uri url;

        [DataContract] sealed class Release
        {
            [DataMember(IsRequired=true)] public bool draft {get;set;}
            [DataMember(IsRequired=true)] public bool prerelease {get;set;}
            [DataMember] public string tag_name {get;set;}
            [DataMember] public string body {get;set;}
            [DataMember] public Asset[] assets {get;set;}
        }
        [DataContract] sealed class Asset
        {
            [DataMember] public string name {get;set;}
            [DataMember] public string state {get;set;}
            [DataMember] public string digest {get;set;}
            [DataMember] public string browser_download_url {get;set;}
            [DataMember] public long size {get;set;}
        }
        ReleaseFeed(Version version,string path,Asset asset,string body)
        {
            Version=version;
            url=new Uri(path);
            Body=body??"";
            Size=(int)asset.size;
            Hash=asset.digest.Substring(7).ToLowerInvariant();
        }
        internal static ReleaseFeed Check(Version current)
        {
            return Parse(Encoding.UTF8.GetString(Fetch(new Uri(Latest),0)),current);
        }
        internal static ReleaseFeed Parse(string json,Version current)
        {
            if(String.IsNullOrEmpty(json) || json.Length>MaxJson)throw new InvalidDataException();
            Release release;
            try {
                using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(json)))
                    release=(Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(stream);
            } catch(SerializationException ex){throw new InvalidDataException("Invalid release",ex);}
            Version v;
            if(release==null || release.draft || release.prerelease || release.assets==null || String.IsNullOrEmpty(release.tag_name) ||
                !System.Version.TryParse(release.tag_name.Substring(1),out v) || v.Build<0 || v.Revision>=0 ||
                release.tag_name!="v"+v || v.Major>=65535 || v.Minor>=65535 || v.Build>=65535)
                throw new InvalidDataException();
            v=new Version(v.Major,v.Minor,v.Build,0);
            if(v<=current)return null;
            string path=Releases+release.tag_name+"/"+FileName;
            Asset match=null;
            foreach(var asset in release.assets) {
                if(asset==null || asset.name!=FileName)continue;
                if(match!=null || asset.state!="uploaded" || asset.browser_download_url!=path ||
                    asset.size<=0 || asset.size>MaxZip ||
                    !Regex.IsMatch(asset.digest??"",@"\Asha256:[a-fA-F0-9]{64}\z"))
                    throw new InvalidDataException();
                match=asset;
            }
            if(match==null)throw new InvalidDataException();
            return new ReleaseFeed(v,path,match,release.body);
        }
        internal byte[] Download(Action<int> report=null)
        {
            byte[] data=Fetch(url,Size,report);
            Verify(data);
            return data;
        }
        internal void Verify(byte[] data)
        {
            using(var sha=SHA256.Create())
                if(data.Length!=Size || !String.Equals(BitConverter.ToString(sha.ComputeHash(data)).Replace("-",""),Hash,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
        }
        // The initial download URL is constructed locally. Only the asset CDN can follow it.
        internal static Uri AssetRedirect(string location)
        {
            Uri uri;
            if(!Uri.TryCreate(location,UriKind.Absolute,out uri) || uri.Scheme!=Uri.UriSchemeHttps ||
                !uri.IsDefaultPort || uri.UserInfo.Length!=0 || uri.Fragment.Length!=0 ||
                (uri.Host!="release-assets.githubusercontent.com" && uri.Host!="objects.githubusercontent.com" &&
                 uri.Host!="github-releases.githubusercontent.com"))throw new InvalidDataException();
            return uri;
        }
        static byte[] Fetch(Uri uri,int size,Action<int> report=null)
        {
            // This standalone CLR build can reject SystemDefault in SslStream.
            if(ServicePointManager.SecurityProtocol!=SecurityProtocolType.SystemDefault)
                ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            int budget=size==0?12000:45000;
            var clock=Stopwatch.StartNew();
            for(int redirects=0;;redirects++) {
                int remaining=budget-(int)clock.ElapsedMilliseconds;
                if(remaining<=0)throw new WebException("Timeout",WebExceptionStatus.Timeout);
                var request=WebRequest.CreateHttp(uri);
                request.AllowAutoRedirect=false;
                request.UserAgent="LumaDock";
                request.Accept=size==0?"application/vnd.github+json":"application/octet-stream";
                request.Timeout=remaining;
                request.ReadWriteTimeout=Math.Min(remaining,10000);
                HttpWebResponse response;
                try {response=(HttpWebResponse)request.GetResponse();}
                catch(WebException e){if(e.Response!=null)e.Response.Close();throw;}
                using(response) {
                    int code=(int)response.StatusCode;
                    if(size>0 && redirects<3 && (code==301 || code==302 || code==303 || code==307 || code==308)) {
                        uri=AssetRedirect(response.Headers["Location"]);
                        continue;
                    }
                    int limit=size==0?MaxJson:size;
                    if(code!=200 || response.ContentLength>limit)throw new InvalidDataException();
                    using(var input=response.GetResponseStream())
                    using(var output=new MemoryStream(size)) {
                        var buf=new byte[16384];
                        int n;
                        while((n=input.Read(buf,0,buf.Length))>0) {
                            if(clock.ElapsedMilliseconds>budget)throw new WebException("Timeout",WebExceptionStatus.Timeout);
                            if(output.Length+n>limit)throw new InvalidDataException();
                            output.Write(buf,0,n);
                            if(report!=null) {
                                try { report((int)output.Length); }
                                catch(Exception) { report=null; } // Display failure must not interrupt verification.
                            }
                        }
                        if(size==0)return output.ToArray();
                        if(output.Length!=size)throw new InvalidDataException();
                        return output.GetBuffer();
                    }
                }
            }
        }
    }
}
