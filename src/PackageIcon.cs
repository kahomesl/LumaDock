using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;

namespace LumaDock
{
    internal static class PackageIcon
    {
        [DllImport("kernel32", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern int GetPackagesByPackageFamily(string family, ref uint count, [Out] IntPtr[] names,
            ref uint chars, [Out] char[] buffer);
        [DllImport("kernel32", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern int GetPackagePathByFullName(string name, ref uint chars, StringBuilder path);

        // Some secondary app entries omit the installation path. Resolve only their family.
        internal static string InstallPath(string family)
        {
            uint count = 0, length = 0;
            if (GetPackagesByPackageFamily(family, ref count, null, ref length, null) != 122) return "";
            var names = new IntPtr[count];
            var buffer = new char[length];
            if (GetPackagesByPackageFamily(family, ref count, names, ref length, buffer) != 0) return "";
            foreach (var part in new string(buffer).Split('\0'))
            {
                if (part.Length == 0) continue;
                var path = new StringBuilder(1024);
                uint chars = (uint)path.Capacity;
                if (GetPackagePathByFullName(part, ref chars, path) == 0 &&
                    File.Exists(Path.Combine(path.ToString(), "AppxManifest.xml"))) return path.ToString();
            }
            return "";
        }

        public static BitmapSource Get(string appId)
        {
            if (String.IsNullOrEmpty(appId)) return null;
            int split = appId.IndexOf('!');
            if (split < 1) return null;
            try
            {
                string folder = Pin.PackageFolder(appId);
                if (String.IsNullOrEmpty(folder) || !Path.IsPathRooted(folder) || folder.StartsWith(@"\\")) return null;
                string root = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
                var manifest = new XmlDocument { XmlResolver = null };
                using (var file = File.OpenRead(Path.Combine(root, "AppxManifest.xml")))
                using (var xml = XmlReader.Create(file, new XmlReaderSettings { XmlResolver = null, DtdProcessing = DtdProcessing.Prohibit }))
                    manifest.Load(xml);
                foreach (XmlElement app in manifest.SelectNodes("//*[local-name()='Applications']/*[local-name()='Application']"))
                {
                    if (!String.Equals(app.GetAttribute("Id"), appId.Substring(split + 1), StringComparison.OrdinalIgnoreCase)) continue;
                    var visual = app.SelectSingleNode("*[local-name()='VisualElements']") as XmlElement;
                    if (visual == null) break;
                    foreach (string name in new[] { "Square44x44Logo", "Square150x150Logo", "SmallLogo", "Logo" })
                    {
                        string relative = visual.GetAttribute(name);
                        if (String.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative)) continue;
                        string path = Path.GetFullPath(Path.Combine(root, relative));
                        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                        string dir = Path.GetDirectoryName(path);
                        if (!Directory.Exists(dir)) continue;
                        string prefix = Path.GetFileNameWithoutExtension(path) + ".";
                        foreach (string variant in Directory.EnumerateFiles(dir, prefix + "*")
                            .Where(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase)).OrderByDescending(Rank))
                        {
                            var icon = ReadIcon(variant);
                            if (icon != null) return icon;
                        }
                    }
                }
            }
            catch (Exception) { }
            return null;
        }

        static int Rank(string path)
        {
            string name = Path.GetFileName(path).ToLowerInvariant();
            var size = Regex.Match(name, @"(targetsize|scale)-(\d+)");
            int pixels = size.Success ? int.Parse(size.Groups[2].Value) : 44;
            if (size.Groups[1].Value == "scale") pixels = pixels * 44 / 100;
            int score = Math.Min(256, pixels) * 10;
            if (name.Contains("contrast-")) score -= 5000;
            if (name.Contains("unplated")) score += name.Contains("lightunplated") ? 2 : 1;
            return score;
        }

        static BitmapSource ReadIcon(string path)
        {
            var image = new BitmapImage();
            using (var stream = File.OpenRead(path))
            {
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = 144;
                image.StreamSource = stream;
                image.EndInit();
            }
            var bitmap = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            int w = bitmap.PixelWidth, h = bitmap.PixelHeight;
            var pixels = Icons.Pixels(w,h);
            bitmap.CopyPixels(pixels, w * 4, 0);
            int left = w, top = h, right = -1, bottom = -1, visible = 0, ink = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = 4 * (y * w + x);
                    if (pixels[i + 3] < 26) continue;
                    visible++;
                    if (pixels[i] < 225 || pixels[i+1] < 225 || pixels[i+2] < 225) ink++;
                    left = Math.Min(left, x); right = Math.Max(right, x);
                    top = Math.Min(top, y); bottom = Math.Max(bottom, y);
                }
            if (ink <= visible / 100) return null;
            var source = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4);
            var icon = new CroppedBitmap(source, new Int32Rect(left, top, right - left + 1, bottom - top + 1));
            icon.Freeze();
            return icon;
        }
    }
}
