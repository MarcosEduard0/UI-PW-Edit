using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Highlighting;
using UIEdit;
using UIEdit.Controllers;
using UIEdit.Models;
using UIEdit.Utils;
using UIEdit.Windows;

// Real WPF controls and file I/O, isolated under bin/<Configuration>/smoke.
// No game data or appearance preferences are written by this harness.
internal static class SmokeTests {
    private static int _passed;
    private static string _root;
    private static MainWindow _window;
    private static MessageBoxResult _confirmation = MessageBoxResult.Cancel;
    private static int _errorCount;
    private static readonly BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [STAThread]
    private static int Main(string[] args) {
        try {
            if (args.Length > 0) Check(IntPtr.Size == (args[0] == "x64" ? 8 : 4), "Process runs as " + args[0]);
            _root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "smoke");
            Directory.CreateDirectory(_root);
            var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.InitializeComponent();
            _window = new MainWindow();
            typeof(MainWindow).GetProperty("ConfirmChanges", PrivateInstance).SetValue(_window,
                new Func<string, string, MessageBoxResult>(delegate { return _confirmation; }), null);
            typeof(MainWindow).GetProperty("ReportOperationError", PrivateInstance).SetValue(_window,
                new Action<string, Exception>(delegate { _errorCount++; }), null);
            Check(!Button("BtnCommit").IsEnabled && !Button("BtnCancel").IsEnabled && !Button("BtnSaveAll").IsEnabled, "Startup actions disabled");
            Check(Editor.IsReadOnly, "Empty editor is read-only");
            ThemeTests();
            LabelSizingTests();
            DiagnosticsTests();
            EditingTests();
            SidebarAndZoomTests();
            Capture("dark.png", true, 1440, 860);
            Capture("light.png", false, 1440, 860);
            Capture("compact.png", true, 1020, 640);
            Editor.Text = ResourceXml("missing-image.tga");
            Call("RefreshPreview");
            Capture("dark-editing-errors.png", true, 1440, 860);
            Click("BtnCancel");
            CloseTests();
            Console.WriteLine("PASS: " + _passed + " checks. Screenshots: " + _root);
            // Do not close the window: closing persists user preferences in LocalAppData.
            return 0;
        } catch (Exception error) {
            Console.Error.WriteLine(error);
            return 1;
        }
    }

    private static object Call(string method, params object[] args) {
        try { return typeof(MainWindow).GetMethod(method, PrivateInstance).Invoke(_window, args); }
        catch (TargetInvocationException error) { throw error.InnerException; }
    }
    private static T Named<T>(string name) where T : class { return (T)_window.FindName(name); }
    private static Button Button(string name) { return Named<Button>(name); }
    private static TextEditor Editor { get { return Named<TextEditor>("TeFile"); } }
    private static TabControl Tabs { get { return Named<TabControl>("DocumentTabs"); } }
    private static ListBox Files { get { return Named<ListBox>("LbDialogs"); } }
    private static void Click(string name) { Button(name).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent)); }
    private static void Check(bool result, string name) {
        if (!result) throw new InvalidOperationException("FAIL: " + name);
        _passed++;
        Console.WriteLine("OK: " + name);
    }
    private static string BrushColor(string key) { return ((SolidColorBrush)Application.Current.Resources[key]).Color.ToString(); }
    private static void Layout(double width, double height) {
        var root = (FrameworkElement)_window.Content;
        root.Measure(new Size(width, height));
        root.Arrange(new Rect(0, 0, width, height));
        root.UpdateLayout();
        _window.Dispatcher.Invoke(DispatcherPriority.Render, new Action(delegate { }));
    }

    private static void ThemeTests() {
        var shared = HighlightingManager.Instance.GetDefinition("XML").GetNamedColor("XmlTag").Foreground.GetColor(null);
        Call("ApplyTheme", true);
        Check(BrushColor("InputBrush") == "#FF1B1D20", "Dark editor background");
        Check(Editor.SyntaxHighlighting.GetNamedColor("XmlTag").Foreground.GetColor(null).Value != shared.Value, "Dark XML syntax colors");
        Call("ApplyTheme", false);
        Check(BrushColor("InputBrush") == "#FFFFFFFF", "Light editor background");
        Check(BrushColor("PreviewBrush") == "#FF15181C", "Game canvas keeps contrast in the light theme");
        Check(Editor.SyntaxHighlighting.GetNamedColor("XmlTag").Foreground.GetColor(null).Value == shared.Value, "Light syntax restored");
        Call("ApplyTheme", true);
        Check(HighlightingManager.Instance.GetDefinition("XML").GetNamedColor("XmlTag").Foreground.GetColor(null).Value == shared.Value, "Shared syntax definition unchanged");
    }

    private static void LabelSizingTests() {
        var phrase = "% Usa automaticamente poções de recuperação de HP.";
        var text = "<Text String=\"" + phrase + "\" FontSize=\"11\" Color=\"255,250,135,255\"/>";
        var xml = "<DIALOG Name=\"AutoLabels\" Width=\"522\" Height=\"335\">" +
            "<LABEL Name=\"Auto\" x=\"180\" y=\"61\">" + text + "</LABEL>" +
            "<LABEL Name=\"WidthOnly\" Width=\"95\" y=\"90\">" + text + "</LABEL>" +
            "<LABEL Name=\"HeightOnly\" Height=\"24\" y=\"150\">" + text + "</LABEL>" +
            "<LABEL Name=\"Fixed\" Width=\"120\" Height=\"21\" y=\"190\">" + text + "</LABEL>" +
            "<LABEL Name=\"Zero\" Width=\"0\" Height=\"0\">" + text + "</LABEL></DIALOG>";
        var layout = new LayoutController();
        var error = layout.Parse(xml, "");
        if (error != null) throw error;
        var canvas = new Canvas { Width = 522, Height = 335 };
        layout.RefreshLayout(canvas);
        canvas.Measure(new Size(522, 335));
        canvas.Arrange(new Rect(0, 0, 522, 335));
        canvas.UpdateLayout();
        var labels = canvas.Children.OfType<TextBlock>().ToList();
        Check(labels[0].Text == phrase && labels[0].ActualWidth > 200 && labels[0].ActualHeight > 0,
            "HP label without dimensions renders its complete text");
        Check(Math.Abs(labels[1].ActualWidth - 95) < 0.01 && labels[1].ActualHeight > labels[0].ActualHeight,
            "Explicit label width is preserved and omitted height fits wrapped text");
        Check(labels[2].ActualWidth > 200 && Math.Abs(labels[2].ActualHeight - 24) < 0.01,
            "Explicit label height is preserved and omitted width fits text");
        var fixedBounds = VisibleBounds(labels[3]);
        Check(labels[3].Width == 120 && labels[3].Height == 21 && fixedBounds.Width <= 120.01 && fixedBounds.Height <= 21.01,
            "Both explicit label dimensions are preserved");
        var zeroBounds = VisibleBounds(labels[4]);
        Check(labels[4].Width == 0 && labels[4].Height == 0 && (zeroBounds.IsEmpty || zeroBounds.Width == 0 || zeroBounds.Height == 0),
            "Explicit zero dimensions stay distinct from omitted dimensions");
    }

    private static Rect VisibleBounds(FrameworkElement element) {
        // TextBlock can keep a larger RenderSize and use a layout clip for explicit limits.
        var bounds = new Rect(0, 0, element.ActualWidth, element.ActualHeight);
        var clip = VisualTreeHelper.GetClip(element);
        if (clip != null) bounds.Intersect(clip.Bounds);
        return bounds;
    }

    private static string ResourceXml(string resource) {
        return "<DIALOG Name=\"Preview\" Width=\"640\" Height=\"420\">\n<STILLIMAGEBUTTON Name=\"Confirm\" Width=\"100\" Height=\"32\">\n<Resource>\n<FrameOnHoverImage FileName=\"" + resource + "\"/>\n</Resource>\n</STILLIMAGEBUTTON>\n</DIALOG>";
    }
    private static void DiagnosticsTests() {
        var surfaces = Path.Combine(_root, "surfaces");
        Directory.CreateDirectory(surfaces);
        var missing = PreviewDiagnostics.Inspect(ResourceXml("missing.tga"), surfaces, "test.xml");
        Check(missing.Count == 1 && missing[0].Control == "Confirm" && missing[0].Line == 4, "Missing hover image includes object and XML line");
        Check(missing[0].ResourcePath == Path.Combine(surfaces, "missing.tga"), "Console includes resolved surfaces path");
        Check(PreviewDiagnostics.Inspect(ResourceXml("missing.tga"), null, "test.xml").Single().Severity == "Aviso", "Unset surfaces path reported separately");
        Check(PreviewDiagnostics.Inspect("<DIALOG>", surfaces, "test.xml").Single().Line > 0, "Invalid XML has line diagnostics");
        Check(PreviewDiagnostics.Inspect("<!DOCTYPE x [<!ENTITY a SYSTEM 'file:///unread'>]><DIALOG>&a;</DIALOG>", surfaces, "test.xml").Single().Message.StartsWith("XML"), "External entities rejected");
        WritePng(Path.Combine(surfaces, "fallback.png"));
        Check(PreviewDiagnostics.Inspect(ResourceXml("fallback.TgA"), surfaces, "test.xml").Count == 0, "PNG fallback accepts mixed-case TGA extension");
        var texture = Path.Combine(surfaces, "fallback.png");
        Core.GetImageSourceFromFileName(texture);
        using (File.Open(texture, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        Check(true, "Preview image releases source file handle");
        Core.TrueStretchImage(texture, 64, 64);
        using (File.Open(texture, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        Check(true, "Frame preview releases source file handle");
        var tga = Path.Combine(surfaces, "native.tga");
        using (var writer = new BinaryWriter(File.Create(tga))) {
            writer.Write(new byte[] { 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 2, 0, 24, 32 });
            writer.Write(new byte[] { 120, 80, 40, 120, 80, 40, 120, 80, 40, 120, 80, 40 });
        }
        var nativePng = Path.ChangeExtension(tga, ".png");
        if (File.Exists(nativePng)) File.Delete(nativePng);
        var native = (BitmapSource)Core.GetImageSourceFromFileName(tga);
        Check(native.PixelWidth == 2 && native.PixelHeight == 2 && Pixel(native, 0, 0) == Color.FromRgb(40, 80, 120),
            "Native FreeImage decodes TGA pixels directly");
        Check(!File.Exists(nativePng), "TGA preview creates no PNG on disk");
        var frame = (BitmapSource)Core.TrueStretchImage(tga, 64, 64);
        Check(frame.PixelWidth == 64 && frame.PixelHeight == 64 && !File.Exists(nativePng),
            "TGA frame is assembled in memory without a PNG file");
        using (File.Open(tga, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        Check(true, "Native source handle is released after loading and stretching");
        Check(ReferenceEquals(native, Core.GetImageSourceFromFileName(tga)), "Repeated TGA loads reuse decoded pixels from memory");
        WritePng(nativePng);
        var oldPng = File.ReadAllBytes(nativePng);
        Check(Pixel((BitmapSource)Core.GetImageSourceFromFileName(tga), 0, 0) == Color.FromRgb(40, 80, 120),
            "Original TGA takes precedence over an existing generated PNG");
        Check(oldPng.SequenceEqual(File.ReadAllBytes(nativePng)), "Existing PNG files are left untouched");
        var converter = new PathToImageSourceConverter();
        var converted = (BitmapSource)converter.Convert(tga, typeof(ImageSource), null, System.Globalization.CultureInfo.InvariantCulture);
        Check(Pixel(converted, 0, 0) == Color.FromRgb(40, 80, 120), "Image binding converter also reads original TGA pixels");
        NativeTransparencyTests(surfaces);
        var project = new ProjectController();
        var emptyFile = new SourceFile { FileName = Path.Combine(_root, "empty.xml"), ProjectPath = _root };
        File.WriteAllText(emptyFile.FileName, "", Encoding.Unicode);
        Check(project.GetSourceFileContent(emptyFile) == "", "Empty XML opens for console validation");
        File.WriteAllText(emptyFile.FileName, "\uFEFF<DIALOG Name=\"Prefix\"/>", Encoding.Unicode);
        var prefixText = project.GetSourceFileContent(emptyFile);
        project.SaveSourceFileContent(emptyFile, prefixText);
        Check(emptyFile.PrefixExists && File.ReadAllText(emptyFile.FileName).StartsWith("\uFEFF") && project.GetSourceFileContent(emptyFile) == prefixText, "Extra Perfect World BOM survives a save/read round trip");
        File.WriteAllText(Path.Combine(surfaces, "corrupt.png"), "not an image");
        string failure = null;
        Action<string, string> handler = delegate(string path, string message) { failure = message; };
        Core.ImageLoadFailed += handler;
        Core.GetImageSourceFromFileName(Path.Combine(surfaces, "corrupt.png"));
        Core.ImageLoadFailed -= handler;
        Check(failure != null, "Corrupt image reports decoder failure");
        Check(Core.GetPreviewImagePath(tga) == tga, "Resolver uses the actual TGA path");
    }

    private static Color Pixel(BitmapSource source, int x, int y) {
        if (source.Format != PixelFormats.Bgra32) source = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var pixel = new byte[4];
        source.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return Color.FromArgb(pixel[3], pixel[2], pixel[1], pixel[0]);
    }

    private static void WriteTga(string path, byte[] pixels, bool rle) {
        using (var writer = new BinaryWriter(File.Create(path))) {
            writer.Write(new byte[] { 0, 0, (byte)(rle ? 10 : 2), 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 2, 0, 32, 40 });
            if (rle) writer.Write((byte)3); // Four pixels in a raw packet within an RLE TGA.
            writer.Write(pixels);
        }
    }

    private static void NativeTransparencyTests(string surfaces) {
        var path = Path.Combine(surfaces, "alpha.tga");
        var pixels = new byte[] { 0, 0, 255, 255, 0, 255, 0, 128, 255, 0, 0, 64, 123, 234, 12, 0 };
        WriteTga(path, pixels, false);
        var original = (BitmapSource)Core.GetImageSourceFromFileName(path);
        Check(Pixel(original, 0, 0) == Colors.Red && Pixel(original, 0, 1) == Color.FromArgb(64, 0, 0, 255),
            "TGA orientation and color channels are preserved");
        Check(Pixel(original, 1, 0).A == 128 && Pixel(original, 1, 1).A == 0, "TGA transparency and partial alpha are preserved");
        var frame = (BitmapSource)Core.TrueStretchImage(path, 32, 32);
        Check(Pixel(frame, 0, 0) == Colors.Red && Pixel(frame, 0, 31).A == 64, "Frame assembly preserves native image corners and alpha");
        var rle = Path.Combine(surfaces, "compressed.tga");
        WriteTga(rle, pixels, true);
        var compressed = (BitmapSource)Core.GetImageSourceFromFileName(rle);
        Check(Pixel(compressed, 0, 0) == Colors.Red && Pixel(compressed, 1, 0).A == 128, "RLE TGA decodes in memory");
        Check(!File.Exists(Path.ChangeExtension(path, ".png")) && !File.Exists(Path.ChangeExtension(rle, ".png")),
            "Alpha and RLE previews do not leave converted files");

        var stamp = File.GetLastWriteTimeUtc(path);
        pixels[0] = pixels[1] = pixels[2] = 255;
        WriteTga(path, pixels, false);
        File.SetLastWriteTimeUtc(path, stamp.AddSeconds(2));
        var updated = (BitmapSource)Core.GetImageSourceFromFileName(path);
        Check(!ReferenceEquals(original, updated) && Pixel(updated, 0, 0) == Colors.White,
            "Cache notices source modification timestamps");
        stamp = File.GetLastWriteTimeUtc(path);
        pixels[0] = pixels[1] = 0;
        WriteTga(path, pixels, false);
        File.SetLastWriteTimeUtc(path, stamp);
        ClickRefresh();
        Check(Pixel((BitmapSource)Core.GetImageSourceFromFileName(path), 0, 0) == Colors.Red,
            "Verify Again clears cache even when timestamp and file size stay the same");

        var dds = Path.Combine(surfaces, "compressed.dds");
        using (var writer = new BinaryWriter(File.Create(dds))) {
            writer.Write(0x20534444u); writer.Write(124u); writer.Write(0x81007u);
            writer.Write(4u); writer.Write(4u); writer.Write(8u); writer.Write(0u); writer.Write(0u);
            for (var i = 0; i < 11; i++) writer.Write(0u);
            writer.Write(32u); writer.Write(4u); writer.Write(0x31545844u); // DXT1
            for (var i = 0; i < 5; i++) writer.Write(0u);
            writer.Write(0x1000u);
            for (var i = 0; i < 4; i++) writer.Write(0u);
            writer.Write((ushort)0xF800); writer.Write((ushort)0x07E0); writer.Write(0u);
        }
        var ddsImage = (BitmapSource)Core.GetImageSourceFromFileName(dds);
        Check(ddsImage.PixelWidth == 4 && ddsImage.PixelHeight == 4 && Pixel(ddsImage, 0, 0) == Colors.Red
            && !File.Exists(Path.ChangeExtension(dds, ".png")), "DXT1 DDS also renders without a PNG on disk");
        var broken = Path.Combine(surfaces, "broken.tga");
        File.WriteAllText(broken, "invalid texture");
        string errorMessage = null;
        Action<string, string> handler = delegate(string file, string message) { errorMessage = message; };
        Core.ImageLoadFailed += handler;
        try { Core.GetImageSourceFromFileName(broken); Core.TrueStretchImage(broken, 32, 32); }
        finally { Core.ImageLoadFailed -= handler; }
        Check(errorMessage != null && !File.Exists(Path.ChangeExtension(broken, ".png")), "Invalid TGA reports errors without writing files");
    }

    private static void EditingTests() {
        var interfaces = Path.Combine(_root, "interfaces");
        var nested = Path.Combine(interfaces, "subfolder");
        Directory.CreateDirectory(nested);
        var first = new SourceFile { FileName = Path.Combine(interfaces, "dialog.xml"), ProjectPath = interfaces };
        var second = new SourceFile { FileName = Path.Combine(nested, "dialog.xml"), ProjectPath = interfaces };
        var xml = "<DIALOG Name=\"Guild\" Width=\"640\" Height=\"420\">\n" +
            "  <LABEL Name=\"Title\" x=\"24\" y=\"18\" Width=\"580\" Height=\"28\">\n" +
            "    <Text String=\"Perfect World — Guild Manager\" FontSize=\"20\" Color=\"210,230,240,255\"/>\n  </LABEL>\n" +
            "  <STILLIMAGEBUTTON Name=\"Confirm\" x=\"246\" y=\"350\" Width=\"148\" Height=\"32\">\n" +
            "    <Text String=\"Confirmar\" FontSize=\"14\" Color=\"200,220,230,255\"/>\n  </STILLIMAGEBUTTON>\n</DIALOG>";
        File.WriteAllText(first.FileName, xml, Encoding.Unicode);
        File.WriteAllText(second.FileName, xml.Replace("Guild", "Inventory"), Encoding.Unicode);
        _window.ProjectController.InterfacesPath = interfaces;
        _window.ProjectController.SurfacesPath = Path.Combine(_root, "surfaces");
        _window.ProjectController.Files = new List<SourceFile> { first, second };
        Named<TextBox>("TbInterfacesPath").Text = interfaces;
        Named<TextBox>("TbSurfacesPath").Text = _window.ProjectController.SurfacesPath;
        Call("RefreshFileList");
        Files.SelectedItem = first;
        Check(_window.OpenDocuments.Count == 1 && !Button("BtnCommit").IsEnabled, "Opening a file starts clean");
        Check(Named<Canvas>("DialogCanvas").Width == 640 && Named<Canvas>("DialogCanvas").Height == 420, "Preview uses dialog dimensions");
        var documentA = _window.OpenDocuments[0];
        Editor.Document.Insert(Editor.Document.TextLength, "\n<!-- edit A -->");
        Check(Button("BtnCommit").IsEnabled && Button("BtnCancel").IsEnabled && documentA.Title.EndsWith(" *"), "Editing activates fixed save/cancel actions");
        Files.SelectedItem = second;
        Check(_window.OpenDocuments.Count == 2 && !Button("BtnCommit").IsEnabled && Button("BtnSaveAll").IsEnabled, "Per-tab dirty state, including duplicate short names");
        Check(File.ReadAllText(first.FileName) == xml, "Switching tabs never writes to disk");
        Tabs.SelectedItem = documentA;
        Check(Editor.Text.Contains("edit A"), "Unsaved text survives tab switch");
        Editor.Document.UndoStack.Undo();
        Check(!documentA.IsDirty && !Button("BtnCommit").IsEnabled, "Undo to saved content clears dirty state");
        Editor.Document.UndoStack.Redo();
        Click("BtnCancel");
        Check(Editor.Text == xml && !documentA.IsDirty && !Button("BtnCancel").IsEnabled, "Cancel restores the saved snapshot");
        var documentB = _window.OpenDocuments[1];
        documentA.Document.Insert(documentA.Document.TextLength, "\n<!-- saved A -->");
        documentB.Document.Insert(documentB.Document.TextLength, "\n<!-- saved B -->");
        Click("BtnSaveAll");
        Check(_window.OpenDocuments.All(document => !document.IsDirty), "Save All marks every successful document clean");
        Check(File.ReadAllText(first.FileName).Contains("saved A") && File.ReadAllText(second.FileName).Contains("saved B"), "Save All writes each tab to its own path");
        Check(File.ReadAllBytes(first.FileName).Take(2).SequenceEqual(new byte[] { 255, 254 }), "Saving preserves UTF-16LE encoding");
        documentA.Document.Insert(documentA.Document.TextLength, "\n<!-- after save -->");
        Click("BtnCancel");
        Check(Editor.Text.Contains("saved A") && !Editor.Text.Contains("after save"), "Cancel uses the newest saved snapshot");
        Named<TextBox>("TxtSearch").Text = "DIALOG.XML";
        Check(Files.Items.Count == 2 && _window.OpenDocuments.Count == 2, "Case-insensitive filtering keeps tabs open");
        var invalidXml = "<DIALOG>";
        Editor.Text = invalidXml;
        Call("RefreshPreview");
        Check(_window.Diagnostics.Count == 1 && Named<Canvas>("DialogCanvas").Children.Count == 0, "Malformed XML clears stale preview and reports an error");
        Click("BtnCancel");
        Check(_window.Diagnostics.Count == 0, "Fixing XML clears stale errors");
        Editor.Text = ResourceXml("not-found.tga");
        Call("RefreshPreview");
        Check(_window.Diagnostics.Count == 1 && Named<Expander>("ConsolePanel").IsExpanded, "Missing resources open the console");
        WritePng(Path.Combine(_window.ProjectController.SurfacesPath, "not-found.png"));
        ClickRefresh();
        Check(_window.Diagnostics.Count == 0, "Rechecking sees newly supplied fallback images");
        File.Delete(Path.Combine(_window.ProjectController.SurfacesPath, "not-found.png"));
        ClickRefresh();
        Check(_window.Diagnostics.Count == 1, "Rechecking detects deleted fallback images");
        Click("BtnCancel");
    }

    private static void SidebarAndZoomTests() {
        Call("SetSidebarPinned", true);
        Layout(1440, 860);
        var width = Named<ColumnDefinition>("SidebarColumn").ActualWidth;
        Call("SetSidebarPinned", false);
        Check(Named<ColumnDefinition>("SidebarColumn").Width.Value == 0 && Named<Border>("SidebarPanel").Visibility == Visibility.Collapsed, "Unpin frees the sidebar width");
        Call("ShowSidebarFlyout");
        Layout(1440, 860);
        Check(Named<Border>("SidebarPanel").ActualWidth > 0 && Named<Border>("SidebarPanel").Visibility == Visibility.Visible, "Unpinned sidebar opens as an overlay");
        Call("HideSidebarFlyout");
        Call("SetSidebarPinned", true);
        Check(Math.Abs(Named<ColumnDefinition>("SidebarColumn").Width.Value - width) < 1, "Pin restores sidebar width");
        Call("SetZoom", 100.0);
        Check(Named<ScaleTransform>("PreviewScale").ScaleX == 4, "Zoom maximum is 400 percent");
        Call("SetZoom", 0.001);
        Check(Named<ScaleTransform>("PreviewScale").ScaleX == 0.1, "Zoom minimum is 10 percent");
        Call("ZoomReset_OnClick", null, new RoutedEventArgs());
        Check(Named<ScaleTransform>("PreviewScale").ScaleX == 1, "1:1 resets zoom");
        Call("ZoomFit_OnClick", null, new RoutedEventArgs());
        Check(Named<ScaleTransform>("PreviewScale").ScaleX <= 1.1, "Fit accounts for available preview area");
    }

    private static void CloseTests() {
        var active = (OpenDocument)Tabs.SelectedItem;
        active.Document.Insert(active.Document.TextLength, "\n<!-- close test -->");
        _confirmation = MessageBoxResult.Cancel;
        Call("CloseDocument", active);
        Check(_window.OpenDocuments.Contains(active) && active.IsDirty, "Cancel closing keeps dirty tab");
        var cancel = new CancelEventArgs();
        Call("Window_OnClosing", null, cancel);
        Check(cancel.Cancel, "Cancel exit preserves the editing session");
        var originalPath = active.SourceFile.FileName;
        active.SourceFile.FileName = Path.Combine(_root, "nonexistent", "cannot-save.xml");
        _confirmation = MessageBoxResult.Yes;
        Call("CloseDocument", active);
        Check(_errorCount == 1 && active.IsDirty && _window.OpenDocuments.Contains(active), "Failed save cannot close or mark the tab clean");
        cancel = new CancelEventArgs();
        Call("Window_OnClosing", null, cancel);
        Check(cancel.Cancel, "Failed Save All prevents application exit");
        active.SourceFile.FileName = originalPath;
        Call("CloseDocument", active);
        Check(!_window.OpenDocuments.Contains(active) && File.ReadAllText(originalPath).Contains("close test"), "Save and close writes the requested file");
        var remaining = _window.OpenDocuments.Single();
        var saved = File.ReadAllText(remaining.SourceFile.FileName);
        remaining.Document.Insert(remaining.Document.TextLength, "\n<!-- discard -->");
        _confirmation = MessageBoxResult.No;
        Call("CloseDocument", remaining);
        Check(_window.OpenDocuments.Count == 0 && File.ReadAllText(remaining.SourceFile.FileName) == saved, "Discard and close leaves disk untouched");
        Check(Editor.IsReadOnly && !Button("BtnCommit").IsEnabled && Named<StackPanel>("EditorEmpty").Visibility == Visibility.Visible, "Last closed tab resets editor and actions");
    }

    private static void ClickRefresh() { Call("RefreshPreview_OnClick", null, new RoutedEventArgs()); }
    private static void WritePng(string path) {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen()) { context.DrawRectangle(Brushes.Teal, null, new Rect(0, 0, 32, 32)); }
        var bitmap = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(path)) encoder.Save(stream);
    }
    private static void Capture(string name, bool dark, int width, int height) {
        Call("ApplyTheme", dark);
        Layout(width, height);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render((Visual)_window.Content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(Path.Combine(_root, name))) encoder.Save(stream);
        Check(Named<Border>("SidebarPanel").ActualWidth > 100 && Named<ScrollViewer>("PreviewScroll").ActualWidth >= 300, "Layout renders at " + width + "x" + height + (dark ? " dark" : " light"));
    }
}
