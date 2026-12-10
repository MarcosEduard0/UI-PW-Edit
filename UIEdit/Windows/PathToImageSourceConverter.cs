using System;
using System.IO;
using System.Reflection;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UIEdit.Utils;

namespace UIEdit.Windows {
    public class PathToImageSourceConverter : IValueConverter {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) {
            value = value ?? "";
            if (targetType != typeof(ImageSource))
                throw new InvalidOperationException("Target type must be System.Windows.Media.ImageSource.");

            var filePath = (string)value;
            if (!string.IsNullOrEmpty(filePath) && !Path.IsPathRooted(filePath))
                filePath = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), filePath);
            return Core.GetImageSourceFromFileName(filePath);
        }

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) {
            return new BitmapImage();
        }
    }
}
