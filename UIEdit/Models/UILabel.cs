namespace UIEdit.Models {
    public class UILabel : UIControl {
        public UILabel() {
            // WPF Auto: measure omitted dimensions from the text instead of hiding it at 0 x 0.
            Width = double.NaN;
            Height = double.NaN;
        }

        public string Text { get; set; }
        public string Color { get; set; }
        public string OutlineColor { get; set; }
        public string TextUpperColor { get; set; }
        public string TextLowerColor { get; set; }
    }
}
