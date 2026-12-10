using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit.Highlighting;
using UIEdit.Controllers;
using UIEdit.Models;
using UIEdit.Utils;

namespace UIEdit.Windows {
    public partial class MainWindow {
        public ProjectController ProjectController { get; set; }
        public SourceFile CurrentSourceFile { get; set; }
        public LayoutController LayoutController { get; set; }
        public AvalonEditorSearchController TextSearchController { get; set; }
        public ObservableCollection<OpenDocument> OpenDocuments { get; private set; }
        public ObservableCollection<PreviewDiagnostic> Diagnostics { get; private set; }
        internal Func<string, string, MessageBoxResult> ConfirmChanges { get; set; }
        internal Action<string, Exception> ReportOperationError { get; set; }

        private OpenDocument _activeDocument;
        private bool _switchingDocument;
        private bool _updatingTabs;
        private bool _syncingList;
        private bool _initialized;
        private bool _fitPreview;
        private double _sidebarWidth = 224;
        private readonly EditorPreferences _preferences;
        private readonly DispatcherTimer _previewTimer;
        private readonly DispatcherTimer _sidebarTimer;

        public MainWindow() {
            OpenDocuments = new ObservableCollection<OpenDocument>();
            Diagnostics = new ObservableCollection<PreviewDiagnostic>();
            _preferences = EditorPreferences.Load();
            InitializeComponent();
            Dispatcher.UnhandledException += ApplicationOnDispatcherUnhandledException;
            ProjectController = new ProjectController();
            LayoutController = new LayoutController();
            TextSearchController = new AvalonEditorSearchController(TeFile);
            _previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _previewTimer.Tick += delegate { _previewTimer.Stop(); RefreshPreview(); };
            _sidebarTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            _sidebarTimer.Tick += delegate {
                _sidebarTimer.Stop();
                if (!SidebarPanel.IsMouseOver && !SidebarRail.IsMouseOver && !SidebarPanel.IsKeyboardFocusWithin)
                    HideSidebarFlyout();
            };
            DocumentTabs.ItemsSource = OpenDocuments;
            ConsoleList.ItemsSource = Diagnostics;
            LbDialogs.SelectionChanged += LbDialogsOnSelectionChanged;
            LbDialogs.MouseDoubleClick += LbDialogsOnMouseDoubleClick;
            TeFile.TextChanged += TeFileOnTextChanged;
            TeFile.TextArea.Caret.PositionChanged += delegate { UpdateStatus(); };
            TxtSearch.TextChanged += TxtSearchOnTextChanged;
            TbSearchInText.TextChanged += TbSearchInTextOnTextChanged;
            TbSearchInText.PreviewKeyDown += TbSearchInTextOnPreviewKeyDown;
            Core.ImageLoadFailed += OnImageLoadFailed;
            _initialized = true;
            ApplyTheme(_preferences.DarkTheme);
            SetSidebarPinned(_preferences.SidebarPinned);
            UpdateActions();
        }

        private void TbSearchInTextOnPreviewKeyDown(object sender, KeyEventArgs e) {
            if (e.Key == Key.Up) { TextSearchController.PrevSearch(TbSearchInText.Text); e.Handled = true; }
            if (e.Key == Key.Down) { TextSearchController.NextSearch(TbSearchInText.Text); e.Handled = true; }
        }

        private void TbSearchInTextOnTextChanged(object sender, TextChangedEventArgs e) {
            TextSearchController.NextSearch(TbSearchInText.Text);
        }

        private void BtnSearchPrevTextFragment_OnClick(object sender, RoutedEventArgs e) {
            TextSearchController.PrevSearch(TbSearchInText.Text);
        }

        private void BtnSearchNextTextFragment_OnClick(object sender, RoutedEventArgs e) {
            TextSearchController.NextSearch(TbSearchInText.Text);
        }

