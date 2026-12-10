using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace UIEdit.Utils {
    internal static class PreviewXml {
        // Keep entity references intact so XmlReader can still validate them.
        private static readonly Regex EntityReference = new Regex(
            @"\G&(?:[\p{L}_:][\p{L}\p{N}\p{M}_.:\-]*|#[0-9]+|#x[0-9a-fA-F]+);",
            RegexOptions.CultureInvariant);

        public static XmlReader CreateReader(string text) {
            return XmlReader.Create(new StringReader(EscapeBareAttributeAmpersands(text)), new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null
            });
        }

        // PW files can contain literal '&' in attribute values. Normalize only the
        // temporary parser input, never the editor text or the source file.
        private static string EscapeBareAttributeAmpersands(string text) {
            if (text.IndexOf('&') < 0) return text;
            var result = new StringBuilder(text.Length);
            var inTag = false;
            var quote = '\0';
            for (var i = 0; i < text.Length; i++) {
                var character = text[i];
                if (!inTag && character == '<') {
                    string terminator = null;
                    if (StartsWith(text, i, "<!--")) terminator = "-->";
                    else if (StartsWith(text, i, "<![CDATA[")) terminator = "]]>";
                    else if (StartsWith(text, i, "<?")) terminator = "?>";
                    if (terminator != null) {
                        var end = text.IndexOf(terminator, i + 2, StringComparison.Ordinal);
                        if (end < 0) { result.Append(text, i, text.Length - i); break; }
                        var length = end + terminator.Length - i;
                        result.Append(text, i, length);
                        i += length - 1;
                        continue;
                    }
                    inTag = true;
                } else if (inTag) {
                    if (quote != '\0') {
                        if (character == quote) quote = '\0';
                        else if (character == '&' && !EntityReference.IsMatch(text, i)) {
                            result.Append("&amp;");
                            continue;
                        }
                    } else if (character == '"' || character == '\'') quote = character;
                    else if (character == '>') inTag = false;
                }
                result.Append(character);
            }
            return result.ToString();
        }

        private static bool StartsWith(string text, int offset, string value) {
            return offset + value.Length <= text.Length
                && string.CompareOrdinal(text, offset, value, 0, value.Length) == 0;
        }
    }
}
