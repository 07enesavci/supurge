using System;
using System.IO;
using System.Linq;
using System.Threading;
using Supurge.Core;
using Xunit;

namespace Supurge.Tests
{
    public sealed class ScannerTests : IDisposable
    {
        private readonly Sandbox _box = new Sandbox();
        private const long Big = Sandbox.Big;

        [Fact]
        public void Bilinen_proje_klasorlerini_bulur()
        {
            _box.NodeProject("web");
            _box.Write("web/.next/cache/a", Big);
            _box.Write("android/build.gradle.kts"); _box.Write("android/.gradle/x", Big); _box.Write("android/build/x", Big);
            _box.Write("net/App.csproj"); _box.Write("net/bin/x", Big); _box.Write("net/obj/x", Big);
            _box.Write("rust/Cargo.toml"); _box.Write("rust/target/x", Big);
            _box.Write("py/requirements.txt"); _box.Write("py/.venv/pyvenv.cfg"); _box.Write("py/.venv/lib/x", Big);
            _box.Write("cpp/CMakeLists.txt"); _box.Write("cpp/build/CMakeCache.txt", Big);
            _box.Write("oyun/project.godot"); _box.Write("oyun/.godot/x", Big);
            Assert.Equal(new[]
            {
                @"android\.gradle", @"android\build", @"cpp\build", @"net\bin", @"net\obj", @"oyun\.godot",
                @"py\.venv", @"rust\target", @"web\.next", @"web\node_modules",
            }, _box.FoundNames());
        }

        [Theory]
        [InlineData("belgeler/build/tez.docx", null)]                       // proje dosyası yok
        [InlineData("x/node_modules/a.js", null)]
        [InlineData("x/bin/arac.exe", null)]
        [InlineData("x/target/y", "x/notlar.txt")]
        [InlineData("x/build/y", "x/CMakeLists.txt")]                       // CMakeCache.txt yok: elle yapılmış
        [InlineData("x/venv/y", "x/requirements.txt")]                      // pyvenv.cfg yok: ortam değil
        [InlineData("x/Library/y", "x/Assets/a.png")]                       // ProjectSettings yok
        [InlineData(".vscode/eklenti/node_modules/a.js", ".vscode/eklenti/package.json")]
        [InlineData(".gradle/build/y", ".gradle/build.gradle")]
        [InlineData("prog/resources/app/node_modules/a.js", "prog/resources/app/package.json")]
        [InlineData("AppData/x/node_modules/a.js", "AppData/x/package.json")]
        public void Baska_isi_olan_klasorlere_dokunmaz(string file, string? marker)
        {
            _box.Write(file, Big);
            if (marker != null) _box.Write(marker);
            Assert.Empty(_box.FoundNames());
        }

        [Fact]
        public void Ic_ice_node_modules_tek_satirdir()
        {
            _box.NodeProject("web");
            _box.Write("web/node_modules/lib/package.json"); _box.Write("web/node_modules/lib/node_modules/b/x", Big);
            Assert.Equal(new[] { @"web\node_modules" }, _box.FoundNames());
        }

        [Fact]
        public void Kucuk_klasor_listelenmez() { _box.Write("a/package.json"); _box.Write("a/dist/x", 1000); Assert.Empty(_box.FoundNames()); }

        [Fact]
        public void Baglantilarin_icine_girmez()
        {
            var real = _box.NodeProject("gercek");
            Directory.CreateDirectory(_box.At("baska"));
            Sandbox.Junction(_box.At("baska/kopya"), _box.At("gercek"));
            _box.Write("web/package.json");
            Sandbox.Junction(_box.At("web/node_modules"), real);
            Assert.Equal(new[] { @"gercek\node_modules" }, _box.FoundNames());
        }

        [Fact]
        public void Baglantidaki_dosyalar_boyuta_katilmaz()
        {
            _box.NodeProject("web");
            _box.Write("depo/buyuk", 50 * Big);
            Sandbox.Junction(_box.At("web/node_modules/paket"), _box.At("depo"));
            Assert.Equal(Big, _box.Scan().Found.Single().Size.Bytes);
        }

