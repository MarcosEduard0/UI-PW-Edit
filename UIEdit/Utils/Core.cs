using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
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

        public static string GetPreviewImagePath(string fileName) {
            var extension = Path.GetExtension(fileName);
            return string.Equals(extension, ".dds", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".tga", StringComparison.OrdinalIgnoreCase)
                ? Path.ChangeExtension(fileName, ".png") : fileName;
        }

        public static ImageSource GetImageSourceFromFileName(string fileName) {
            if (string.IsNullOrEmpty(fileName)) return new BitmapImage();
            try {
                var pngFileName = GetPreviewImagePath(fileName);
                if (!File.Exists(pngFileName) && File.Exists(fileName)) {
                    using (var stream = File.OpenRead(fileName)) {
                        var image = FreeImage.LoadFromStream(stream);
                        if (image.IsNull) throw new IOException("Formato de imagem inválido ou não suportado.");
                        try {
                            if (!FreeImage.Save(FREE_IMAGE_FORMAT.FIF_PNG, image, pngFileName, FREE_IMAGE_SAVE_FLAGS.PNG_Z_NO_COMPRESSION))
                                throw new IOException("Não foi possível criar a imagem PNG para a prévia.");
                        } finally {
                            FreeImage.Unload(image);
                        }
                    }
                }
                if (File.Exists(pngFileName)) {
                    var img = new BitmapImage();
                    using (var stream = File.OpenRead(pngFileName)) {
                        img.BeginInit();
                        img.CacheOption = BitmapCacheOption.OnLoad;
                        img.StreamSource = stream;
                        img.EndInit();
                        img.Freeze();
                    }
                    return img;
                }
                var missingHandler = ImageLoadFailed;
                if (missingHandler != null) missingHandler(fileName, "Imagem não encontrada.");
            } catch (Exception error) {
                var failureHandler = ImageLoadFailed;
                if (failureHandler != null) failureHandler(fileName, "Não foi possível carregar a imagem: " + error.Message);
            }
            using (var memory = new MemoryStream()) {
                Properties.Resources.errorpic.Save(memory, ImageFormat.Png);
                memory.Position = 0;
                var bitmapImage = new BitmapImage();
                bitmapImage.BeginInit();
                bitmapImage.StreamSource = memory;
                bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                bitmapImage.EndInit();
                return bitmapImage;
            }
        }

        public static ImageSource TrueStretchImage(string fileName, double targetWidth, double targetHeight) {
            if (string.IsNullOrEmpty(fileName)) return new BitmapImage();
            if (targetWidth == 0 || targetHeight == 0) return new BitmapImage();
            var loadedImage = GetImageSourceFromFileName(fileName);
            var pngFileName = GetPreviewImagePath(fileName);
            if (!File.Exists(pngFileName)) return loadedImage;
            var targetImage = new BitmapImage();
            using (var sourceImage = Image.FromFile(pngFileName))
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
