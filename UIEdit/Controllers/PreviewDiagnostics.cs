using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using UIEdit.Models;
using UIEdit.Utils;

namespace UIEdit.Controllers {
    public static class PreviewDiagnostics {
        // Inspect every resource, including hover/pressed images not drawn in the preview.
        public static List<PreviewDiagnostic> Inspect(string text, string surfacesPath, string file) {
            var result = new List<PreviewDiagnostic>();
            XDocument xml;
            try {
                using (var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings {
                    DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null
                })) {
                    xml = XDocument.Load(reader, LoadOptions.SetLineInfo);
                }
            } catch (XmlException error) {
                result.Add(new PreviewDiagnostic { Severity = "Erro", File = file, Line = error.LineNumber,
                    Message = "XML inválido: " + error.Message });
                return result;
            }

            var resources = xml.Descendants().Where(node => node.Attribute("FileName") != null
                && !Core.IsIgnoredPreviewResource(node.Attribute("FileName").Value)
                && node.Ancestors().Any(parent => parent.Name.LocalName == "Resource")).ToList();
            if (resources.Count > 0 && string.IsNullOrWhiteSpace(surfacesPath)) {
                result.Add(new PreviewDiagnostic { Severity = "Aviso", File = file,
                    Message = "Configure o caminho de surfaces para localizar as imagens da prévia." });
                return result;
            }
            foreach (var resource in resources) {
                var name = resource.Attribute("FileName").Value;
                if (string.IsNullOrWhiteSpace(name)) continue;
                var owner = resource.Ancestors().FirstOrDefault(node => node.Attribute("Name") != null);
                var diagnostic = new PreviewDiagnostic { Severity = "Erro", File = file,
                    Control = owner == null ? "" : owner.Attribute("Name").Value,
                    Line = ((IXmlLineInfo)resource).LineNumber, ResourcePath = name };
                try {
                    var resolved = Path.GetFullPath(Path.Combine(surfacesPath, name.Replace('/', '\\')));
                    diagnostic.ResourcePath = resolved;
                    if (System.IO.File.Exists(resolved) || System.IO.File.Exists(Core.GetPreviewImagePath(resolved))) continue;
                    diagnostic.Message = "Imagem não encontrada no caminho de surfaces.";
                } catch (Exception error) {
                    if (!(error is ArgumentException || error is NotSupportedException || error is PathTooLongException)) throw;
                    diagnostic.Message = "Caminho de imagem inválido: " + error.Message;
                }
                result.Add(diagnostic);
            }
            return result;
        }
    }
}
