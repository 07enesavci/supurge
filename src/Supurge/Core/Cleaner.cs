using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Supurge.Core
{
    public enum CleanOutcome
    {
        Deleted,
        Recycled,
        /// <summary>Bir program klasörü kullanıyor; hiçbir şey silinmedi.</summary>
        InUse,
        /// <summary>Taramadan sonra değişti veya kalktı; dokunulmadı.</summary>
        Changed,
        /// <summary>Bazı dosyalar silinemedi.</summary>
        Partial,
        /// <summary>Kutuya sığmadı veya vazgeçildi; klasör yerinde duruyor.</summary>
        NotRecycled,
    }

    public static class Cleaner
    {
        public const string TrashPrefix = ".supurge-siliniyor-";

        /// <summary>Yarıda kalan silmeden artan klasör de listede çıkar ve temizlenebilir.</summary>
        internal static readonly JunkKind Leftover = JunkKind.ForLeftover();

        /// <summary>Tarama ile silme arasında dakikalar geçebilir. Klasörün hâlâ aynı şey olduğunu yeniden doğrular.</summary>
        public static bool StillSafe(JunkFolder folder)
        {
            var attributes = Disk.AttributesOf(folder.Path);
            if (attributes == null || (attributes & FileAttributes.Directory) == 0 || (attributes & FileAttributes.ReparsePoint) != 0) return false;
            if (folder.IsLeftover) return true;
            var entries = Disk.List(folder.Project, out var readable);
            if (!readable) return false;
            var view = new FolderView(folder.Project, entries.Where(e => !e.IsFolder).Select(e => e.Name), entries.Where(e => e.IsFolder).Select(e => e.Name));
            if (JunkKind.Match(view, folder.Name) != folder.Kind || Scanner.IsInstalledApp(view)) return false;
            return GitIndex.Check(folder.Path) != TrackState.Tracked;
        }

        public static CleanOutcome Clean(JunkFolder folder, bool recycle, IntPtr owner = default)
        {
            if (!StillSafe(folder)) return CleanOutcome.Changed;

            // Önce yeniden adlandır. İçinde açık dosya varsa Windows buna izin vermez
            // ve klasör yarım silinmiş kalmak yerine hiç bozulmadan durur.
            var trash = Path.Combine(folder.Project, TrashPrefix + Guid.NewGuid().ToString("N").Substring(0, 8));
            for (var attempt = 0; ; attempt++)
            {
                try { Disk.Rename(folder.Path, trash); break; }
                catch (Win32Exception) when (attempt < 4) { Thread.Sleep(60 << attempt); }
                catch (Win32Exception) { return CleanOutcome.InUse; }
            }

            if (!recycle) return Disk.DeleteTree(trash) == 0 ? CleanOutcome.Deleted : CleanOutcome.Partial;

            // Kutuda ve "Geri yükle"de asıl ad görünsün diye adı geri ver.
            try { Disk.Rename(trash, folder.Path); }
            catch (Win32Exception) { return CleanOutcome.Partial; }
            RecycleBin.Send(folder.Path, owner);
            return Disk.AttributesOf(folder.Path) == null ? CleanOutcome.Recycled : CleanOutcome.NotRecycled;
        }
    }

    public static class RecycleBin
    {
        /// <summary>Kutuya sığmayacak klasörde Windows, kalıcı silmeden önce kendisi sorar.</summary>
        public static bool Send(string path, IntPtr owner)
        {
            var operation = new ShFileOp
            {
                Hwnd = owner,
                Func = 3,
                From = path + "\0\0",
                Flags = 0x40 | 0x10 | 0x4 | 0x4000, // ALLOWUNDO | NOCONFIRMATION | SILENT | WANTNUKEWARNING
            };
            return SHFileOperationW(ref operation) == 0 && !operation.Aborted;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ShFileOp
        {
            public IntPtr Hwnd; public uint Func; public string From; public string? To; public ushort Flags;
            [MarshalAs(UnmanagedType.Bool)] public bool Aborted;
            public IntPtr Names; public string? Title;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHFileOperationW(ref ShFileOp op);
    }
}
