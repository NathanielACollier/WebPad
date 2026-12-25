using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using WebPad.Core;
using WebPad.Parsing;
using WebPad.Persistence;
using WebPad.Utilities;

namespace WebPad.SnippetFile
{
    /// <summary>
    /// Opens WebPad snippet files (plain .html/.htm or WebPad .web XML) into a
    /// UI-agnostic <see cref="SnippetDocument"/>.
    ///
    /// This class intentionally knows nothing about UI: showing file dialogs and
    /// creating editor controls is the job of the UI layer (e.g. WebPad.SnippetFile.OpenHandler
    /// in the WPF shell).
    /// </summary>
    public static class SnippetFileOpener
    {
        private static nac.Logging.Logger log = new();

        private static SnippetDocument GetSnippetDocumentFromSnippet(Snippet snippetData, string webPadFilePath = null)
        {
            SnippetDocument snippet;

            if (snippetData != null)
            {
                snippet = new SnippetDocument
                {
                    Css = snippetData.CSS,
                    Html = snippetData.Html,
                    Javascript = snippetData.Javascript,
                    References = snippetData.References,
                    ExternalHtmlPath = snippetData.externalHtmlFile,
                    SaveFilePath = webPadFilePath,
                    BaseHref = snippetData.baseHref
                };

                if (System.IO.File.Exists(webPadFilePath) && !string.IsNullOrWhiteSpace(snippetData.externalHtmlFile))
                {
                    var fullPath = PathUtilities.MakeAbsolutePath(webPadFilePath, snippetData.externalHtmlFile);

                    if (System.IO.File.Exists(fullPath))
                    {
                        snippet.Html = System.IO.File.ReadAllText(fullPath);
                    }
                    else
                    {
                        log.Error($"External html file {fullPath} does not exist");
                    }
                }
            }
            else
            {
                throw new Exception(string.Format("Unable to parse data from {0}", webPadFilePath));
            }

            return snippet;
        }

        /// <summary>
        /// Parses an already-loaded WebPad .web XML document into a
        /// <see cref="SnippetDocument"/>. No default references are added and
        /// external html is not resolved; the document is returned as-is.
        /// </summary>
        public static SnippetDocument ParseSnippetFromWebPadXml(XDocument doc)
        {
            var snippetData = XmlSerialization.Deserialize<Snippet>(doc);

            return GetSnippetDocumentFromSnippet(snippetData);
        }

        private static SnippetDocument ParseSnippetFromWebPadFile(string webPadFilePath)
        {
            var doc = XDocument.Load(webPadFilePath);
            var snippetData = XmlSerialization.Deserialize<Snippet>(doc);

            return GetSnippetDocumentFromSnippet(snippetData, webPadFilePath);
        }

        /// <summary>
        /// Opens the file at <paramref name="filePath"/> (.html, .htm or .web) and
        /// returns a fully-initialized <see cref="SnippetDocument"/> with default
        /// references applied when none are present.
        /// </summary>
        public static SnippetDocument Open(string filePath)
        {
            SnippetDocument snippet;
            string fileExt = Path.GetExtension(filePath);

            if (new[] { ".html", ".htm" }.Contains(fileExt,
                    StringComparer.OrdinalIgnoreCase))
            {
                snippet = HTMLToSnippet.Parse(filePath);
            }
            else if (string.Equals(fileExt, ".web", StringComparison.OrdinalIgnoreCase))
            {
                snippet = ParseSnippetFromWebPadFile(filePath);
            }
            else
            {
                throw new Exception($"File extension [ext={fileExt}] is not a supported file type");
            }

            // if there are no references add in the defaults
            if (!snippet.References.Any())
            {
                snippet.References.AddDefaults();
            }

            // we just opened it so it isn't modified
            snippet.IsModified = false;

            return snippet;
        }
    }
}