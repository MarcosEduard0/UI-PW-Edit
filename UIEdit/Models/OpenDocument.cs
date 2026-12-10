using System;
using System.ComponentModel;
using ICSharpCode.AvalonEdit.Document;

namespace UIEdit.Models {
    public sealed class OpenDocument : INotifyPropertyChanged {
        public SourceFile SourceFile { get; private set; }
        public TextDocument Document { get; private set; }
        public string SavedText { get; private set; }
        public int CaretOffset { get; set; }
        public double VerticalOffset { get; set; }
        public double HorizontalOffset { get; set; }
        public bool IsPreview { get; private set; }
        public bool IsDirty { get { return !string.Equals(Document.Text, SavedText, StringComparison.Ordinal); } }
        public string Title { get { return SourceFile.ShortFileName + (IsDirty ? " *" : ""); } }
        public event PropertyChangedEventHandler PropertyChanged;

        public OpenDocument(SourceFile sourceFile, string text) {
            SourceFile = sourceFile;
            SavedText = text;
            IsPreview = true;
            Document = new TextDocument(text);
            Document.TextChanged += delegate {
                if (IsDirty) KeepOpen();
                NotifyChanged();
            };
        }

        public void KeepOpen() {
            if (!IsPreview) return;
            IsPreview = false;
            var handler = PropertyChanged;
            if (handler != null) handler(this, new PropertyChangedEventArgs("IsPreview"));
        }

        public void MarkSaved() {
            SavedText = Document.Text;
            KeepOpen();
            NotifyChanged();
        }

        public void Revert() {
            Document.Text = SavedText;
        }

        private void NotifyChanged() {
            var handler = PropertyChanged;
            if (handler == null) return;
            handler(this, new PropertyChangedEventArgs("IsDirty"));
            handler(this, new PropertyChangedEventArgs("Title"));
        }
    }
}
