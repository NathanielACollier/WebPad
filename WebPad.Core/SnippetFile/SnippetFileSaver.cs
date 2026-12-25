using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using WebPad.Core;
using WebPad.Persistence;
using WebPad.Utilities;

namespace WebPad.SnippetFile
{
    /// <summary>
    /// Saves a UI-agnostic <see cref="SnippetDocument"/> to disk as either a
    /// standalone .html/.htm file or a WebPad .web XML file.
    ///
    /// This class intentionally knows nothing about UI: showing save dialogs is
    /// the job of the UI layer (e.g. WebPad.SnippetFile.SaveHandler in the WPF shell).
    /// </summary>
    public static class SnippetFileSaver
    {
        private static nac.Logging.Logger log = new();

        public enum SaveType
        {
            HTML, WebPad
        };

        public static XDocument SaveToXDocument(SnippetDocument snippetDocument)
        {
            var snippetData = new Snippet(snippetDocument);

            var doc = XmlSerialization.Serialize<Snippet>(snippetData);

            return doc;
        }

        private static void SaveToWebFile(SnippetDocument snippetDocument, string filePath)
        {
            var doc = SaveToXDocument(snippetDocument);
            log.Info($"Saving to {filePath}");
            doc.Save(filePath);

            if(!string.IsNullOrWhiteSpace(snippetDocument.ExternalHtmlPath))
            {
                var fullExtHtmlPath = PathUtilities.MakeAbsolutePath(filePath, snippetDocument.ExternalHtmlPath);
                log.Info($"Saving html to external document: [relative={snippetDocument.ExternalHtmlPath},full={fullExtHtmlPath}]");

                if(System.IO.File.Exists(fullExtHtmlPath))
                {
                    // save all the html to it
                    System.IO.File.WriteAllText(fullExtHtmlPath, snippetDocument.Html);
                }else
                {
                    log.Error($"External html file: [{fullExtHtmlPath}] does not exist");
                }
            }
        }

        /// <summary>
        /// Saves <paramref name="snippet"/> to <paramref name="filePath"/>, choosing the
        /// file format from the extension, and updates the document's save path / modified state.
        /// </summary>
        /// <param name="snippet">The document to save.</param>
        /// <param name="filePath">The absolute path to write. Extension must be .html, .htm or .web.</param>
        public static void Save(SnippetDocument snippet, string filePath)
        {
            log.Info($"Saving file to {filePath}");
            string fileExt = Path.GetExtension(filePath);

            if (new[] { ".html", ".htm" }.Contains(fileExt,
                    StringComparer.OrdinalIgnoreCase))
            {
                SaveToHtmlHandler.Save(snippet, filePath);
            }else if (string.Equals(fileExt, ".web", StringComparison.OrdinalIgnoreCase))
            {
                SaveToWebFile(snippet, filePath);
            }
            else
            {
                throw new Exception($"File extension [ext={fileExt}] is not a supported file type");
            }

            snippet.SaveFilePath = filePath; // this filepath may have changed
            snippet.IsModified = false;
            log.Info("Saving file success");
        }
    }
}