        [Fact]
        public void Icindeki_apk_not_edilir()
        {
            _box.Write("app/build.gradle"); _box.Write("app/build/outputs/apk/release/oyunum.apk", Big);
            Assert.Equal("oyunum.apk", _box.Scan().Found.Single().Size.Keepsake);
        }

        [Theory]
        [InlineData("net/bin/Debug/uygulama.db", "uygulama.db")]
        [InlineData("net/bin/Debug/kayit.SQLITE3", "kayit.SQLITE3")]
        [InlineData("net/bin/Debug/imza.pfx", "imza.pfx")]
        [InlineData("net/bin/kopya/.git/HEAD", "git deposu")]
        [InlineData("net/bin/_deps/kitap-src/.git/HEAD", null)] // CMake'in kendi indirdiği kopya
        [InlineData("net/bin/Thumbs.db", null)]
        [InlineData("net/bin/template/debug.keystore", null)]
        [InlineData("net/bin/yayin.keystore", "yayin.keystore")]
        public void Icindeki_veritabani_ve_depo_not_edilir(string file, string? note)
        {
            _box.Write("net/App.csproj"); _box.Write("net/bin/x", Big); _box.Write(file);
            Assert.Equal(note, _box.Scan().Found.Single().Size.Keepsake);
        }

        [Fact]
        public void Composer_paketleri_bulunur()
        {
            _box.Write("php/composer.json"); _box.Write("php/vendor/autoload.php"); _box.Write("php/vendor/x", Big);
            _box.Write("elle/composer.json"); _box.Write("elle/vendor/x", Big); // autoload.php yok: composer kurmamış
            Assert.Equal(new[] { @"php\vendor" }, _box.FoundNames());
        }

