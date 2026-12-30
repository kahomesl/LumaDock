using System;

namespace LumaDock
{
    // Compile with src\ReleaseNotes.cs. Uses only synthetic release text.
    internal static class ReleaseNotesTests
    {
        static int checks;
        static void Require(bool ok,string scenario)
        {
            if(!ok)throw new Exception(scenario);
            checks++;
        }
        static void Check(string body,string expected,string language="en-US")
        {
            var actual=ReleaseNotes.Read(body,language);
            Require(actual==expected,"Expected "+expected+"; got "+actual);
        }
        static void Main()
        {
            const string simple="## 简体中文\r\n- **更新说明**\r\n- 下载进度\r\n[指南](https://example.org) · [旧版](https://example.org/old)\r\n";
            const string trad="## 繁體中文\n* 下載進度\n";
            const string english="## English\n### Changes\n1. **New** dialog\n2) Read [release notes](guide.md) here.\n";
            string all="Shared heading\n"+simple+trad+english+"\n---\nSHA-256\n```text\n"+new string('d',64)+"\n```";
            Check(all,"• 更新说明\n• 下载进度","zh-CN");
            Check(all,"• 下載進度","zh-TW");
            Check(all,"• 下載進度","zh-HK");
            Check(all,"Changes\n• New dialog\n• Read release notes here.");
            Check(all,"Changes\n• New dialog\n• Read release notes here.","de-DE");
            Check(simple+english,"• 更新说明\n• 下载进度","zh-TW");
            Check(english+"---\n"+trad,"• 下載進度","zh-CN");
            Check("## 简体中文\n"+english,"Changes\n• New dialog\n• Read release notes here.","zh-CN");
            Check(simple,"• 更新说明\n• 下载进度");
            Check(null,"");
            Check(" \n\t \r","");
            Check("# Notes\n\nUpdated `Dock.exe`","Notes\nUpdated Dock.exe");
            Check("- Safe <b>text</b> &amp; details <img src='https://example.org/a.png'>","• Safe text & details");
            Check("- ![screen](https://example.org/demo.png)\n[Guide](https://example.org)\n<img src='remote'>","");
            Check("A\n```\n## English\nunwanted\n```\nB","A\nB");
            Check("**SHA-256** · `app.zip`\n"+new string('a',64),"");
            Check("- Downloads check SHA-256 digests.","• Downloads check SHA-256 digests.");
            Check("## zh-Hant\n+ 清單\n## zh-Hans\n+ 列表","• 清單","zh-TW");
            Check("## English\nOnly text\n---\nWindows x64 · [Guide](doc.md)","Only text");
            Require(ReleaseNotes.Read(new string('[',100000),"en-US").Length<=2050,"long unbalanced markup");
            Require(ReleaseNotes.Read(String.Concat(System.Linq.Enumerable.Repeat("a\n",40000)),"en-US").Split('\n').Length<=128,"bounded multiline response");
            Check(new string('a',2047)+"\uD83D\uDE00",new string('a',2047)+"…");
            Console.WriteLine(checks+" offline release note checks passed");
        }
    }
}
