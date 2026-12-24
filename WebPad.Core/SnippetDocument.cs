using WebPad.Rendering;

namespace WebPad.Core
{
    /// <summary>
    /// UI-agnostic document model for a WebPad snippet. It carries the document parts
    /// (HTML, JavaScript, CSS, references) plus the file-related state that used to live
    /// directly on the WPF SnippetDocumentControl.
    ///
    /// UI layers (the WPF shell today, an Avalonia app later) map their editor control
    /// to and from this model; all parsing, saving, templating and web-serving logic
    /// works against this type only.
    /// </summary>
    public class SnippetDocument
    {
        public string Html { get; set; }

        public string Javascript { get; set; }

        public string Css { get; set; }

        public References References { get; set; }

        // keep up with the save file path so that we can save back to a file
        public string SaveFilePath { get; set; }

        // we are going to use the filename for the tab header
        public string SaveFileName
        {
            get
            {
                return System.IO.Path.GetFileName(SaveFilePath);
            }
        }

        public string ExternalHtmlPath { get; set; }

        public string BaseHref { get; set; }

        public bool IsModified { get; set; }
    }
}