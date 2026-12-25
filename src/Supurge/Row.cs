using System;
using System.ComponentModel;
using System.IO;
using Supurge.Core;

namespace Supurge
{
    /// <summary>Listedeki bir klasör.</summary>
    public sealed class Row : INotifyPropertyChanged
    {
        private bool _selected;
        private string _note = "";
        private bool _busy;

        public Row(JunkFolder folder, string root, long biggest)
        {
            Folder = folder;
            Project = Wording.ProjectName(folder.Project);
            var full = root.TrimEnd('\\');
            Where = folder.Path.StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase) ? folder.Path.Substring(full.Length + 1) : folder.Path;
            SizeText = Wording.Size(folder.Size.Bytes);
            Age = Wording.Age(folder.ProjectUsed, DateTime.UtcNow);
            Share = biggest > 0 ? Math.Max(0.02, (double)folder.Size.Bytes / biggest) : 0;
            _note = folder.Size.Keepsake != null ? "İçinde " + folder.Size.Keepsake + " var"
                : folder.Git == TrackState.Unknown ? "Git kaydı okunamadı, silmeden önce bak" : "";
        }

        public JunkFolder Folder { get; }
        public string Project { get; }
        public string Where { get; }
        public string Kind => Folder.Kind.Label;
        public string SizeText { get; }
        public string Age { get; }
        public double Share { get; }
        public double BarWidth => Share * 92;
        public string Tip => Folder.Path + "\n" + Wording.Count((int)Math.Min(int.MaxValue, Folder.Size.Files)) + " dosya\nGeri getirmek için: " + Folder.Kind.Restore;
        /// <summary>Ekran okuyucular için.</summary>
        public string Spoken => Project + ", " + Kind + ", " + SizeText;

        /// <summary>"Eskileri seç" bunları seçmez: silmeden önce insan bakmalı.</summary>
        public bool NeedsLook => Folder.Size.Keepsake != null || Folder.Git == TrackState.Unknown;

        public bool Selected { get => _selected; set { if (_selected == value) return; _selected = value; Raise(nameof(Selected)); } }
        public bool Idle => !_busy;
        public bool Busy { set { _busy = value; Raise(nameof(Idle)); } }
        public string Note { get => _note; set { _note = value; Raise(nameof(Note)); Raise(nameof(HasNote)); } }
        public bool HasNote => _note.Length > 0;

        public event PropertyChangedEventHandler? PropertyChanged;
        private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
