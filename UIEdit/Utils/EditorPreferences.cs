using System;
using System.IO;
using System.Xml.Linq;

namespace UIEdit.Utils {
    public sealed class EditorPreferences {
        public bool DarkTheme { get; set; }
        public bool SidebarPinned { get; set; }
        private static string SettingsPath {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UIEdit", "appearance.xml"); }
        }

        public static EditorPreferences Load() {
            var preferences = new EditorPreferences { DarkTheme = true, SidebarPinned = true };
            try {
                if (File.Exists(SettingsPath)) {
                    var root = XDocument.Load(SettingsPath).Root;
                    preferences.DarkTheme = (bool?)root.Attribute("dark") ?? true;
                    preferences.SidebarPinned = (bool?)root.Attribute("sidebarPinned") ?? true;
                }
            } catch (Exception error) {
                System.Diagnostics.Trace.WriteLine("Não foi possível ler as preferências: " + error.Message);
            }
            return preferences;
        }

        public void Save() {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
            new XDocument(new XElement("appearance", new XAttribute("dark", DarkTheme),
                new XAttribute("sidebarPinned", SidebarPinned))).Save(SettingsPath);
        }
    }
}
