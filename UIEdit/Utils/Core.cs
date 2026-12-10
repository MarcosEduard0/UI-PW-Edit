using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FreeImageAPI;
using Color = System.Windows.Media.Color;

namespace UIEdit.Utils {
    public class Core {
        [DllImport("kernel32.dll")]
        public static extern bool SetProcessWorkingSetSize(IntPtr handle, int minimumWorkingSetSize, int maximumWorkingSetSize);

        public static void ClearMemory() {
            GC.Collect();
            SetProcessWorkingSetSize(System.Diagnostics.Process.GetCurrentProcess().Handle, -1, -1);
        }

        public static event Action<string, string> ImageLoadFailed;

        private const long ImageCacheLimit = 64L * 1024 * 1024;
        private const int ImageCacheCountLimit = 256;
        private static readonly object ImageCacheLock = new object();
        private static readonly Dictionary<string, CachedImage> ImageCache = new Dictionary<string, CachedImage>(StringComparer.OrdinalIgnoreCase);
        private static readonly LinkedList<string> ImageCacheOrder = new LinkedList<string>();
        private static long _imageCacheBytes;

        private sealed class CachedImage {
            public BitmapSource Source;
            public long Length;
            public DateTime LastWriteTimeUtc;
            public long Bytes;
            public LinkedListNode<string> Node;
        }

        public static void ClearImageCache() {
            lock (ImageCacheLock) {
                ImageCache.Clear();
                ImageCacheOrder.Clear();
                _imageCacheBytes = 0;
            }
        }

        private static void RemoveCachedImage(string path) {
            var entry = ImageCache[path];
            _imageCacheBytes -= entry.Bytes;
            ImageCacheOrder.Remove(entry.Node);
            ImageCache.Remove(path);
        }

        private static BitmapSource FindCachedImage(FileInfo file) {
            lock (ImageCacheLock) {
                CachedImage entry;
                if (!ImageCache.TryGetValue(file.FullName, out entry)) return null;
                if (entry.Length != file.Length || entry.LastWriteTimeUtc != file.LastWriteTimeUtc) {
                    RemoveCachedImage(file.FullName);
                    return null;
                }
                ImageCacheOrder.Remove(entry.Node);
                ImageCacheOrder.AddLast(entry.Node);
                return entry.Source;
            }
        }

        private static void CacheImage(FileInfo file, BitmapSource source) {
            var bytes = (long)source.PixelWidth * source.PixelHeight * 4;
            if (bytes > ImageCacheLimit) return;
            lock (ImageCacheLock) {
                if (ImageCache.ContainsKey(file.FullName)) RemoveCachedImage(file.FullName);
                while (ImageCache.Count >= ImageCacheCountLimit || _imageCacheBytes + bytes > ImageCacheLimit)
                    RemoveCachedImage(ImageCacheOrder.First.Value);
                ImageCache.Add(file.FullName, new CachedImage { Source = source, Length = file.Length,
                    LastWriteTimeUtc = file.LastWriteTimeUtc, Bytes = bytes, Node = ImageCacheOrder.AddLast(file.FullName) });
                _imageCacheBytes += bytes;
            }
        }

        public static bool IsIgnoredPreviewResource(string fileName) {
            return fileName != null && fileName.EndsWith(".gfx", StringComparison.OrdinalIgnoreCase);
        }

        public static string GetPreviewImagePath(string fileName) {
            if (File.Exists(fileName)) return fileName;
            var extension = Path.GetExtension(fileName);
            if (string.Equals(extension, ".dds", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".tga", StringComparison.OrdinalIgnoreCase)) {
                var fallback = Path.ChangeExtension(fileName, ".png");
                if (File.Exists(fallback)) return fallback;
            }
            return fileName;
        }

        public static ImageSource GetImageSourceFromFileName(string fileName) {
            if (IsIgnoredPreviewResource(fileName)) return null;
            if (string.IsNullOrEmpty(fileName)) return new BitmapImage();
            return LoadImage(fileName) ?? ErrorImage();
        }

