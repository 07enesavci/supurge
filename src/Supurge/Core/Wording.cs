using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Supurge.Core
{
    public static class Wording
    {
        private static readonly CultureInfo Turkish = new CultureInfo("tr-TR");

        public static string Size(long bytes)
        {
            if (bytes < 1024) return bytes + " bayt";
            double value = bytes;
            var unit = 0;
            string[] units = { "bayt", "KB", "MB", "GB", "TB" };
            while (value >= 1023.5 && unit < units.Length - 1) { value /= 1024; unit++; }
            return value.ToString(unit >= 3 && value < 100 ? "0.0" : "0", Turkish) + " " + units[unit];
        }

        public static string Age(DateTime usedUtc, DateTime nowUtc)
        {
            if (usedUtc == DateTime.MinValue) return "bilinmiyor";
            var days = (nowUtc.ToLocalTime().Date - usedUtc.ToLocalTime().Date).Days;
            if (days <= 0) return "bugün";
            if (days == 1) return "dün";
            if (days < 31) return days + " gün önce";
            if (days < 365) return days / 30 + " ay önce";
            return days / 365 + " yıl önce";
        }

        private static readonly HashSet<string> Generic = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "app", "android", "ios", "web", "www", "client", "server", "frontend", "backend", "api", "ui", "src", "lib", "core", "tests", "test", "example" };

        /// <summary>Android projelerinin hepsinde modül adı "app"tir; böyle adların önüne üst klasörü yazar.</summary>
        public static string ProjectName(string folder)
        {
            var name = Path.GetFileName(folder);
            if (name.Length == 0) return folder;
            var parent = Path.GetFileName(Path.GetDirectoryName(folder) ?? "");
            return parent.Length > 0 && Generic.Contains(name) ? parent + " / " + name : name;
        }

        public static string Count(int n) => n.ToString("N0", Turkish);
    }
}
