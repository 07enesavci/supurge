using System;
using System.IO;
using System.Linq;
using System.Windows.Automation;
using Common.Tests;
using Xunit;

namespace Supurge.Tests
{
    [Trait("Category", "Desktop")]
    public sealed class DesktopTests : IDisposable
    {
        private readonly Sandbox _box = new Sandbox();
        private RunningApp? _app;
        private AutomationElement? _main;

        private AutomationElement Open(bool recycle)
        {
            var data = _box.At("veri");
            Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(data, "ayarlar.json"), "{\"Root\":\"" + _box.Substitute.Replace("\\", "\\\\") + "\",\"Recycle\":" + (recycle ? "true" : "false") + "}");
            _app = new RunningApp(new Uri(typeof(App).Assembly.CodeBase).LocalPath, "", data);
            return _main = _app.Window("Süpürge");
        }

        private string Text(string id) => _main!.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id))?.Current.Name ?? "";
        private void Press(string id) => RunningApp.Press(RunningApp.ById(_main!, id));

        private AutomationElement[] Ticks() => _main!.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox))
            .Cast<AutomationElement>().Where(e => e.Current.AutomationId != "RecycleSwitch").ToArray();

        [Fact]
        public void Tarar_secer_onaylatir_siler()
        {
            _box.NodeProject("web"); _box.NodeProject("eski");
            foreach (var f in Directory.GetFiles(_box.At("eski"), "*", SearchOption.AllDirectories)) File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddDays(-200));
            Open(false);
            Press("ScanButton");
            Wait.Until("iki satır", () => Ticks().Length == 2);
            Assert.False(RunningApp.ById(_main!, "CleanButton").Current.IsEnabled); // hiçbir şey kendiliğinden seçilmez
            Assert.Equal("2 klasör, 4 MB", Text("SummaryText"));

            Press("OldButton");
            Wait.Until("yalnız eski seçili", () => Text("SelectedText") == "1 klasör seçili, 2 MB");
            Press("CleanButton");
            Press("CancelButton");
            System.Threading.Thread.Sleep(200);
            Assert.True(Directory.Exists(_box.At("eski/node_modules")));

            Press("CleanButton");
            Press("ConfirmButton");
            Wait.Until("silindi", () => Ticks().Length == 1);
            Assert.False(Directory.Exists(_box.At("eski/node_modules")));
            Assert.True(File.Exists(_box.At("eski/src/index.js")));
            Assert.True(Directory.Exists(_box.At("web/node_modules")));
            Wait.Until("sonuç yazısı", () => Text("SummaryText") == "2 MB yer açıldı");
        }

        [Fact]
        public void Kullanimdaki_klasor_satirda_aciklanir()
        {
            _box.NodeProject("web");
            Open(false);
            Press("ScanButton");
            Wait.Until("satır", () => Ticks().Length == 1);
            RunningApp.Press(Ticks()[0]);
            using (File.Open(_box.At("web/node_modules/lib/index.js"), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Press("CleanButton"); Press("ConfirmButton");
                Wait.Until("açıklama", () => Text("SummaryText") == "Hiçbir şey silinmedi, 1 klasör kaldı", 8000);
            }
            Assert.True(File.Exists(_box.At("web/node_modules/lib/index.js")));
        }

        [Fact]
        public void Bos_klasorde_sonuc_yazar()
        {
            Open(true);
            Press("ScanButton");
            Wait.Until("tertemiz", () => Text("EmptyTitle") == "Burası tertemiz");
        }

        public void Dispose() { try { _app?.Dispose(); } finally { _box.Dispose(); } }
    }
}