        private static BitmapSource LoadImage(string fileName) {
            try {
                var path = Path.GetFullPath(GetPreviewImagePath(fileName));
                var file = new FileInfo(path);
                if (!file.Exists) throw new FileNotFoundException("Imagem não encontrada.", fileName);
                var cached = FindCachedImage(file);
                if (cached != null) return cached;
                BitmapSource source;
                var extension = file.Extension;
                using (var stream = File.OpenRead(path)) {
                    if (string.Equals(extension, ".tga", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(extension, ".dds", StringComparison.OrdinalIgnoreCase)) {
                        source = DecodeNativeImage(stream);
                    } else {
                        var image = new BitmapImage();
                        image.BeginInit();
                        image.CacheOption = BitmapCacheOption.OnLoad;
                        image.StreamSource = stream;
                        image.EndInit();
                        image.Freeze();
                        source = image;
                    }
                }
                CacheImage(file, source);
                return source;
            } catch (Exception error) {
                var failureHandler = ImageLoadFailed;
                if (failureHandler != null) failureHandler(fileName, "Não foi possível carregar a imagem: " + error.Message);
                return null;
            }
        }

        private static BitmapSource DecodeNativeImage(Stream stream) {
            var image = FreeImage.LoadFromStream(stream);
            if (image.IsNull) throw new IOException("Formato de imagem inválido ou não suportado.");
            try {
                if (FreeImage.GetBPP(image) != 32) {
                    var converted = FreeImage.ConvertTo32Bits(image);
                    if (converted.IsNull) throw new IOException("Não foi possível decodificar os pixels da imagem.");
                    FreeImage.Unload(image);
                    image = converted;
                }
                var width = checked((int)FreeImage.GetWidth(image));
                var height = checked((int)FreeImage.GetHeight(image));
                var stride = checked((int)FreeImage.GetPitch(image));
                var pixels = new byte[checked(stride * height)];
                // FreeImage scanlines are bottom-up; WPF expects the first row at the top.
                for (var y = 0; y < height; y++)
                    Marshal.Copy(FreeImage.GetScanLine(image, height - y - 1), pixels, y * stride, stride);
                var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
                source.Freeze();
                return source;
            } finally {
                FreeImage.Unload(image);
            }
        }

        private static BitmapSource ErrorImage() {
            using (var memory = new MemoryStream()) {
                Properties.Resources.errorpic.Save(memory, ImageFormat.Png);
                memory.Position = 0;
                var bitmapImage = new BitmapImage();
                bitmapImage.BeginInit();
                bitmapImage.StreamSource = memory;
                bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                bitmapImage.EndInit();
                bitmapImage.Freeze();
                return bitmapImage;
            }
        }

        public static ImageSource TrueStretchImage(string fileName, double targetWidth, double targetHeight) {
            if (IsIgnoredPreviewResource(fileName)) return null;
            if (string.IsNullOrEmpty(fileName)) return new BitmapImage();
            if (targetWidth == 0 || targetHeight == 0) return new BitmapImage();
            var loadedImage = LoadImage(fileName);
            if (loadedImage == null) return ErrorImage();
            var targetImage = new BitmapImage();
            using (var sourceImage = ToDrawingBitmap(loadedImage))
            using (var img = new Bitmap((int) targetWidth, (int) targetHeight)) {
                using (var g = Graphics.FromImage(img)) {
                    var topLeftAngle = new Rectangle(0, 0, sourceImage.Width / 2, sourceImage.Height / 2 + 1);
                    var topRightAngle = new Rectangle(sourceImage.Width / 2, 0, sourceImage.Width / 2, sourceImage.Height / 2);
                    var bottomLeftAngle = new Rectangle(0, sourceImage.Height / 2, sourceImage.Width / 2, sourceImage.Height / 2);
                    var bottomRighttAngle = new Rectangle(sourceImage.Width / 2, sourceImage.Height / 2, sourceImage.Width / 2, sourceImage.Height / 2);
                    var dstTopLeftAngle = topLeftAngle;
                    var dstTopRightAngle = new Rectangle((int) targetWidth - sourceImage.Width / 2, 0, sourceImage.Width / 2, sourceImage.Height / 2);
                    var dstBottomLeftAngle = new Rectangle(0, (int) targetHeight - sourceImage.Height / 2, sourceImage.Width / 2, sourceImage.Height / 2);
                    var dstBottomRightAngle = new Rectangle((int) targetWidth - sourceImage.Width / 2, (int) targetHeight - sourceImage.Height / 2, sourceImage.Width / 2, sourceImage.Height / 2);

                    g.DrawImage(sourceImage, dstTopLeftAngle, topLeftAngle, GraphicsUnit.Pixel);
                    g.DrawImage(sourceImage, dstTopRightAngle, topRightAngle, GraphicsUnit.Pixel);
                    g.DrawImage(sourceImage, dstBottomLeftAngle, bottomLeftAngle, GraphicsUnit.Pixel);
                    g.DrawImage(sourceImage, dstBottomRightAngle, bottomRighttAngle, GraphicsUnit.Pixel);

                    using (var topTextureImg = new Bitmap(1, sourceImage.Height == 1 ? 1 : sourceImage.Height / 2)) {
                        using (var tg = Graphics.FromImage(topTextureImg)) {
                            tg.DrawImage(
                                sourceImage,
                                new Rectangle(0, 0, 1, sourceImage.Height / 2),
                                new Rectangle(sourceImage.Width / 2, 0, sourceImage.Width / 2 + sourceImage.Width % 2, sourceImage.Height / 2),
                                GraphicsUnit.Pixel
                            );
                        }
                        var topBorderRect = new Rectangle(sourceImage.Width / 2, 0, (int) targetWidth - sourceImage.Width + 2, sourceImage.Height / 2);
                        using (var topBrush = new TextureBrush(topTextureImg)) g.FillRectangle(topBrush, topBorderRect);
                    }

                    using (var bottomTextureImg = new Bitmap(1, sourceImage.Height == 1 ? 1 : sourceImage.Height / 2)) {
                        using (var tg = Graphics.FromImage(bottomTextureImg)) {
                            tg.DrawImage(
                                sourceImage,
                                new Rectangle(0, 0, 1, sourceImage.Height / 2),
                                new Rectangle(sourceImage.Width / 2, sourceImage.Height / 2, 1, sourceImage.Height / 2),
                                GraphicsUnit.Pixel
                            );
                        }
                        for (var x = sourceImage.Width / 2; x < (int) targetWidth - sourceImage.Width / 2; x++) {
                            var bottomBorderRect = new Rectangle(x, (int) targetHeight - sourceImage.Height / 2, 1, sourceImage.Height / 2);
                            g.DrawImage(bottomTextureImg, bottomBorderRect);
                        }
                    }

                    using (var leftTextureImg = new Bitmap(sourceImage.Width == 1 ? 1 : sourceImage.Width / 2, 1)) {
                        using (var tg = Graphics.FromImage(leftTextureImg)) {
                            tg.DrawImage(
                                sourceImage,
                                new Rectangle(0, 0, sourceImage.Width / 2, 1),
                                new Rectangle(0, sourceImage.Height / 2, sourceImage.Width / 2, sourceImage.Height / 2 + 1),
                                GraphicsUnit.Pixel
                            );
                        }
                        var leftBorderRect = new Rectangle(0, sourceImage.Height / 2, sourceImage.Width / 2, (int) targetHeight - sourceImage.Height);
                        using (var leftBrush = new TextureBrush(leftTextureImg)) g.FillRectangle(leftBrush, leftBorderRect);
                    }

                    using (var rightTextureImg = new Bitmap(sourceImage.Width == 1 ? 1 : sourceImage.Width / 2, 1)) {
                        using (var tg = Graphics.FromImage(rightTextureImg)) {
                            tg.DrawImage(
                                sourceImage,
                                new Rectangle(0, 0, sourceImage.Width / 2, 1),
                                new Rectangle(sourceImage.Width / 2, sourceImage.Height / 2, sourceImage.Width / 2, sourceImage.Height / 2),
                                GraphicsUnit.Pixel
                            );
                        }
                        for (var y = sourceImage.Height / 2; y < (int) targetHeight - sourceImage.Height / 2; y++) {
                            var rightBorderRect = new Rectangle((int) targetWidth - sourceImage.Width / 2, y, sourceImage.Width / 2, 1);
                            g.DrawImage(rightTextureImg, rightBorderRect);
                        }
                    }
                }
                using (var ms = new MemoryStream()) {
                    img.Save(ms, ImageFormat.Png);
                    ms.Position = 0;
                    targetImage.BeginInit();
                    targetImage.StreamSource = ms;
                    targetImage.CacheOption = BitmapCacheOption.OnLoad;
                    targetImage.EndInit();
                    ms.Close();
                }
                return targetImage;
            }
        }

        private static Bitmap ToDrawingBitmap(BitmapSource source) {
            if (source.Format != PixelFormats.Bgra32)
                source = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            var bitmap = new Bitmap(source.PixelWidth, source.PixelHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try {
                var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height),
                    ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                try { source.CopyPixels(Int32Rect.Empty, data.Scan0, checked(data.Stride * bitmap.Height), data.Stride); }
                finally { bitmap.UnlockBits(data); }
                return bitmap;
            } catch {
                bitmap.Dispose();
                throw;
            }
        }

        public static SolidColorBrush GetColorBrushFromString(string color) {
            if (color == null) return new SolidColorBrush(Colors.Transparent);
            var ret = new SolidColorBrush();
            var dyes = color.Split(new[] { "," }, StringSplitOptions.RemoveEmptyEntries);
            byte alfa, r, g, b;
            Byte.TryParse(dyes[3], NumberStyles.Integer, Thread.CurrentThread.CurrentCulture, out alfa);
            Byte.TryParse(dyes[0], NumberStyles.Integer, Thread.CurrentThread.CurrentCulture, out r);
            Byte.TryParse(dyes[1], NumberStyles.Integer, Thread.CurrentThread.CurrentCulture, out g);
            Byte.TryParse(dyes[2], NumberStyles.Integer, Thread.CurrentThread.CurrentCulture, out b);
            ret.Color = dyes.Length == 4 
                ? Color.FromArgb(alfa, r, g, b) 
                : Colors.White;
            return ret;
        }
    }
}
