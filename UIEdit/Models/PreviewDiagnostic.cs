namespace UIEdit.Models {
    public sealed class PreviewDiagnostic {
        public string Severity { get; set; }
        public string Message { get; set; }
        public string File { get; set; }
        public string Control { get; set; }
        public string ResourcePath { get; set; }
        public int Line { get; set; }
    }
}
