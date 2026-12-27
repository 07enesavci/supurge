using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Common;
using Supurge.Core;
using Supurge.Native;

namespace Supurge
{
    public partial class MainWindow : Window
    {
        private readonly SweepSettings _settings;
        private readonly Action _save;
        private readonly ObservableCollection<Row> _rows = new ObservableCollection<Row>();
        private CancellationTokenSource? _scan;
        private bool _cleaning;
        private string _result = "";

        public MainWindow(SweepSettings settings, Action save)
        {
            _settings = settings;
            _save = save;
            InitializeComponent();
            List.ItemsSource = _rows;
            // Simge dosyasının ilk karesi 16 pikseldir; en büyüğünü al.
            EmptyIcon.Source = BitmapDecoder.Create(new Uri("pack://application:,,,/Supurge;component/Assets/app.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad)
                .Frames.OrderByDescending(f => f.PixelWidth).First();
            RecycleSwitch.IsChecked = settings.Recycle;
            if (!Directory.Exists(_settings.Root)) _settings.Root = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            ShowEmpty("Projelerin ne kadar yer tutuyor?",
                "Süpürge node_modules, build ve .gradle gibi yeniden üretilebilen klasörleri bulur. Klasörünü seç, sonra Tara'ya bas.");
            Refresh();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            Theme.Frame(this);
        }

        private void OnPick(object sender, RoutedEventArgs e)
        {
            var folder = FolderPicker.Pick(this, _settings.Root);
            if (folder != null) SetRoot(folder);
        }

        private void OnDragOver(object sender, DragEventArgs e)
        {
            e.Effects = Dropped(e) != null && !Working && !Asking ? DragDropEffects.Link : DragDropEffects.None;
            e.Handled = true;
        }

        private void OnDrop(object sender, DragEventArgs e)
        {
            var folder = Dropped(e);
            if (folder != null && !Working && !Asking) SetRoot(folder);
        }

        private static string? Dropped(DragEventArgs e) =>
            (e.Data.GetData(DataFormats.FileDrop) as string[])?.FirstOrDefault(Directory.Exists);

        private bool Working => _scan != null || _cleaning;
        private bool Asking => Confirm.Visibility == Visibility.Visible;

        private void SetRoot(string folder)
        {
            _settings.Root = folder;
            _save();
            Clear();
            _result = "";
            Refresh();
            Run(Scan);
        }

        private void OnScan(object sender, RoutedEventArgs e)
        {
            if (_scan != null) { _scan.Cancel(); return; }
            Run(Scan);
        }

        /// <summary>async void: beklenmeyen hata yutulmaz, hata kaydına düşer.</summary>
        private static async void Run(Func<Task> work) => await work();

        private async Task Scan()
        {
            if (Working) return;
            var root = _settings.Root;
            Clear();
            _result = "";
            var refusal = Scanner.Refuse(root);
            if (refusal != null) { ShowEmpty("Bu klasör taranamaz", refusal); Refresh(); return; }

            var cancel = _scan = new CancellationTokenSource();
            var scanner = new Scanner();
            var clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            clock.Tick += (_, __) => EmptyText.Text = Wording.Count(scanner.Visited) + " klasöre bakıldı";
            clock.Start();
            ShowEmpty("Taranıyor…", "");
            Refresh();
            try
            {
                var result = await Task.Run(() => scanner.Scan(root, cancel.Token));
                var biggest = result.Found.Count > 0 ? result.Found[0].Size.Bytes : 0;
                foreach (var folder in result.Found)
                {
                    var row = new Row(folder, root, biggest);
                    row.PropertyChanged += OnRowChanged;
                    _rows.Add(row);
                }
                var kept = result.KeptBecauseTracked > 0
                    ? " " + result.KeptBecauseTracked + " klasör, içinde git'e eklenmiş dosya olduğu için listeye alınmadı." : "";
                if (_rows.Count == 0) ShowEmpty("Burası tertemiz", "1 MB'tan büyük, yeniden üretilebilen klasör bulunamadı." + kept);
            }
            catch (OperationCanceledException) { ShowEmpty("Tarama durduruldu", "Yeniden başlatmak için Tara'ya bas."); }
            finally
            {
                clock.Stop();
                _scan = null;
                cancel.Dispose();
            }
            Refresh();
        }

        private void Clear()
        {
            foreach (var row in _rows) row.PropertyChanged -= OnRowChanged;
            _rows.Clear();
        }

        private void ShowEmpty(string title, string text) { EmptyTitle.Text = title; EmptyText.Text = text; }

        private void OnRowChanged(object sender, PropertyChangedEventArgs e) { if (e.PropertyName == nameof(Row.Selected)) Refresh(); }

        private List<Row> Picked => _rows.Where(r => r.Selected).ToList();

        private void Refresh()
        {
            var picked = Picked;
            var any = _rows.Count > 0;
            RootText.Text = _settings.Root;
            RootButton.IsEnabled = !Working;
            ScanButton.Content = _scan != null ? "Durdur" : "Tara";
            ScanButton.IsEnabled = !_cleaning;
            Empty.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            List.Visibility = Footer.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            Summary.Visibility = any || _result.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            OldButton.Visibility = NoneButton.Visibility = any && !_cleaning ? Visibility.Visible : Visibility.Collapsed;
            NoneButton.IsEnabled = picked.Count > 0;
            SummaryText.Text = _result.Length > 0 ? _result
                : _rows.Count + " klasör, " + Wording.Size(_rows.Sum(r => r.Folder.Size.Bytes));
            SelectedText.Text = picked.Count == 0 ? "Silinecekleri seç" : picked.Count + " klasör seçili, " + Wording.Size(picked.Sum(r => r.Folder.Size.Bytes));
            CleanButton.IsEnabled = picked.Count > 0 && !_cleaning;
            RecycleSwitch.IsEnabled = !_cleaning;
        }

        private void OnSelectOld(object sender, RoutedEventArgs e)
        {
            var limit = DateTime.UtcNow.AddDays(-30);
            foreach (var row in _rows) row.Selected = !row.NeedsLook && row.Folder.ProjectUsed != DateTime.MinValue && row.Folder.ProjectUsed < limit;
            if (Picked.Count == 0) SelectedText.Text = "30 günden eski proje yok";
        }

        private void OnSelectNone(object sender, RoutedEventArgs e) { foreach (var row in _rows) row.Selected = false; }

        private void OnRecycle(object sender, RoutedEventArgs e)
        {
            var on = RecycleSwitch.IsChecked == true;
            if (_settings.Recycle == on) return;
            _settings.Recycle = on;
            _save();
        }

        private void OnReveal(object sender, RoutedEventArgs e)
        {
            var path = ((Row)((FrameworkElement)sender).DataContext).Folder.Path;
            if (Directory.Exists(path)) Process.Start("explorer.exe", "/select,\"" + path + "\"")?.Dispose();
        }

        private void OnClean(object sender, RoutedEventArgs e)
        {
            var picked = Picked;
            if (picked.Count == 0) return;
            var size = Wording.Size(picked.Sum(r => r.Folder.Size.Bytes));
            ConfirmTitle.Text = _settings.Recycle ? picked.Count + " klasör kutuya taşınsın mı?" : picked.Count + " klasör kalıcı olarak silinsin mi?";
            ConfirmText.Text = _settings.Recycle
                ? size + " taşınacak. Fikrini değiştirirsen kutudan geri yükleyebilirsin. Yer, kutuyu boşaltınca açılır."
                : size + " hemen silinecek ve geri alınamayacak. Projeleri yeniden derleyince klasörler geri gelir.";
            ConfirmButton.Content = _settings.Recycle ? "Kutuya taşı" : "Kalıcı sil";
            Confirm.Visibility = Visibility.Visible;
            Body.IsEnabled = false;
            CancelButton.Focus(); // Enter'a basılı kalmış bir el hiçbir şey silmesin
        }

        private void CloseConfirm() { Confirm.Visibility = Visibility.Collapsed; Body.IsEnabled = true; }
        private void OnConfirmNo(object sender, RoutedEventArgs e) => CloseConfirm();
        private void OnConfirmYes(object sender, RoutedEventArgs e) { CloseConfirm(); Run(Clean); }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if (e.Key != Key.Escape || Confirm.Visibility != Visibility.Visible) return;
            e.Handled = true;
            CloseConfirm();
        }

        private async Task Clean()
        {
            var picked = Picked;
            if (picked.Count == 0 || Working) return;
            var recycle = _settings.Recycle;
            var owner = new WindowInteropHelper(this).Handle;
            long freed = 0;
            var left = 0;
            _cleaning = true;
            foreach (var row in _rows) row.Busy = true;
            for (var i = 0; i < picked.Count; i++)
            {
                var row = picked[i];
                _result = "Siliniyor: " + (i + 1) + " / " + picked.Count;
                row.Note = "";
                Refresh();
                var outcome = await OnStaThread(() => Cleaner.Clean(row.Folder, recycle, owner));
                if (outcome == CleanOutcome.Deleted || outcome == CleanOutcome.Recycled)
                {
                    freed += row.Folder.Size.Bytes;
                    row.PropertyChanged -= OnRowChanged;
                    _rows.Remove(row);
                    continue;
                }
                left++;
                row.Selected = false;
                row.Note = outcome == CleanOutcome.InUse ? "Bir program kullanıyor, dokunulmadı. Programı kapatıp yeniden dene."
                    : outcome == CleanOutcome.Changed ? "Taramadan sonra değişti, dokunulmadı. Yeniden tara."
                    : outcome == CleanOutcome.NotRecycled ? "Kutuya taşınamadı, yerinde duruyor."
                    : "Bazı dosyalar silinemedi. Yeniden tarayıp bir daha dene.";
            }
            _cleaning = false;
            foreach (var row in _rows) row.Busy = false;
            _result = (freed == 0 ? "Hiçbir şey silinmedi" : Wording.Size(freed) + (recycle ? " kutuya taşındı" : " yer açıldı")) +
                      (left > 0 ? ", " + left + " klasör kaldı" : "");
            if (_rows.Count == 0) ShowEmpty(_result, recycle ? "Yer açmak için geri dönüşüm kutusunu boşalt." : "Başka klasör kalmadı.");
            if (_rows.Count == 0) _result = "";
            Refresh();
        }

        /// <summary>Geri dönüşüm kutusu kabuk işlevidir, STA iş parçacığı ister.</summary>
        private static Task<T> OnStaThread<T>(Func<T> work)
        {
            var done = new TaskCompletionSource<T>();
            var thread = new Thread(() =>
            {
                try { done.SetResult(work()); }
                catch (Exception e) { done.SetException(e); }
            }) { IsBackground = false }; // yarım kalmasın: pencere kapansa da biter
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return done.Task;
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            _scan?.Cancel();
            if (!_cleaning) return;
            e.Cancel = true;
            _result = "Silme bitince kapatabilirsin";
            SummaryText.Text = _result;
        }
    }
}
