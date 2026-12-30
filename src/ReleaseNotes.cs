using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace LumaDock
{
    // Render plain text only. No web view, image requests or executable markup.
    internal static class ReleaseNotes
    {
        static readonly Regex Links=new Regex(@"\[([^\[\]]*)\]\([^()]*\)");
        static readonly Regex Images=new Regex(@"!\[[^\[\]]*\]\([^)]*\)");
        static readonly Regex Hidden=new Regex(@"<[^<>]*>|https?://\S+|(?<![a-f0-9])[a-f0-9]{64}(?![a-f0-9])",RegexOptions.IgnoreCase);
        static readonly Regex Bullet=new Regex(@"^(?:[-*+•]|\d+[.)])\s+");

        static string Limit(string text,int length)
        {
            if(text.Length<=length)return text;
            return text.Substring(0,Char.IsHighSurrogate(text[length-1])?length-1:length)+"…";
        }

        static int Locale(string text)
        {
            switch((text??"").Trim(' ','#','*','\t').Replace('_','-').ToLowerInvariant()) {
                case "简体中文":case "简体":case "中文":case "zh-cn":case "zh-hans":
                case "simplified chinese":return 1;
                case "繁體中文":case "繁体中文":case "繁體":case "zh-tw":case "zh-hk":
                case "zh-mo":case "zh-hant":case "traditional chinese":return 2;
                case "english":case "en":case "en-us":case "en-gb":return 3;
                default:return 0;
            }
        }

        static string Clean(string line)
        {
            bool bullet=Bullet.IsMatch(line);
            line=Bullet.Replace(line,"").TrimStart('#','>',' ');
            line=line.Replace("**","").Replace("__","").Replace("~~","").Replace("`","");
            if(line.StartsWith("SHA-256",StringComparison.OrdinalIgnoreCase) ||
               line.StartsWith("SHA256",StringComparison.OrdinalIgnoreCase))return "";
            line=WebUtility.HtmlDecode(line);
            if(line.IndexOf('[')>=0) {
                line=Images.Replace(line,"");
                if(Links.Replace(line,"").Trim(' ','·','|','-','•','*','—').Length==0)return "";
                line=Links.Replace(line,"$1");
            }
            line=Hidden.Replace(line,"").Trim(' ','·','|','\t','*');
            return bullet && line.Length!=0?"• "+line:line;
        }

        internal static string Read(string body,string language)
        {
            if(String.IsNullOrWhiteSpace(body))return "";
            var parts=new[]{new StringBuilder(),new StringBuilder(),new StringBuilder(),new StringBuilder()};
            var rows=new int[parts.Length];
            int part=0;
            bool code=false,footer=false;
            using(var reader=new StringReader(Limit(body,65536))) {
                string line;
                while((line=reader.ReadLine())!=null) {
                    line=line.Trim();
                    if(line.Length==0)continue;
                    if(line.StartsWith("~~~") || line.StartsWith("```")){code=!code;continue;}
                    if(code)continue;
                    int locale=Locale(line);
                    if(locale!=0){part=locale;footer=false;continue;}
                    if(line=="---" || line=="***"){footer=true;continue;}
                    if(footer || rows[part]>=128 || parts[part].Length>=12000)continue;
                    line=Clean(Limit(line,2048));
                    if(line.Length==0)continue;
                    rows[part]++;
                    if(parts[part].Length>0)parts[part].Append('\n');
                    parts[part].Append(line);
                }
            }
            int preferred=Locale(language);
            if(preferred==0)preferred=3;
            foreach(int choice in new[]{preferred,1,2,3,0})
                if(parts[choice].Length>0)return parts[choice].ToString();
            return "";
        }
    }
}
