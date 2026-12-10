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
    private static int _confirmationCount;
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
            _window.ShowActivated = false;
            _window.ShowInTaskbar = false;
            _window.Left = -32000;
            _window.Top = -32000;
            _window.Show(); // Off-screen HWND lets WPF propagate layout/scroll changes normally.
            typeof(MainWindow).GetProperty("ConfirmChanges", PrivateInstance).SetValue(_window,
                new Func<string, string, MessageBoxResult>(delegate { _confirmationCount++; return _confirmation; }), null);
            typeof(MainWindow).GetProperty("ReportOperationError", PrivateInstance).SetValue(_window,
                new Action<string, Exception>(delegate { _errorCount++; }), null);
            Check(!Button("BtnCommit").IsEnabled && !Button("BtnCancel").IsEnabled && !Button("BtnSaveAll").IsEnabled, "Startup actions disabled");
            Check(Editor.IsReadOnly, "Empty editor is read-only");
            ThemeTests();
            LabelSizingTests();
            XmlAmpersandTests();
            DiagnosticsTests();
            IgnoredGfxTests();
            EditingTests();
            PreviewTabsTests();
            SidebarAndZoomTests();
            TabOverflowTests();
            Capture("dark.png", true, 1440, 860);
            Capture("light.png", false, 1440, 860);
            Capture("compact.png", true, 1020, 640);
            Editor.Text = ResourceXml("missing-image.tga");
            Call("RefreshPreview");
            Capture("dark-editing-errors.png", true, 1440, 860);
            Click("BtnCancel");
            CloseTests();
            CloseAllTabsTests();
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
        _window.Width = width;
        _window.Height = height;
        _window.UpdateLayout();
        _window.Dispatcher.Invoke(DispatcherPriority.ContextIdle, new Action(delegate { }));
        _window.UpdateLayout();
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

    private static void XmlAmpersandTests() {
        var surfaces = Path.Combine(_root, "surfaces");
        var imageFolder = Path.Combine(surfaces, "系统", "跨服匹配系统&活动");
        Directory.CreateDirectory(imageFolder);
        var imagePath = Path.Combine(imageFolder, "sample.png");
        WritePng(imagePath);
        var text = "<DIALOG Name='Win & Preview' Width=\"320\" Height=\"200\">\n" +
            "<IMAGEPICTURE Name='Image' Width='32' Height='32'><Resource><FreeImage FileName='系统\\跨服匹配系统&活动\\sample.png'/></Resource></IMAGEPICTURE>\n" +
            "<LABEL Name='Caption'><Text String=\"HP & MP &amp; &lt; &gt; &quot; &apos; &#38; &#x26; &amp;amp;\" FontSize='12' Color='255,255,255,255'/></LABEL>\n</DIALOG>";
        var source = new SourceFile { FileName = Path.Combine(_root, "ampersands.xml"), ProjectPath = _root };
        File.WriteAllText(source.FileName, text, Encoding.Unicode);
        var before = File.ReadAllBytes(source.FileName);
        var project = new ProjectController();
        var editorText = project.GetSourceFileContent(source);
        Check(editorText == text, "Editor retains original raw ampersands and existing XML entities");
        var layout = new LayoutController();
        var error = layout.Parse(editorText, surfaces);
        if (error != null) throw error;
        Check(layout.Dialog.Name == "Win & Preview" && layout.Dialog.ImagePictures.Single().FileName == imagePath,
            "Preview resolves literal ampersands in double- and single-quoted attributes");
        Check(layout.Dialog.Labels.Single().Text == "HP & MP & < > \" ' & & &amp;",
            "Existing named and numeric entities keep their original XML meaning");
        Check(PreviewDiagnostics.Inspect(editorText, surfaces, source.ShortFileName).Count == 0,
            "Diagnostics finds an image inside a real folder containing an ampersand");
        var canvas = new Canvas { Width = 320, Height = 200 };
        layout.RefreshLayout(canvas);
        var renderedImage = canvas.Children.OfType<Image>().Single(image => (string)image.ToolTip == "Image");
        Check(renderedImage.Source is BitmapSource && ((BitmapSource)renderedImage.Source).PixelWidth == 32,
            "Preview loads image pixels from an ampersand-containing path");
        Check(before.SequenceEqual(File.ReadAllBytes(source.FileName)), "Preview parsing does not rewrite the source XML");
        var editedText = editorText.Replace("320", "321");
        project.SaveSourceFileContent(source, editedText);
        Check(File.ReadAllText(source.FileName) == editedText,
            "Saving an unrelated edit preserves raw ampersands and existing entities");

        var folderXml = "<DIALOG Name='Folder' Width='112' Height='76'><CTRLFOLDER Name='Info' DialogFile='other.xml'>" +
            "<ButtonInfo ButtonFoldImg='version02\\系统\\跨服匹配系统&活动\\normal.tga'/></CTRLFOLDER></DIALOG>";
        Check(layout.Parse(folderXml, surfaces) == null && PreviewDiagnostics.Inspect(folderXml, surfaces, "folder.xml").Count == 0,
            "Raw ampersands in CTRLFOLDER image attributes no longer break XML reading");
        var malformed = "<DIALOG Name='A & B'>\n<LABEL Name='Wrong'></DIALOG>";
        var diagnostics = PreviewDiagnostics.Inspect(malformed, surfaces, "invalid.xml");
        Check(diagnostics.Count == 1 && diagnostics[0].Line == 2 && diagnostics[0].Message.StartsWith("XML inválido:"),
            "Structural XML errors are still reported on the original line");
        Check(PreviewDiagnostics.Inspect("<DIALOG Name='&unknown;'/>", surfaces, "unknown.xml").Single().Message.StartsWith("XML inválido:"),
            "Undeclared entity references remain XML errors");
        Check(PreviewDiagnostics.Inspect("<DIALOG Name='&#0;'/>", surfaces, "invalid-char.xml").Single().Message.StartsWith("XML inválido:"),
            "Invalid numeric XML character references remain errors");

        var metadataXml = "<DIALOG Name='A & B'><!-- \"raw & comment\" --><?tool value='raw & data'?><![CDATA[\"raw & text\"]]></DIALOG>";
        var factory = typeof(Core).Assembly.GetType("UIEdit.Utils.PreviewXml").GetMethod("CreateReader");
        using (var reader = (System.Xml.XmlReader)factory.Invoke(null, new object[] { metadataXml })) {
            var document = System.Xml.Linq.XDocument.Load(reader);
            Check(document.Root.Nodes().OfType<System.Xml.Linq.XComment>().Single().Value == " \"raw & comment\" "
                && document.Root.Nodes().OfType<System.Xml.Linq.XProcessingInstruction>().Single().Data == "value='raw & data'"
                && document.Root.Nodes().OfType<System.Xml.Linq.XCData>().Single().Value == "\"raw & text\"",
                "Comments, processing instructions and CDATA are left intact");
        }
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

    private static void IgnoredGfxTests() {
        var surfaces = Path.Combine(_root, "surfaces");
        var gfxPath = Path.Combine(surfaces, "ignored.GfX");
        File.WriteAllText(gfxPath, "Effect data, not a bitmap.");
        var gfxXml = "<DIALOG Name=\"GfxTest\" Width=\"320\" Height=\"200\">" +
            "<IMAGEPICTURE Name=\"Effect\" Width=\"16\" Height=\"16\"><Resource><Gfx FileName=\"ignored.GfX\"/></Resource></IMAGEPICTURE>" +
            "<LABEL Name=\"Caption\"><Text String=\"Visible text\" FontSize=\"12\" Color=\"255,255,255,255\"/></LABEL></DIALOG>";
        Check(PreviewDiagnostics.Inspect(gfxXml, null, "gfx.xml").Count == 0,
            "GFX-only resources produce no surfaces-path warning");
        var missingGfxXml = gfxXml.Replace("ignored.GfX", "missing.gfx");
        Check(PreviewDiagnostics.Inspect(missingGfxXml, surfaces, "gfx.xml").Count == 0,
            "Missing GFX resources are silently ignored");
        var mixedXml = gfxXml.Replace("</DIALOG>",
            "<IMAGEPICTURE Name=\"MissingTexture\"><Resource><FreeImage FileName=\"missing-texture.tga\"/></Resource></IMAGEPICTURE></DIALOG>");
        var diagnostics = PreviewDiagnostics.Inspect(mixedXml, surfaces, "gfx.xml");
        Check(diagnostics.Count == 1 && diagnostics[0].ResourcePath.EndsWith("missing-texture.tga", StringComparison.Ordinal),
            "Real missing texture errors remain visible alongside ignored GFX");
        var failures = new List<string>();
        Action<string, string> handler = delegate(string path, string message) { failures.Add(path); };
        Core.ImageLoadFailed += handler;
        try {
            Check(Core.GetImageSourceFromFileName(gfxPath) == null && Core.TrueStretchImage(gfxPath, 32, 32) == null
                && Core.GetImageSourceFromFileName(Path.Combine(surfaces, "missing.gfx")) == null,
                "GFX images and frames are skipped without error placeholders");
            var layout = new LayoutController();
            var error = layout.Parse(gfxXml, surfaces);
            if (error != null) throw error;
            var canvas = new Canvas { Width = 320, Height = 200 };
            layout.RefreshLayout(canvas);
            Check(canvas.Children.OfType<Image>().Single(image => (string)image.ToolTip == "Effect").Source == null
                && canvas.Children.OfType<TextBlock>().Any(text => text.Text == "Visible text"),
                "Preview omits the GFX and continues rendering the other controls");
            Check(failures.Count == 0, "Ignored GFX never raises image-loading errors");
        } finally { Core.ImageLoadFailed -= handler; }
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

    private static SourceFile NewTabFixture(string name) {
        var folder = Path.Combine(_root, "interfaces", "tab-tests");
        Directory.CreateDirectory(folder);
        var file = new SourceFile { FileName = Path.Combine(folder, name), ProjectPath = _window.ProjectController.InterfacesPath };
        File.WriteAllText(file.FileName, "<DIALOG Name=\"TabTest\" Width=\"320\" Height=\"200\"/>", new UTF8Encoding(false));
        _window.ProjectController.Files.Add(file);
        Call("RefreshFileList");
        return file;
    }

    private static OpenDocument SelectFile(SourceFile file) {
        Files.SelectedItem = file;
        return (OpenDocument)Tabs.SelectedItem;
    }

    private static void PreviewTabsTests() {
        var originalDocuments = _window.OpenDocuments.ToList();
        Named<TextBox>("TxtSearch").Text = "";
        var first = NewTabFixture("preview-a.xml");
        var second = NewTabFixture("preview-b.xml");
        var third = NewTabFixture("preview-c.xml");
        var preview = SelectFile(first);
        Check(preview.IsPreview && !preview.IsDirty && _window.OpenDocuments.Count == originalDocuments.Count + 1,
            "Opening a clean file adds one temporary preview tab");
        preview = SelectFile(second);
        Check(preview.SourceFile == second && preview.IsPreview && !_window.OpenDocuments.Any(document => document.SourceFile == first)
            && _window.OpenDocuments.Count == originalDocuments.Count + 1, "Browsing replaces the previous preview instead of accumulating tabs");
        Tabs.SelectedItem = originalDocuments[0];
        Check(ReferenceEquals(SelectFile(second), preview) && _window.OpenDocuments.Count == originalDocuments.Count + 1,
            "Revisiting an open file reuses its existing tab");

        var absent = new SourceFile { FileName = Path.Combine(_root, "interfaces", "missing-tab.xml"), ProjectPath = _window.ProjectController.InterfacesPath };
        _window.ProjectController.Files.Add(absent);
        Call("RefreshFileList");
        var previousText = Editor.Text;
        SelectFile(absent);
        Check(Tabs.SelectedItem == preview && Editor.Text == previousText && _window.OpenDocuments.Contains(preview),
            "Failure to open another file preserves the current preview and editor text");
        var originalBytes = File.ReadAllBytes(second.FileName);
        Call("SaveDocument", preview);
        Check(!preview.IsPreview && originalBytes.SequenceEqual(File.ReadAllBytes(second.FileName)),
            "Saving an unchanged preview keeps the tab without rewriting the file");
        var edited = SelectFile(third);
        edited.Document.Insert(edited.Document.TextLength, "\n<!-- edited -->");
        Check(!edited.IsPreview && edited.IsDirty, "The first edit makes a preview tab permanent");
        edited.Document.UndoStack.Undo();
        Check(!edited.IsPreview && !edited.IsDirty, "Undo to clean content does not turn an edited tab back into a preview");
        edited.Document.Insert(edited.Document.TextLength, "\n<!-- cancel -->");
        Click("BtnCancel");
        Check(!edited.IsPreview && !edited.IsDirty, "Cancel restores text while keeping an edited tab open");
        var lastPreview = SelectFile(first);
        Check(lastPreview.IsPreview && _window.OpenDocuments.Count(document => document.IsPreview) == 1
            && _window.OpenDocuments.Contains(preview) && _window.OpenDocuments.Contains(edited),
            "A new preview preserves previously saved or edited tabs");
        Layout(1440, 860);
        var container = (TabItem)Tabs.ItemContainerGenerator.ContainerFromItem(lastPreview);
        Check(VisualChildren<TextBlock>(container).Any(text => text.Text == lastPreview.Title && text.FontStyle == FontStyles.Italic),
            "Temporary preview tabs are displayed in italics");
        Capture("preview-tab.png", true, 1440, 860);
        var mouse = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
            Environment.TickCount, System.Windows.Input.MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent, Source = container };
        Call("DocumentTabs_OnMouseDoubleClick", Tabs, mouse);
        Check(!lastPreview.IsPreview, "Double clicking a tab keeps it open without editing");
        var listFile = NewTabFixture("preview-list.xml");
        var listPreview = SelectFile(listFile);
        var replacement = new SourceFile { FileName = listFile.FileName, ProjectPath = listFile.ProjectPath };
        _window.ProjectController.Files[_window.ProjectController.Files.IndexOf(listFile)] = replacement;
        Call("RefreshFileList");
        Files.ScrollIntoView(replacement);
        Layout(1440, 860);
        var listContainer = (ListBoxItem)Files.ItemContainerGenerator.ContainerFromItem(replacement);
        var listMouse = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
            Environment.TickCount, System.Windows.Input.MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent, Source = listContainer };
        Call("LbDialogsOnMouseDoubleClick", Files, listMouse);
        Check(!listPreview.IsPreview && !listPreview.IsDirty, "Double clicking a file keeps its preview even after refreshing the source list");
        foreach (var document in _window.OpenDocuments.Except(originalDocuments).ToList()) Call("CloseDocument", document);
        foreach (var file in new[] { first, second, third, absent, replacement }) _window.ProjectController.Files.Remove(file);
        Tabs.SelectedItem = originalDocuments[0];
        Named<TextBox>("TxtSearch").Text = "DIALOG.XML";
    }

    private static System.Collections.Generic.IEnumerable<T> VisualChildren<T>(DependencyObject parent) where T : DependencyObject {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T) yield return (T)child;
            foreach (var descendant in VisualChildren<T>(child)) yield return descendant;
        }
    }

    private static Rect BoundsIn(FrameworkElement child, Visual parent) {
        return child.TransformToAncestor(parent).TransformBounds(new Rect(0, 0, child.ActualWidth, child.ActualHeight));
    }

    private static void TabOverflowTests() {
        var originalDocuments = _window.OpenDocuments.ToList();
        var files = new List<SourceFile>();
        Named<TextBox>("TxtSearch").Text = "";
        for (var i = 0; i < 8; i++) {
            var file = NewTabFixture("many-open-tabs-horizontal-scrolling-" + i + ".xml");
            files.Add(file);
            Call("SaveDocument", SelectFile(file));
        }
        Layout(1020, 640);
        _window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate { }));
        Layout(1020, 640);
        var scroll = (ScrollViewer)Tabs.Template.FindName("TabHeaderScroll", Tabs);
        Check(scroll.ComputedHorizontalScrollBarVisibility == Visibility.Visible, "Many permanent tabs enable horizontal scrolling");
        var bar = VisualChildren<ScrollBar>(scroll).Single(item => item.Orientation == Orientation.Horizontal);
        var firstTab = (TabItem)Tabs.ItemContainerGenerator.ContainerFromIndex(0);
        Check(BoundsIn(firstTab, Tabs).Bottom <= BoundsIn(bar, Tabs).Top + 0.1,
            "The horizontal scrollbar has its own space below the tab headers");
        var root = (Visual)_window.Content;
        Check(BoundsIn(Named<TextBox>("TbSearchInText"), root).Top >= BoundsIn(Tabs, root).Bottom,
            "Tab scrolling does not overlap the search field");
        var selectedTab = (TabItem)Tabs.ItemContainerGenerator.ContainerFromItem(Tabs.SelectedItem);
        var selectedBounds = BoundsIn(selectedTab, Tabs);
        Check(selectedBounds.Left >= -0.1 && selectedBounds.Right <= Tabs.ActualWidth + 0.1,
            "The selected tab is scrolled into view");
        Capture("tabs-overflow.png", true, 1020, 640);
        foreach (var document in _window.OpenDocuments.Except(originalDocuments).ToList()) Call("CloseDocument", document);
        foreach (var file in files) _window.ProjectController.Files.Remove(file);
        Tabs.SelectedItem = originalDocuments[0];
        Named<TextBox>("TxtSearch").Text = "DIALOG.XML";
        Layout(1440, 860);
        Check(scroll.ComputedHorizontalScrollBarVisibility == Visibility.Collapsed, "The scrollbar disappears when the remaining tabs fit");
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
        var errorsBefore = _errorCount;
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
        Check(_errorCount == errorsBefore + 1 && active.IsDirty && _window.OpenDocuments.Contains(active), "Failed save cannot close or mark the tab clean");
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

    private static void CloseAllTabsTests() {
        Named<TextBox>("TxtSearch").Text = "";
        var first = NewTabFixture("close-all-a.xml");
        var second = NewTabFixture("close-all-b.xml");
        Call("SaveDocument", SelectFile(first));
        SelectFile(second);
        var prompts = _confirmationCount;
        Click("BtnCloseTabs");
        Check(_window.OpenDocuments.Count == 0 && _confirmationCount == prompts && !Button("BtnCloseTabs").IsEnabled,
            "Close Tabs closes all clean tabs without a confirmation prompt");
        var documentA = SelectFile(first);
        documentA.Document.Insert(documentA.Document.TextLength, "\n<!-- close all A -->");
        var documentB = SelectFile(second);
        documentB.Document.Insert(documentB.Document.TextLength, "\n<!-- close all B -->");
        _confirmation = MessageBoxResult.Cancel;
        Click("BtnCloseTabs");
        Check(_window.OpenDocuments.Count == 2 && documentA.IsDirty && documentB.IsDirty,
            "Cancelling Close Tabs leaves every tab and edit open");
        _confirmation = MessageBoxResult.Yes;
        var originalPath = documentB.SourceFile.FileName;
        documentB.SourceFile.FileName = Path.Combine(_root, "no-directory", "close-all.xml");
        Click("BtnCloseTabs");
        Check(_window.OpenDocuments.Count == 2 && documentB.IsDirty && !documentA.IsDirty,
            "A failed Save All keeps all tabs open, including successfully saved ones");
        documentB.SourceFile.FileName = originalPath;
        Click("BtnCloseTabs");
        Check(_window.OpenDocuments.Count == 0 && File.ReadAllText(first.FileName).Contains("close all A")
            && File.ReadAllText(second.FileName).Contains("close all B"), "Close Tabs can save all edits before closing");
        var beforeA = File.ReadAllText(first.FileName);
        var beforeB = File.ReadAllText(second.FileName);
        SelectFile(first).Document.Insert(0, "<!-- discard A -->");
        SelectFile(second).Document.Insert(0, "<!-- discard B -->");
        _confirmation = MessageBoxResult.No;
        Click("BtnCloseTabs");
        Check(_window.OpenDocuments.Count == 0 && File.ReadAllText(first.FileName) == beforeA && File.ReadAllText(second.FileName) == beforeB,
            "Close Tabs can discard edits without modifying the saved files");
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
        var root = (FrameworkElement)_window.Content;
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(Path.Combine(_root, name))) encoder.Save(stream);
        Check(Named<Border>("SidebarPanel").ActualWidth > 100 && Named<ScrollViewer>("PreviewScroll").ActualWidth >= 300, "Layout renders at " + width + "x" + height + (dark ? " dark" : " light"));
    }
}
