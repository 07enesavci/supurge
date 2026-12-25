using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Supurge.Core
{
    public sealed class JunkFolder
    {
        public JunkFolder(string path, JunkKind kind, FolderSize size, DateTime projectUsed, TrackState git)
        {
            Path = path; Kind = kind; Size = size; ProjectUsed = projectUsed; Git = git;
        }
        public string Path { get; }
        public JunkKind Kind { get; }
        public FolderSize Size { get; }
        /// <summary>Projedeki kaynak dosyaların en son değiştiği an (UTC).</summary>
        public DateTime ProjectUsed { get; }
        public TrackState Git { get; }
        public string Name => System.IO.Path.GetFileName(Path);
        public string Project => System.IO.Path.GetDirectoryName(Path)!;
        /// <summary>Yarıda kalmış bir silmeden artan klasör.</summary>
        public bool IsLeftover => Name.StartsWith(Cleaner.TrashPrefix, StringComparison.Ordinal);
    }

    public sealed class ScanResult
    {
        public List<JunkFolder> Found { get; } = new List<JunkFolder>();
        /// <summary>İçinde git'e eklenmiş dosya olduğu için listelenmeyenler.</summary>
        public int KeptBecauseTracked;
        public int Unreadable;
    }

    public sealed class Scanner
    {
        /// <summary>Bundan küçükler listeyi doldurur, yer kazandırmaz.</summary>
        public const long SmallestBytes = 1024 * 1024;

        private static readonly HashSet<string> NeverEnter = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "$Recycle.Bin", "System Volume Information", "Windows", "Program Files", "Program Files (x86)", "ProgramData", "AppData", "Recovery", "PerfLogs",
        };

        private int _visited;
        public int Visited => _visited;

        /// <returns>Taranması anlamsız veya tehlikeli kökler için açıklama; uygunsa null.</returns>
        public static string? Refuse(string root)
        {
            string full;
            try { full = Path.GetFullPath(root).TrimEnd('\\') + "\\"; }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is IOException) { return "Bu klasör yolu geçerli değil."; }
            if (!Directory.Exists(full)) return "Bu klasör bulunamadı.";
            foreach (var special in new[]
            {
                Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData,
            })
            {
                var path = Environment.GetFolderPath(special);
                if (path.Length > 0 && full.StartsWith(path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                    return "Burada kurulu programların dosyaları var. Projelerinin olduğu klasörü seç.";
            }
            return null;
        }

        public ScanResult Scan(string root, CancellationToken cancel)
        {
            var refusal = Refuse(root);
            if (refusal != null) throw new ArgumentException(refusal);
            var result = new ScanResult();
            var candidates = new List<(string Path, JunkKind Kind, FolderView Parent)>();
            Walk(Path.GetFullPath(root).TrimEnd('\\'), candidates, result, cancel);

            var gate = new object();
            Parallel.ForEach(candidates, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Math.Min(6, Environment.ProcessorCount)), CancellationToken = cancel }, c =>
            {
                var git = GitIndex.Check(c.Path);
                if (git == TrackState.Tracked) { Interlocked.Increment(ref result.KeptBecauseTracked); return; }
                var size = Disk.Measure(c.Path, cancel);
                if (size.Bytes < SmallestBytes) return;
                var folder = new JunkFolder(c.Path, c.Kind, size, LastUsed(c.Parent.Path, cancel), git);
                lock (gate) result.Found.Add(folder);
            });
            result.Found.Sort((a, b) => b.Size.Bytes != a.Size.Bytes ? b.Size.Bytes.CompareTo(a.Size.Bytes) : string.CompareOrdinal(a.Path, b.Path));
            return result;
        }

        private void Walk(string start, List<(string, JunkKind, FolderView)> candidates, ScanResult result, CancellationToken cancel)
        {
            var pending = new Stack<string>();
            pending.Push(start);
            while (pending.Count > 0)
            {
                cancel.ThrowIfCancellationRequested();
                var path = pending.Pop();
                _visited++;
                var entries = Disk.List(path.EndsWith(":", StringComparison.Ordinal) ? path + "\\" : path, out var readable);
                if (!readable) { result.Unreadable++; continue; }
                var view = new FolderView(path, entries.Where(e => !e.IsFolder).Select(e => e.Name), entries.Where(e => e.IsFolder).Select(e => e.Name));
                if (IsInstalledApp(view)) continue;
                foreach (var entry in entries.Where(e => e.IsFolder && !e.IsLink))
                {
                    var kind = entry.Name.StartsWith(Cleaner.TrashPrefix, StringComparison.Ordinal) ? Cleaner.Leftover : JunkKind.Match(view, entry.Name);
                    if (kind != null) candidates.Add((path + "\\" + entry.Name, kind, view));
                    // Noktalı klasörler araçlara aittir: .vscode, .android… İçlerindeki node_modules silinirse eklentiler bozulur.
                    else if (entry.Name[0] != '.' && entry.Name != "node_modules" && !NeverEnter.Contains(entry.Name)) pending.Push(path + "\\" + entry.Name);
                }
            }
        }

        /// <summary>
        /// Electron programları package.json ve node_modules ile birlikte dağıtılır ama proje değildir;
        /// silinirse program açılmaz.
        /// </summary>
        public static bool IsInstalledApp(FolderView folder)
        {
            if (folder.HasFile("app.asar", "electron.asar", "default_app.asar")) return true;
            var name = Path.GetFileName(folder.Path);
            var parent = Path.GetFileName(Path.GetDirectoryName(folder.Path) ?? "");
            return name.Equals("app", StringComparison.OrdinalIgnoreCase) && parent.Equals("resources", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Kaynak dosyalardaki son değişiklik. Üretilen klasörler sayılmaz: derlemek, projede çalışmak değildir.</summary>
        public static DateTime LastUsed(string project, CancellationToken cancel)
        {
            var latest = DateTime.MinValue;
            var budget = 4000; // dev projelerde beklememek için
            var pending = new Queue<string>();
            pending.Enqueue(project);
            while (pending.Count > 0 && budget > 0)
            {
                cancel.ThrowIfCancellationRequested();
                var path = pending.Dequeue();
                var entries = Disk.List(path, out _);
                var view = new FolderView(path, entries.Where(e => !e.IsFolder).Select(e => e.Name), entries.Where(e => e.IsFolder).Select(e => e.Name));
                foreach (var entry in entries)
                {
                    budget--;
                    if (!entry.IsFolder) { if (entry.Modified > latest) latest = entry.Modified; }
                    else if (!entry.IsLink && entry.Name[0] != '.' && entry.Name != "node_modules" && JunkKind.Match(view, entry.Name) == null)
                        pending.Enqueue(path + "\\" + entry.Name);
                }
            }
            return latest;
        }
    }
}
