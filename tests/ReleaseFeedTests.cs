using System;
using System.IO;
using System.Text;

namespace LumaDock
{
    // Compile with src\ReleaseFeed.cs and /r:System.Runtime.Serialization.dll. No network.
    internal static class ReleaseFeedTests
    {
        static readonly Version Installed=new Version(1,0,9,0);
        const string Hash="ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
        const string Asset=@"{""name"":""LumaDock-Win11-x64.zip"",""state"":""uploaded"",""size"":3,""digest"":""sha256:"+Hash+@""",""browser_download_url"":""https://github.com/kahomesl/LumaDock/releases/download/v1.0.10/LumaDock-Win11-x64.zip""}";
        const string Json=@"{""tag_name"":""v1.0.10"",""draft"":false,""prerelease"":false,""assets"":["+Asset+"]}";
        const string Cdn="release-assets.githubusercontent.com";
        static int checks;
        static void Require(bool ok,string scenario)
        {
            if(!ok)throw new Exception(scenario);
            checks++;
        }
        static void Reject(Action test,string scenario)
        {
            try {test();} catch(InvalidDataException){checks++;return;}
            throw new Exception(scenario);
        }
        static void RejectJson(string json){Reject(()=>ReleaseFeed.Parse(json,Installed),json??"null");}
        static void Main()
        {
            var feed=ReleaseFeed.Parse(Json,Installed);
            Require(feed.Version==new Version(1,0,10,0) && feed.Hash==Hash,"newer");
            Require(ReleaseFeed.Parse(Json,feed.Version)==null,"same");
            Reject(()=>ReleaseFeed.Parse(Json.Replace("assets","invalid"),feed.Version),"missing assets");
            Require(ReleaseFeed.Parse(Json,new Version(2,0,0,0))==null,"older");
            Require(ReleaseFeed.Parse(Json.Replace(Hash,Hash.ToUpperInvariant()),Installed).Hash==Hash,"normalize");
            Require(ReleaseFeed.Parse(Json.Replace(Asset,@"{""name"":""Other""},"+Asset),Installed)!=null,"other asset");
            foreach(string tag in new[]{"1.0.10","v1.10","v1.10.0.0","V1.0.10","v01.0.10","v1.0.10-rc","v1.0.10+test","v1.0.10/other","v65536.0.0"})
                RejectJson(Json.Replace("v1.0.10",tag));
            foreach(string invalid in new string[]{null,"","null","{","not json","{}",Json.Replace("draft","noDraft"),
                Json.Replace("false","true"),Json.Replace("prerelease\":false","prerelease\":true"),
                Json.Replace(Asset,""),Json.Replace(Asset,Asset+","+Asset),Json.Replace("uploaded","starter"),
                Json.Replace(".zip",".exe"),Json.Replace("https:","http:"),Json.Replace("github.com","other.example"),
                Json.Replace("download/v1.0.10","download/v1.0.9"),Json.Replace(":3",":0"),Json.Replace(":3",":16777217"),
                Json.Replace(Hash,"abcd"),Json.Replace(Hash,new string('z',64)),Json.Replace("sha256:","md5:")})
                RejectJson(invalid);
            feed.Verify(Encoding.ASCII.GetBytes("abc"));
            Reject(()=>feed.Verify(Encoding.ASCII.GetBytes("abc1")),"wrong size");
            Reject(()=>feed.Verify(Encoding.ASCII.GetBytes("bbc")),"wrong hash");
            Require(ReleaseFeed.AssetRedirect("https://"+Cdn+"/asset?token=fixture").Host==Cdn,"CDN");
            foreach(string url in new string[]{null,"/other","http://"+Cdn,"https://user@"+Cdn,"https://"+Cdn+":8080",
                "https://"+Cdn+".example/","https://"+Cdn+"@example.org","https://example.org/"+Cdn})
                Reject(()=>ReleaseFeed.AssetRedirect(url),url);
            Console.WriteLine(checks+" offline release feed checks passed");
        }
    }
}
