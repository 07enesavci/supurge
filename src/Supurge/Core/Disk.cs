using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Supurge.Core
{
    public readonly struct DiskEntry
    {
        public DiskEntry(string name, FileAttributes attributes, long size, DateTime modified)
        {
            Name = name; Attributes = attributes; Size = size; Modified = modified;
        }
        public string Name { get; }
        public FileAttributes Attributes { get; }
        public long Size { get; }
        public DateTime Modified { get; }
        public bool IsFolder => (Attributes & FileAttributes.Directory) != 0;
        /// <summary>Kısayol klasör (junction, symlink) veya buluttaki dosya. İçine asla girilmez.</summary>
        public bool IsLink => (Attributes & FileAttributes.ReparsePoint) != 0;
    }

    public readonly struct FolderSize
    {
        public FolderSize(long bytes, long files, string? keepsake) { Bytes = bytes; Files = files; Keepsake = keepsake; }
        public long Bytes { get; }
        public long Files { get; }
        /// <summary>İçinde bulunan, saklanmak istenebilecek ilk çıktı (ör. APK).</summary>
        public string? Keepsake { get; }
    }

    public static class Disk
    {
        private static readonly string[] Keepsakes = { ".apk", ".aab", ".ipa", ".msi", ".msix", ".jks", ".keystore", ".pfx", ".db", ".sqlite", ".sqlite3", ".mdf" };
        public const string Repository = "git deposu";

        /// <summary>Açılamayan klasör boş döner; tarama durmaz.</summary>
        public static List<DiskEntry> List(string folder, out bool readable)
        {
            var result = new List<DiskEntry>();
            using var handle = FindFirstFileExW(LongPath.Of(folder.TrimEnd('\\')) + @"\*", 1, out var data, 0, IntPtr.Zero, 2);
            readable = !handle.IsInvalid;
            if (!readable) return result;
            do
            {
                if (data.Name == "." || data.Name == "..") continue;
                var size = ((long)data.SizeHigh << 32) | data.SizeLow;
                var ticks = ((long)data.WriteHigh << 32) | data.WriteLow;
                result.Add(new DiskEntry(data.Name, (FileAttributes)data.Attributes, size,
                    ticks > 0 && ticks < 2650467743999999999 ? DateTime.FromFileTimeUtc(ticks) : DateTime.MinValue));
            } while (FindNextFileW(handle, out data));
            return result;
        }

        public static FolderSize Measure(string folder, CancellationToken cancel)
        {
            long bytes = 0, files = 0;
            string? keepsake = null;
            var pending = new Stack<string>();
            pending.Push(folder);
            while (pending.Count > 0)
            {
                cancel.ThrowIfCancellationRequested();
                var current = pending.Pop();
                foreach (var entry in List(current, out _))
                {
                    // CMake'in "_deps" klasörüne kendi indirdiği depolar yeniden iner.
                    if (keepsake == null && entry.Name == ".git" && current.IndexOf(@"\_deps\", StringComparison.OrdinalIgnoreCase) < 0) keepsake = Repository;
                    if (entry.IsFolder) { if (!entry.IsLink) pending.Push(current + "\\" + entry.Name); continue; }
                    files++;
                    bytes += entry.Size;
                    if (keepsake == null && IsKeepsake(entry.Name))
                        keepsake = entry.Name;
                }
            }
            return new FolderSize(bytes, files, keepsake);
        }

        /// <remarks>debug.keystore her React Native paketinde gelen, herkeste aynı deneme anahtarıdır.</remarks>
        private static bool IsKeepsake(string name) =>
            Array.Exists(Keepsakes, k => name.EndsWith(k, StringComparison.OrdinalIgnoreCase)) &&
            !name.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase) && !name.Equals("debug.keystore", StringComparison.OrdinalIgnoreCase);

        public static FileAttributes? AttributesOf(string path)
        {
            var value = GetFileAttributesW(LongPath.Of(path));
            return value == uint.MaxValue ? (FileAttributes?)null : (FileAttributes)value;
        }

        public static void Rename(string from, string to)
        {
            if (!MoveFileExW(LongPath.Of(from), LongPath.Of(to), 0)) throw new Win32Exception();
        }

        /// <summary>Klasörü siler. Bağlantıların kendisini siler, gösterdikleri yere dokunmaz.</summary>
        /// <returns>Silinemeyen dosya ve klasör sayısı.</returns>
        public static int DeleteTree(string folder)
        {
            var failed = 0;
            foreach (var entry in List(folder, out _))
            {
                var path = folder + "\\" + entry.Name;
                if (entry.IsFolder && !entry.IsLink) { failed += DeleteTree(path); continue; }
                failed += Delete(path, entry.Attributes) ? 0 : 1;
            }
            return failed + (Delete(folder, FileAttributes.Directory) ? 0 : 1);
        }

        private static bool Delete(string path, FileAttributes attributes)
        {
            var full = LongPath.Of(path);
            if ((attributes & FileAttributes.ReadOnly) != 0) SetFileAttributesW(full, 0x80);
            // Virüs tarayıcısı dosyayı kısa süre açık tutabilir; birkaç kez dene.
            for (var attempt = 0; ; attempt++)
            {
                if ((attributes & FileAttributes.Directory) != 0 ? RemoveDirectoryW(full) : DeleteFileW(full)) return true;
                var error = Marshal.GetLastWin32Error();
                if (error == 2 || error == 3) return true;
                if (error == 5) SetFileAttributesW(full, 0x80);
                if (error == 145 && AnyLeft(path) || attempt == 4) return false;
                Thread.Sleep(20 << attempt);
            }
        }

        private static bool AnyLeft(string folder) => List(folder, out _).Count > 0;

        private sealed class FindHandle : SafeHandleZeroOrMinusOneIsInvalid
        {
            private FindHandle() : base(true) { }
            protected override bool ReleaseHandle() => FindClose(handle);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct FindData
        {
            public uint Attributes, CreateLow, CreateHigh, AccessLow, AccessHigh, WriteLow, WriteHigh, SizeHigh, SizeLow, Reserved0, Reserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Short;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern FindHandle FindFirstFileExW(string name, int level, out FindData data, int search, IntPtr filter, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool FindNextFileW(FindHandle handle, out FindData data);
        [DllImport("kernel32.dll")] private static extern bool FindClose(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool DeleteFileW(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool RemoveDirectoryW(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool SetFileAttributesW(string path, uint attributes);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern uint GetFileAttributesW(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool MoveFileExW(string from, string to, uint flags);
    }
}
