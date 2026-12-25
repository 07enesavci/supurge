using System;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Supurge.Core;
using Xunit;

namespace Supurge.Tests
{
    public sealed class CleanerTests : IDisposable
    {
        private readonly Sandbox _box = new Sandbox();

        private JunkFolder Folder(string relative)
        {
            var path = _box.At(relative);
            var project = Path.GetDirectoryName(path)!;
            var entries = Disk.List(project, out _);
            var kind = JunkKind.Match(new FolderView(project, entries.Where(e => !e.IsFolder).Select(e => e.Name), entries.Where(e => e.IsFolder).Select(e => e.Name)), Path.GetFileName(path));
            return new JunkFolder(path, kind!, Disk.Measure(path, CancellationToken.None), DateTime.UtcNow, TrackState.Untracked);
        }

        private string[] Left(string project) => Directory.GetFileSystemEntries(_box.At(project)).Select(Path.GetFileName).OrderBy(x => x).ToArray();

        [Fact]
        public void Yalniz_hedef_silinir()
        {
            _box.NodeProject("web");
            Assert.Equal(CleanOutcome.Deleted, Cleaner.Clean(Folder("web/node_modules"), false));
            Assert.Equal(new[] { "package.json", "src" }, Left("web"));
        }

        [Fact]
        public void Baglantinin_gosterdigi_yer_silinmez()
        {
            _box.NodeProject("web");
            _box.Write("degerli/tek-kopya.txt");
            Sandbox.Junction(_box.At("web/node_modules/bag"), _box.At("degerli"));
            Assert.Equal(CleanOutcome.Deleted, Cleaner.Clean(Folder("web/node_modules"), false));
            Assert.True(File.Exists(_box.At("degerli/tek-kopya.txt")));
            Assert.False(Directory.Exists(_box.At("web/node_modules")));
        }

        [Fact]
        public void Kullanimdaki_klasor_hic_bozulmaz()
        {
            _box.NodeProject("web");
            for (var i = 0; i < 20; i++) _box.Write("web/node_modules/a" + i + "/x.js");
            var folder = Folder("web/node_modules");
            using (File.Open(_box.At("web/node_modules/a10/x.js"), FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.Equal(CleanOutcome.InUse, Cleaner.Clean(folder, false));
            Assert.Equal(21, Directory.GetFiles(_box.At("web/node_modules"), "*", SearchOption.AllDirectories).Length);
            Assert.Equal(new[] { "node_modules", "package.json", "src" }, Left("web"));
            Assert.Equal(CleanOutcome.Deleted, Cleaner.Clean(folder, false));
        }

        [Fact]
        public void Salt_okunur_ve_cok_uzun_yollu_dosyalar_silinir()
        {
            _box.NodeProject("web");
            File.SetAttributes(_box.Write("web/node_modules/kilitli.js"), FileAttributes.ReadOnly | FileAttributes.Hidden);
            _box.Write("web/node_modules/" + string.Join("/", Enumerable.Repeat("cok-uzun-bir-paket-klasoru-adi", 14)) + "/x.js");
            Assert.Equal(CleanOutcome.Deleted, Cleaner.Clean(Folder("web/node_modules"), false));
            Assert.Equal(new[] { "package.json", "src" }, Left("web"));
        }

        [Fact]
        public void Taramadan_sonra_degisen_klasore_dokunulmaz()
        {
            _box.NodeProject("web");
            var folder = Folder("web/node_modules");
            File.Delete(_box.At("web/package.json"));
            Assert.Equal(CleanOutcome.Changed, Cleaner.Clean(folder, false));
            Assert.True(File.Exists(_box.At("web/node_modules/lib/index.js")));

            _box.Write("web/package.json");
            Directory.Move(_box.At("web/node_modules"), _box.At("baska"));
            Sandbox.Junction(_box.At("web/node_modules"), _box.At("baska")); // yerine bağlantı kondu
            Assert.Equal(CleanOutcome.Changed, Cleaner.Clean(folder, false));
            Assert.True(File.Exists(_box.At("baska/lib/index.js")));
        }

        [Fact]
        public void Taramadan_sonra_gite_eklenen_klasore_dokunulmaz()
        {
            _box.Write("d/package.json"); _box.Write("d/dist/a.js", Sandbox.Big);
            var folder = Folder("d/dist");
            _box.Git("d", "init -q"); _box.Git("d", "add .");
            Assert.Equal(CleanOutcome.Changed, Cleaner.Clean(folder, false));
        }

        [Fact]
        public void Yarida_kalan_silme_yeniden_bulunur_ve_biter()
        {
            _box.Write("web/package.json"); _box.Write("web/" + Cleaner.TrashPrefix + "abc/x", Sandbox.Big);
            var found = _box.Scan().Found.Single();
            Assert.True(found.IsLeftover);
            Assert.Equal(CleanOutcome.Deleted, Cleaner.Clean(found, false));
            Assert.Equal(new[] { "package.json" }, Left("web"));
        }

        [Fact]
        public void Kutuya_atilan_klasor_asil_adiyla_kutudadir()
        {
            _box.NodeProject("web");
            var folder = Folder("web/node_modules");
            var outcome = CleanOutcome.Partial;
            var thread = new Thread(() => outcome = Cleaner.Clean(folder, true));
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start(); thread.Join();
            Assert.Equal(CleanOutcome.Recycled, outcome);
            Assert.Equal(new[] { "package.json", "src" }, Left("web"));

            // Kutudaki kaydı bul, içeriği doğrula, yalnızca bu testin bıraktığını temizle.
            var bin = Path.Combine(Path.GetPathRoot(folder.Path)!, "$Recycle.Bin", WindowsIdentity.GetCurrent().User!.Value);
            var info = Directory.GetFiles(bin, "$I*").Single(f => Encoding.Unicode.GetString(File.ReadAllBytes(f)).Contains(folder.Path));
            var content = Path.Combine(bin, "$R" + Path.GetFileName(info).Substring(2));
            Assert.Equal(Sandbox.Big, new FileInfo(Path.Combine(content, "lib", "index.js")).Length);
            Assert.Equal(0, Disk.DeleteTree(content));
            File.Delete(info);
        }

        public void Dispose() => _box.Dispose();
    }
}
