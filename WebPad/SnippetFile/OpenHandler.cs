using System.Windows.Forms;
using WebPad.Core;
using WebPad.UserControls;
using System.Xml.Linq;

namespace WebPad.SnippetFile
{
    /// <summary>
    /// WPF-side file open handler. Shows the file dialog and maps the UI-agnostic
    /// <see cref="SnippetDocument"/> produced by <see cref="SnippetFileOpener"/>
    /// into a <see cref="SnippetDocumentControl"/>. All parsing logic lives in
    /// WebPad.Core so a future Avalonia shell can reuse it.
    /// </summary>
    public class OpenHandler
    {
        private static SnippetDocumentControl ToSnippetDocumentControl(SnippetDocument document)
        {
            var snippet = new SnippetDocumentControl
            {
                CSS = document.Css,
                Html = document.Html,
                Javascript = document.Javascript,
                References = document.References,
                ExternalHtmlPath = document.ExternalHtmlPath,
                SaveFilePath = document.SaveFilePath,
                BaseHref = document.BaseHref
            };

            return snippet;
        }

        public static SnippetDocumentControl ParseSnippetFromWebPadXML(XDocument doc)
        {
            var document = SnippetFileOpener.ParseSnippetFromWebPadXml(doc);

            return ToSnippetDocumentControl(document);
        }

        public static SnippetDocumentControl Open(SnippetDocumentControl currentDoc)
        {
            OpenFileDialog dialog = new OpenFileDialog
            {
                AddExtension = true,
                DefaultExt = "html",
                Filter = "HTML (*.html)|*.html|HTML (*.htm)|*.htm|WebPad Snippet (*.web)|*.web"
            };

            // set initial folder to be where our current file is, if we have one
            if (System.IO.File.Exists(currentDoc.SaveFilePath))
            {
                var folderPath = System.IO.Path.GetDirectoryName(currentDoc.SaveFilePath);
                dialog.InitialDirectory = folderPath;
            }

            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
                return null;

            return Open( dialog.FileName);
        }

        public static SnippetDocumentControl Open( string filePath)
        {
            var document = SnippetFileOpener.Open(filePath);

            return ToSnippetDocumentControl(document);
        }
    }
}