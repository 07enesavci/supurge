using System;

namespace Supurge.Core
{
    /// <summary>node_modules yolları 260 karakteri kolayca aşar. "\\?\" öneki bu sınırı kaldırır.</summary>
    public static class LongPath
    {
        public static string Of(string path)
        {
            if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) return path;
            return path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path.Substring(2) : @"\\?\" + path;
        }
    }
}