        [Fact]
        public void Yas_kaynak_dosyalardan_hesaplanir_derlemeden_degil()
        {
            _box.NodeProject("web");
            var old = new DateTime(2024, 3, 1, 12, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(_box.At("web/package.json"), old.AddDays(-9));
            File.SetLastWriteTimeUtc(_box.At("web/src/index.js"), old);
            Assert.Equal(old, _box.Scan().Found.Single().ProjectUsed);
        }

        [Fact]
        public void Cok_uzun_yollar_olculur()
        {
            _box.Write("web/package.json");
            var deep = "web/node_modules/" + string.Join("/", Enumerable.Repeat("cok-uzun-bir-paket-klasoru-adi", 14)) + "/x.js";
            _box.Write(deep, Big);
            Assert.True(_box.At(deep).Length > 400);
            Assert.Equal(Big, _box.Scan().Found.Single().Size.Bytes);
        }

        [Fact]
        public void Tarama_durdurulabilir()
        {
            _box.NodeProject("web");
            var cancel = new CancellationTokenSource();
            cancel.Cancel();
            Assert.ThrowsAny<OperationCanceledException>(() => new Scanner().Scan(_box.Substitute, cancel.Token));
        }

        [Fact]
        public void Sistem_klasorleri_reddedilir()
        {
            foreach (var special in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData })
                Assert.NotNull(Scanner.Refuse(Environment.GetFolderPath(special)));
            Assert.NotNull(Scanner.Refuse(@"C:\boyle-bir-klasor-yok"));
            Assert.NotNull(Scanner.Refuse("C:\\a|b"));
            Assert.Null(Scanner.Refuse(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        }

        public void Dispose() => _box.Dispose();
    }

    public sealed class GitTests : IDisposable
    {
        private readonly Sandbox _box = new Sandbox();

        private void Repo(int version)
        {
            _box.Write("depo/package.json"); _box.Write("depo/dist/elle-yazilan.js", Sandbox.Big); _box.Write("depo/node_modules/a.js", Sandbox.Big);
            _box.Write("depo/.gitignore"); File.WriteAllText(_box.At("depo/.gitignore"), "node_modules\n");
            _box.Git("depo", "init -q");
            _box.Git("depo", "add .");
            _box.Git("depo", "update-index --index-version " + version);
        }

        [Theory]
        [InlineData(2)] [InlineData(3)] [InlineData(4)]
        public void Gite_eklenmis_klasor_listelenmez(int version)
        {
            Repo(version);
            Assert.Equal(TrackState.Tracked, GitIndex.Check(_box.At("depo/dist")));
            Assert.Equal(TrackState.Untracked, GitIndex.Check(_box.At("depo/node_modules")));
            var result = _box.Scan();
            Assert.Equal("node_modules", result.Found.Single().Name);
            Assert.Equal(1, result.KeptBecauseTracked);
        }

        [Fact]
        public void Worktree_icinde_de_calisir()
        {
            Repo(2);
            _box.Git("depo", "commit -q -m ilk");
            _box.Git("depo", "worktree add -q ../dal");
            Assert.Equal(TrackState.Tracked, GitIndex.Check(_box.At("dal/dist")));
            Assert.Equal(TrackState.Untracked, GitIndex.Check(_box.At("dal/node_modules")));
        }

        [Fact]
        public void Kendisi_depo_olan_klasor_listelenmez()
        {
            // gh-pages worktree'si: üst depo yok sayar ama içinde gönderilmemiş iş olabilir.
            Repo(2);
            _box.Write("site/package.json"); _box.Write("site/dist/a.js", Sandbox.Big);
            File.WriteAllText(_box.Write("site/.gitignore"), "dist\n");
            _box.Git("site", "init -q"); _box.Git("site", "add .");
            _box.Git("site/dist", "init -q");
            Assert.Equal(TrackState.Tracked, GitIndex.Check(_box.At("site/dist")));
            Assert.DoesNotContain(@"site\dist", _box.FoundNames());
        }

        [Fact]
        public void Alt_modul_olan_klasor_listelenmez()
        {
            _box.Write("site/package.json"); _box.Write("site/dist/a.js", Sandbox.Big);
            _box.Git("site/dist", "init -q"); _box.Git("site/dist", "add ."); _box.Git("site/dist", "commit -q -m ilk");
            _box.Git("site", "init -q"); _box.Git("site", "add dist");
            Assert.Equal(TrackState.Tracked, GitIndex.Search(File.ReadAllBytes(_box.At("site/.git/index")), "dist/"));
        }

        [Fact]
        public void Bolunmus_dizin_bilinmiyor_sayilir()
        {
            Repo(2);
            _box.Git("depo", "update-index --split-index");
            Assert.Equal(TrackState.Unknown, GitIndex.Check(_box.At("depo/dist")));
        }

        [Fact]
        public void Yarim_dizin_asla_temiz_sayilmaz()
        {
            foreach (var version in new[] { 2, 4 })
            {
                Repo(version);
                var data = File.ReadAllBytes(_box.At("depo/.git/index"));
                for (var length = 0; length < data.Length; length++)
                    Assert.NotEqual(TrackState.Untracked, GitIndex.Search(data.Take(length).ToArray(), "dist/"));
            }
        }

        [Fact]
        public void Git_kullanmayan_proje_serbesttir() { _box.NodeProject("web"); Assert.Equal(TrackState.Untracked, GitIndex.Check(_box.At("web/node_modules"))); }

        public void Dispose() => _box.Dispose();
    }

    public class WordingTests
    {
        [Theory]
        [InlineData(@"C:\oyunlar\tetris\app", "tetris / app")] [InlineData(@"C:\oyunlar\tetris", "tetris")] [InlineData(@"C:\app", "app")] [InlineData(@"C:\", @"C:\")]
        public void Proje_adi(string folder, string name) => Assert.Equal(name, Wording.ProjectName(folder));

        [Theory]
        [InlineData(0, "0 bayt")] [InlineData(1536, "2 KB")] [InlineData(1048575, "1 MB")] [InlineData(5L << 20, "5 MB")]
        [InlineData(4509715661, "4,2 GB")] [InlineData(150L << 30, "150 GB")]
        public void Boyut(long bytes, string text) => Assert.Equal(text, Wording.Size(bytes));

        [Theory]
        [InlineData(0, "bugün")] [InlineData(1, "dün")] [InlineData(12, "12 gün önce")] [InlineData(31, "1 ay önce")] [InlineData(364, "12 ay önce")] [InlineData(800, "2 yıl önce")]
        public void Yas(int days, string text)
        {
            var now = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
            Assert.Equal(text, Wording.Age(now.AddDays(-days), now));
        }
    }
}
