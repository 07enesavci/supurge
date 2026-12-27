using System;
using System.IO;
using System.Text;

namespace Supurge.Core
{
    public enum TrackState
    {
        /// <summary>Klasördeki hiçbir dosya git'te değil (veya proje git kullanmıyor).</summary>
        Untracked,
        /// <summary>İçinde git'e eklenmiş dosya var: elle yazılmış olabilir, silinmez.</summary>
        Tracked,
        /// <summary>Git kaydı okunamadı.</summary>
        Unknown,
    }

    /// <summary>Git kurulu olmasa da .git/index dosyasını okuyup klasörün takip edilip edilmediğini söyler.</summary>
    public static class GitIndex
    {
        public static TrackState Check(string folder)
        {
            // Klasörün kendisi bir depo (gh-pages worktree'si, alt modül): gönderilmemiş iş yalnızca burada olabilir.
            if (Disk.AttributesOf(folder + "\\.git") != null) return TrackState.Tracked;
            try
            {
                for (var root = Path.GetDirectoryName(folder); !string.IsNullOrEmpty(root); root = Path.GetDirectoryName(root))
                {
                    var git = Path.Combine(root, ".git");
                    var isFolder = Directory.Exists(LongPath.Of(git));
                    if (!isFolder && !File.Exists(LongPath.Of(git))) continue;
                    if (!isFolder)
                    {
                        // Worktree ve alt modülde .git bir dosyadır: "gitdir: yol"
                        var line = File.ReadAllText(LongPath.Of(git)).Trim();
                        if (!line.StartsWith("gitdir:", StringComparison.Ordinal)) return TrackState.Unknown;
                        git = Path.GetFullPath(Path.Combine(root, line.Substring(7).Trim().Replace('/', '\\')));
                    }
                    var index = Path.Combine(git, "index");
                    if (!File.Exists(LongPath.Of(index))) return Directory.Exists(LongPath.Of(git)) ? TrackState.Untracked : TrackState.Unknown;
                    var relative = folder.Substring(root.TrimEnd('\\').Length + 1).Replace('\\', '/') + "/";
                    return Search(File.ReadAllBytes(LongPath.Of(index)), relative);
                }
                return TrackState.Untracked;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
            {
                return TrackState.Unknown;
            }
        }

        /// <param name="prefix">"app/build/" biçiminde, depo köküne göre.</param>
        public static TrackState Search(byte[] data, string prefix)
        {
            try
            {
                if (data.Length < 32 || Encoding.ASCII.GetString(data, 0, 4) != "DIRC") return TrackState.Unknown;
                int version = Int32At(data, 4), count = Int32At(data, 8), at = 12;
                if (version < 2 || version > 4 || count < 0) return TrackState.Unknown;
                var name = new byte[0];
                for (var i = 0; i < count; i++)
                {
                    var start = at;
                    var flags = data[at + 60] << 8 | data[at + 61];
                    at += 62;
                    if (version >= 3 && (flags & 0x4000) != 0) at += 2;
                    if (version == 4)
                    {
                        // Ad, öncekinin sonundan kaç bayt atılacağı ve eklenecek parça olarak yazılır.
                        int strip = data[at] & 0x7F;
                        while ((data[at++] & 0x80) != 0) strip = ((strip + 1) << 7) | (data[at] & 0x7F);
                        var end = Array.IndexOf(data, (byte)0, at);
                        var keep = name.Length - strip;
                        if (keep < 0 || end < 0) return TrackState.Unknown;
                        var next = new byte[keep + end - at];
                        Buffer.BlockCopy(name, 0, next, 0, keep);
                        Buffer.BlockCopy(data, at, next, keep, end - at);
                        name = next;
                        at = end + 1;
                    }
                    else
                    {
                        var end = Array.IndexOf(data, (byte)0, at);
                        if (end < 0) return TrackState.Unknown;
                        name = new byte[end - at];
                        Buffer.BlockCopy(data, at, name, 0, name.Length);
                        at = start + ((end - start + 8) & ~7);
                    }
                    if (name.Length == 0) return TrackState.Unknown;
                    // Alt modül, klasör adıyla ve sonunda "/" olmadan yazılır.
                    if ((Encoding.UTF8.GetString(name) + "/").StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return TrackState.Tracked;
                }
                // "link": kayıtların bir bölümü başka dosyada. "sdir": klasörler tek satıra toplanmış.
                while (at + 8 <= data.Length - 20)
                {
                    var tag = Encoding.ASCII.GetString(data, at, 4);
                    if (tag == "link" || tag == "sdir") return TrackState.Unknown;
                    var size = Int32At(data, at + 4);
                    if (size < 0) return TrackState.Unknown;
                    at = checked(at + 8 + size);
                }
                return at == data.Length - 20 ? TrackState.Untracked : TrackState.Unknown;
            }
            catch (Exception e) when (e is IndexOutOfRangeException || e is ArgumentException || e is OverflowException)
            {
                return TrackState.Unknown;
            }
        }

        private static int Int32At(byte[] d, int i) => d[i] << 24 | d[i + 1] << 16 | d[i + 2] << 8 | d[i + 3];
    }
}