        private void ApplicationOnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e) {
            var error = string.Format(@"{0} {1} {2}{4}{3}{4}{4}", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), e.Exception, e.Exception.Message, e.Exception.StackTrace, Environment.NewLine);
            var logFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "error.log");
            try {
                File.AppendAllText(logFile, error);
            } catch (Exception) {
            }
            e.Handled = true;
            MessageBox.Show(this,
                string.Format("Ocorreu um erro ao executar esta ação.\n\n{0}: {1}\n\nDetalhes gravados em:\n{2}", e.Exception.GetType().Name, e.Exception.Message, logFile),
                "Erro no UIEdit", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        private void TxtSearchOnTextChanged(object sender, TextChangedEventArgs e) {
            RefreshFileList();
        }

        private void RefreshFileList() {
            if (ProjectController.Files == null) return;
            _syncingList = true;
            try {
                var files = ProjectController.Files.Where(file => file.ShortFileName.IndexOf(TxtSearch.Text, StringComparison.OrdinalIgnoreCase) >= 0)
                    .OrderBy(file => file.ShortFileName).ToList();
                LbDialogs.ItemsSource = files;
                LbDialogs.SelectedItem = CurrentSourceFile == null ? null : files.FirstOrDefault(file =>
                    string.Equals(file.FileName, CurrentSourceFile.FileName, StringComparison.OrdinalIgnoreCase));
                FileCount.Text = string.Format("{0} de {1} arquivos", files.Count, ProjectController.Files.Count);
            } finally { _syncingList = false; }
        }

        private void LbDialogsOnSelectionChanged(object sender, SelectionChangedEventArgs e) {
            if (_syncingList || e.AddedItems.Count == 0) return;
            var file = (SourceFile)e.AddedItems[0];
            var document = OpenDocuments.FirstOrDefault(item => string.Equals(item.SourceFile.FileName, file.FileName, StringComparison.OrdinalIgnoreCase));
            if (document == null) {
                try {
                    document = new OpenDocument(file, ProjectController.GetSourceFileContent(file));
                    document.PropertyChanged += DocumentOnPropertyChanged;
                    var previousPreview = OpenDocuments.FirstOrDefault(item => item.IsPreview && !item.IsDirty);
                    _updatingTabs = true;
                    try {
                        if (previousPreview == null) OpenDocuments.Add(document);
                        else {
                            previousPreview.PropertyChanged -= DocumentOnPropertyChanged;
                            OpenDocuments[OpenDocuments.IndexOf(previousPreview)] = document;
                        }
                        DocumentTabs.SelectedItem = document;
                    } finally { _updatingTabs = false; }
                } catch (Exception error) {
                    ShowOperationError("Não foi possível abrir " + file.ShortFileName, error);
                    RefreshFileList();
                    return;
                }
            }
            DocumentTabs.SelectedItem = document;
            if (_activeDocument != document) ActivateDocument(document);
        }

        private void DocumentTabs_OnSelectionChanged(object sender, SelectionChangedEventArgs e) {
            if (!_initialized || _updatingTabs || e.Source != DocumentTabs) return;
            ActivateDocument(DocumentTabs.SelectedItem as OpenDocument);
        }

        private void LbDialogsOnMouseDoubleClick(object sender, MouseButtonEventArgs e) {
            if (e.ChangedButton != MouseButton.Left) return;
            var container = ItemsControl.ContainerFromElement(LbDialogs, e.OriginalSource as DependencyObject) as ListBoxItem;
            if (container == null) return;
            var file = container.Content as SourceFile;
            if (file == null) return;
            var document = OpenDocuments.FirstOrDefault(item => string.Equals(item.SourceFile.FileName, file.FileName, StringComparison.OrdinalIgnoreCase));
            if (document != null) document.KeepOpen();
        }

        private void DocumentTabs_OnMouseDoubleClick(object sender, MouseButtonEventArgs e) {
            if (e.ChangedButton != MouseButton.Left) return;
            var container = ItemsControl.ContainerFromElement(DocumentTabs, e.OriginalSource as DependencyObject) as TabItem;
            if (container == null) return;
            var document = container.Content as OpenDocument;
            if (document != null) document.KeepOpen();
        }

        private void ActivateDocument(OpenDocument document) {
            if (_activeDocument == document) return;
            _previewTimer.Stop();
            if (_activeDocument != null) {
                _activeDocument.CaretOffset = TeFile.CaretOffset;
                _activeDocument.VerticalOffset = TeFile.VerticalOffset;
                _activeDocument.HorizontalOffset = TeFile.HorizontalOffset;
            }
            _switchingDocument = true;
            try {
                _activeDocument = document;
                CurrentSourceFile = document == null ? null : document.SourceFile;
                TeFile.Document = document == null ? new ICSharpCode.AvalonEdit.Document.TextDocument() : document.Document;
                TeFile.IsReadOnly = document == null;
                if (document != null) {
                    TeFile.CaretOffset = Math.Min(document.CaretOffset, document.Document.TextLength);
                    TeFile.ScrollToVerticalOffset(document.VerticalOffset);
                    TeFile.ScrollToHorizontalOffset(document.HorizontalOffset);
                }
                TextSearchController.Reset();
                EditorEmpty.Visibility = document == null ? Visibility.Visible : Visibility.Collapsed;
                RefreshFileList();
            } finally { _switchingDocument = false; }
            UpdateActions();
            RefreshPreview();
            if (document != null) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate {
                if (DocumentTabs.SelectedItem != document) return;
                var tab = DocumentTabs.ItemContainerGenerator.ContainerFromItem(document) as FrameworkElement;
                if (tab != null) tab.BringIntoView();
            }));
        }

        private void TeFileOnTextChanged(object sender, EventArgs e) {
            if (_switchingDocument || _activeDocument == null) return;
            TextSearchController.Reset();
            UpdateActions();
            _previewTimer.Stop();
            _previewTimer.Start();
        }

        private void DocumentOnPropertyChanged(object sender, PropertyChangedEventArgs e) {
            if (e.PropertyName == "IsDirty" || e.PropertyName == "IsPreview") UpdateActions();
        }

        private void UpdateActions() {
            var dirty = _activeDocument != null && _activeDocument.IsDirty;
            BtnCommit.IsEnabled = dirty;
            BtnCancel.IsEnabled = dirty;
            BtnSaveAll.IsEnabled = OpenDocuments.Any(document => document.IsDirty);
            BtnCloseTabs.IsEnabled = OpenDocuments.Count > 0;
            Title = (_activeDocument == null ? "" : _activeDocument.Title + " — ") + "UI Edit — Perfect World";
            UpdateStatus();
        }

        private void UpdateStatus() {
            if (!_initialized) return;
            StatusText.Text = _activeDocument == null ? "Pronto" : string.Format("{0}  ·  Linha {1}, coluna {2}  ·  {3}",
                _activeDocument.SourceFile.ShortFileName, TeFile.TextArea.Caret.Line, TeFile.TextArea.Caret.Column,
                _activeDocument.IsDirty ? "Alterações não salvas" : "Salvo");
        }

        private bool SaveDocument(OpenDocument document) {
            if (document == null) return true;
            if (!document.IsDirty) { document.KeepOpen(); return true; }
            try {
                ProjectController.SaveSourceFileContent(document.SourceFile, document.Document.Text);
                document.MarkSaved();
                UpdateActions();
                return true;
            } catch (Exception error) {
                ShowOperationError("Não foi possível salvar " + document.SourceFile.FileName, error);
                return false;
            }
        }

        private void BtnCommit_OnClick(object sender, RoutedEventArgs e) { SaveDocument(_activeDocument); }
        private void BtnSaveAll_OnClick(object sender, RoutedEventArgs e) { SaveAllDocuments(); }

        private bool SaveAllDocuments() {
            foreach (var document in OpenDocuments.Where(item => item.IsDirty).ToList())
                if (!SaveDocument(document)) return false;
            return true;
        }

        private void BtnCancel_OnClick(object sender, RoutedEventArgs e) {
            if (_activeDocument == null) return;
            _activeDocument.Revert();
            UpdateActions();
            RefreshPreview();
        }

        private void CloseDocument(OpenDocument document) {
            if (document == null) return;
            if (document.IsDirty) {
                var result = ConfirmUnsavedChanges("Salvar as alterações de " + document.SourceFile.ShortFileName + " antes de fechar?\n\nSim: salvar. Não: descartar. Cancelar: manter a aba aberta.", "Arquivo alterado");
                if (result == MessageBoxResult.Cancel || (result == MessageBoxResult.Yes && !SaveDocument(document))) return;
            }
            document.PropertyChanged -= DocumentOnPropertyChanged;
            OpenDocuments.Remove(document);
            if (OpenDocuments.Count > 0 && DocumentTabs.SelectedItem == null) DocumentTabs.SelectedIndex = 0;
            ActivateDocument(DocumentTabs.SelectedItem as OpenDocument);
            UpdateActions();
        }

        private bool CloseAllDocuments() {
            var dirtyCount = OpenDocuments.Count(document => document.IsDirty);
            if (dirtyCount > 0) {
                var result = ConfirmUnsavedChanges(string.Format("Há {0} arquivo(s) com alterações não salvas.\n\nSalvar todos antes de fechar as abas?\nSim: salvar. Não: descartar. Cancelar: manter as abas abertas.", dirtyCount), "Fechar abas");
                if (result == MessageBoxResult.Cancel || (result == MessageBoxResult.Yes && !SaveAllDocuments())) return false;
            }
            _updatingTabs = true;
            try {
                foreach (var document in OpenDocuments) document.PropertyChanged -= DocumentOnPropertyChanged;
                OpenDocuments.Clear();
                DocumentTabs.SelectedItem = null;
            } finally { _updatingTabs = false; }
            ActivateDocument(null);
            UpdateActions();
            return true;
        }

        private void BtnCloseTabs_OnClick(object sender, RoutedEventArgs e) { CloseAllDocuments(); }
        private void CloseDocument_OnClick(object sender, RoutedEventArgs e) {
            e.Handled = true;
            CloseDocument(((Button)sender).Tag as OpenDocument);
        }

        private void RefreshPreview() {
            _previewTimer.Stop();
            Diagnostics.Clear();
            DialogCanvas.Children.Clear();
            DialogCanvas.Width = DialogCanvas.Height = 1;
            PreviewSizeLabel.Text = "";
            PreviewEmpty.Text = "A prévia do diálogo aparece aqui";
            PreviewEmpty.Visibility = Visibility.Visible;
            if (_activeDocument != null) {
                try {
                    foreach (var diagnostic in PreviewDiagnostics.Inspect(TeFile.Text, ProjectController.SurfacesPath, CurrentSourceFile.ShortFileName))
                        Diagnostics.Add(diagnostic);
                    if (!Diagnostics.Any(item => item.Message.StartsWith("XML inválido:", StringComparison.Ordinal))) {
                        var error = LayoutController.Parse(TeFile.Text, ProjectController.SurfacesPath);
                        if (error != null) throw error;
                        var dialog = LayoutController.Dialog;
                        DialogCanvas.Width = Math.Max(1, dialog.Width);
                        DialogCanvas.Height = Math.Max(1, dialog.Height);
                        PreviewSizeLabel.Text = string.Format("{0:0} × {1:0} px", dialog.Width, dialog.Height);
                        if (Diagnostics.Any(item => item.Severity == "Aviso")) {
                            PreviewEmpty.Text = "Configure surfaces para visualizar as imagens";
                        } else {
                            LayoutController.RefreshLayout(DialogCanvas);
                            PreviewEmpty.Visibility = Visibility.Collapsed;
                        }
                        if (_fitPreview) FitPreview();
                    } else PreviewEmpty.Text = "Corrija o XML para atualizar a prévia";
                } catch (Exception error) {
                    DialogCanvas.Children.Clear();
                    Diagnostics.Add(new PreviewDiagnostic { Severity = "Erro", File = CurrentSourceFile.ShortFileName,
                        Message = "Não foi possível montar a prévia: " + error.Message });
                    PreviewEmpty.Text = "Não foi possível montar a prévia. Consulte o console.";
                    PreviewEmpty.Visibility = Visibility.Visible;
                }
            }
            UpdateConsole();
        }

        private void OnImageLoadFailed(string path, string message) {
            try { path = Path.GetFullPath(path); }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
            catch (PathTooLongException) { }
            if (Diagnostics.Any(item => string.Equals(item.ResourcePath, path, StringComparison.OrdinalIgnoreCase))) return;
            Diagnostics.Add(new PreviewDiagnostic { Severity = "Erro", File = CurrentSourceFile == null ? "" : CurrentSourceFile.ShortFileName,
                Message = message, ResourcePath = path });
        }

        private void UpdateConsole() {
            ConsoleHeader.Text = "Console / Erros  ·  " + Diagnostics.Count;
            ConsoleHeader.SetResourceReference(TextBlock.ForegroundProperty, Diagnostics.Count == 0 ? "TextBrush" : "ErrorBrush");
            ConsoleSummary.Text = _activeDocument == null ? "Nenhum arquivo aberto." : Diagnostics.Count == 0
                ? "Nenhum erro encontrado no arquivo atual." : "Arquivo atual · Duplo clique para ir à linha.";
            if (Diagnostics.Count > 0) ConsolePanel.IsExpanded = true;
        }

        private void ShowOperationError(string action, Exception error) {
            Diagnostics.Add(new PreviewDiagnostic { Severity = "Erro", Message = action + ": " + error.Message });
            UpdateConsole();
            if (ReportOperationError != null) { ReportOperationError(action, error); return; }
            MessageBox.Show(this, action + ".\n\n" + error.Message, "UI Edit", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        private void ConsoleList_OnMouseDoubleClick(object sender, MouseButtonEventArgs e) {
            var diagnostic = ConsoleList.SelectedItem as PreviewDiagnostic;
            if (_activeDocument == null || diagnostic == null || diagnostic.Line <= 0) return;
            var line = Math.Min(diagnostic.Line, TeFile.Document.LineCount);
            TeFile.ScrollToLine(line);
            TeFile.CaretOffset = TeFile.Document.GetLineByNumber(line).Offset;
            TeFile.Focus();
        }

        private void RefreshPreview_OnClick(object sender, RoutedEventArgs e) {
            Core.ClearImageCache();
            RefreshPreview();
        }

        private void SetZoom(double scale) {
            scale = Math.Max(0.1, Math.Min(4, scale));
            PreviewScale.ScaleX = PreviewScale.ScaleY = scale;
            ZoomLabel.Text = string.Format("{0:0}%", scale * 100);
        }
        private void ZoomIn_OnClick(object sender, RoutedEventArgs e) { _fitPreview = false; SetZoom(PreviewScale.ScaleX * 1.25); }
        private void ZoomOut_OnClick(object sender, RoutedEventArgs e) { _fitPreview = false; SetZoom(PreviewScale.ScaleX / 1.25); }
        private void ZoomReset_OnClick(object sender, RoutedEventArgs e) { _fitPreview = false; SetZoom(1); }
        private void ZoomFit_OnClick(object sender, RoutedEventArgs e) { _fitPreview = true; FitPreview(); }
        private void FitPreview() {
            if (_activeDocument == null || DialogCanvas.Width <= 1 || DialogCanvas.Height <= 1) return;
            SetZoom(Math.Min(Math.Max(1, PreviewScroll.ActualWidth - 48) / DialogCanvas.Width,
                Math.Max(1, PreviewScroll.ActualHeight - 48) / DialogCanvas.Height));
        }
        private void PreviewScroll_OnSizeChanged(object sender, SizeChangedEventArgs e) {
            if (_initialized && _fitPreview) FitPreview();
        }
        private void PreviewScroll_OnMouseWheel(object sender, MouseWheelEventArgs e) {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
            _fitPreview = false;
            var oldScale = PreviewScale.ScaleX;
            var position = e.GetPosition(PreviewScroll);
            var x = (PreviewScroll.HorizontalOffset + position.X) / oldScale;
            var y = (PreviewScroll.VerticalOffset + position.Y) / oldScale;
            SetZoom(oldScale * (e.Delta > 0 ? 1.1 : 1 / 1.1));
            PreviewScroll.UpdateLayout();
            PreviewScroll.ScrollToHorizontalOffset(x * PreviewScale.ScaleX - position.X);
            PreviewScroll.ScrollToVerticalOffset(y * PreviewScale.ScaleY - position.Y);
            e.Handled = true;
        }

        private void SetSidebarPinned(bool pinned) {
            _sidebarTimer.Stop();
            if (!pinned && SidebarColumn.ActualWidth > 0) _sidebarWidth = SidebarColumn.ActualWidth;
            _preferences.SidebarPinned = pinned;
            SidebarPin.IsChecked = pinned;
            SidebarRail.Visibility = pinned ? Visibility.Collapsed : Visibility.Visible;
            SidebarColumn.Width = new GridLength(pinned ? _sidebarWidth : 0);
            SidebarSplitterColumn.Width = new GridLength(pinned ? 5 : 0);
            SidebarSplitter.Visibility = pinned ? Visibility.Visible : Visibility.Collapsed;
            Grid.SetColumnSpan(SidebarPanel, pinned ? 1 : 3);
            SidebarPanel.Width = pinned ? double.NaN : _sidebarWidth;
            SidebarPanel.HorizontalAlignment = pinned ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
            SidebarPanel.Visibility = pinned ? Visibility.Visible : Visibility.Collapsed;
        }
        private void SidebarPin_OnClick(object sender, RoutedEventArgs e) { SetSidebarPinned(SidebarPin.IsChecked == true); }
        private void ShowSidebarFlyout() {
            _sidebarTimer.Stop();
            SidebarPanel.Visibility = Visibility.Visible;
        }
        private void HideSidebarFlyout() { if (!_preferences.SidebarPinned) SidebarPanel.Visibility = Visibility.Collapsed; }
        private void SidebarRail_OnMouseEnter(object sender, MouseEventArgs e) { ShowSidebarFlyout(); }
        private void SidebarRail_OnClick(object sender, RoutedEventArgs e) { ShowSidebarFlyout(); TxtSearch.Focus(); }
        private void SidebarPanel_OnMouseLeave(object sender, MouseEventArgs e) { if (!_preferences.SidebarPinned) _sidebarTimer.Start(); }
        private void Workspace_OnPreviewMouseDown(object sender, MouseButtonEventArgs e) {
            if (!SidebarPanel.IsMouseOver && !SidebarRail.IsMouseOver) HideSidebarFlyout();
        }

        private void ApplyTheme(bool dark) {
            _preferences.DarkTheme = dark;
            var keys = new[] { "WindowBrush", "PanelBrush", "RaisedBrush", "InputBrush", "TextBrush", "MutedBrush", "BorderBrush",
                "AccentBrush", "SelectionBrush", "HoverBrush", "ErrorBrush", "PreviewBrush", "GridBrush" };
            var darkColors = new[] { "#1E1F22", "#25272B", "#2D3035", "#1B1D20", "#D9DFE8", "#929BA8", "#3B4048", "#65B6EC", "#244B66", "#363C45", "#FF9A91", "#15181C", "#252C34" };
            // Game textures/text keep their original colors, so the canvas stays dark in both themes.
            var lightColors = new[] { "#E5E9EF", "#F4F6F9", "#FFFFFF", "#FFFFFF", "#223044", "#5D6B7D", "#C4CDD8", "#126B9E", "#D4E8F7", "#E0E7EF", "#B4232E", "#15181C", "#252C34" };
            for (var index = 0; index < keys.Length; index++)
                Application.Current.Resources[keys[index]] = new SolidColorBrush((Color)ColorConverter.ConvertFromString((dark ? darkColors : lightColors)[index]));
            LightThemeButton.IsChecked = !dark;
            DarkThemeButton.IsChecked = dark;
            TeFile.TextArea.SelectionBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? "#536C8F" : "#A8D4F5"));
            // Load a fresh definition: never mutate AvalonEdit's shared XML highlighting.
            var definition = HighlightingManager.Instance.GetDefinition("XML");
            using (var stream = typeof(ICSharpCode.AvalonEdit.TextEditor).Assembly.GetManifestResourceStream("ICSharpCode.AvalonEdit.Highlighting.Resources.XML-Mode.xshd")) {
                if (stream != null) using (var reader = System.Xml.XmlReader.Create(stream))
                    definition = ICSharpCode.AvalonEdit.Highlighting.Xshd.HighlightingLoader.Load(reader, HighlightingManager.Instance);
            }
            TeFile.SyntaxHighlighting = definition;
            if (dark) {
                SetSyntaxColor(definition, "XmlTag", "#7FB7D6");
                SetSyntaxColor(definition, "AttributeName", "#D6BE8A");
                SetSyntaxColor(definition, "AttributeValue", "#B5CEA8");
                SetSyntaxColor(definition, "Comment", "#778574");
                SetSyntaxColor(definition, "CData", "#B5CEA8");
                SetSyntaxColor(definition, "XmlDeclaration", "#7FB7D6");
                SetSyntaxColor(definition, "DocType", "#7FB7D6");
                SetSyntaxColor(definition, "Entity", "#65C4BF");
                SetSyntaxColor(definition, "BrokenEntity", "#FF9A91");
            }
            TeFile.TextArea.TextView.Redraw();
        }

        private static void SetSyntaxColor(IHighlightingDefinition definition, string name, string color) {
            var highlightingColor = definition.GetNamedColor(name);
            if (highlightingColor != null) highlightingColor.Foreground = new ThemeHighlightingBrush((Color)ColorConverter.ConvertFromString(color));
        }
        private sealed class ThemeHighlightingBrush : HighlightingBrush {
            private readonly SolidColorBrush _brush;
            public ThemeHighlightingBrush(Color color) { _brush = new SolidColorBrush(color); _brush.Freeze(); }
            public override Brush GetBrush(ICSharpCode.AvalonEdit.Rendering.ITextRunConstructionContext context) { return _brush; }
        }
        private void LightTheme_OnClick(object sender, RoutedEventArgs e) { ApplyTheme(false); }
        private void DarkTheme_OnClick(object sender, RoutedEventArgs e) { ApplyTheme(true); }

        private void BtnClearFilter_OnClick(object sender, RoutedEventArgs e) { TxtSearch.Text = ""; TxtSearch.Focus(); }
        private void BtnInterfacesPath_OnClick(object sender, RoutedEventArgs e) {
            ProjectController.SetLocationInterfaces();
            TbInterfacesPath.Text = ProjectController.InterfacesPath;
            RefreshFileList();
        }
        private void BtnSurfacesPath_OnClick(object sender, RoutedEventArgs e) {
            ProjectController.SetLocationSurfaces();
            TbSurfacesPath.Text = ProjectController.SurfacesPath;
            RefreshPreview();
        }
        private void BtnGotoGithub_OnClick(object sender, RoutedEventArgs e) {
            System.Diagnostics.Process.Start("https://github.com/perfectdev/UIEdit");
        }

        private void Window_OnPreviewKeyDown(object sender, KeyEventArgs e) {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
            if (e.Key == Key.S) {
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) SaveAllDocuments(); else SaveDocument(_activeDocument);
                e.Handled = true;
            } else if (e.Key == Key.W) { CloseDocument(_activeDocument); e.Handled = true; }
            else if (e.Key == Key.Tab && OpenDocuments.Count > 0) {
                var step = (Keyboard.Modifiers & ModifierKeys.Shift) == 0 ? 1 : -1;
                DocumentTabs.SelectedIndex = (DocumentTabs.SelectedIndex + step + OpenDocuments.Count) % OpenDocuments.Count;
                e.Handled = true;
            }
        }
        private void Window_OnClosing(object sender, CancelEventArgs e) {
            var dirtyCount = OpenDocuments.Count(document => document.IsDirty);
            if (dirtyCount > 0) {
                var result = ConfirmUnsavedChanges(string.Format("Há {0} arquivo(s) com alterações não salvas.\n\nSalvar todos antes de sair?\nSim: salvar. Não: descartar. Cancelar: continuar editando.", dirtyCount), "Alterações não salvas");
                if (result == MessageBoxResult.Cancel || (result == MessageBoxResult.Yes && !SaveAllDocuments())) { e.Cancel = true; return; }
            }
            try { _preferences.Save(); }
            catch (Exception error) { System.Diagnostics.Trace.WriteLine("Não foi possível salvar as preferências: " + error.Message); }
        }
        private MessageBoxResult ConfirmUnsavedChanges(string message, string title) {
            if (ConfirmChanges != null) return ConfirmChanges(message, title);
            return MessageBox.Show(this, message, title, MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        }
        private void Window_OnClosed(object sender, EventArgs e) {
            _previewTimer.Stop();
            _sidebarTimer.Stop();
            Core.ImageLoadFailed -= OnImageLoadFailed;
            Dispatcher.UnhandledException -= ApplicationOnDispatcherUnhandledException;
        }
    }
}
