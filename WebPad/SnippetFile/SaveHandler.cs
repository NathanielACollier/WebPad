using System.Windows.Forms;
using WebPad.Core;
using WebPad.UserControls;
using System.Xml.Linq;

namespace WebPad.SnippetFile
{
    /// <summary>
    /// WPF-side file save handler. Shows the save dialog and delegates all writing
    /// to <see cref="SnippetFileSaver"/> in WebPad.Core, so a future Avalonia shell
    /// can reuse the same save logic.
    /// </summary>
    public class SaveHandler
    {
        private static string GetNewFilePath(SnippetDocumentControl snippet)
        {
            SaveFileDialog dialog = new SaveFileDialog
            {
                AddExtension = true,
                DefaultExt = "html",
                Filter = "HTML (*.html)|*.html|HTML (*.htm)|*.htm|WebPad Snippet (*.web)|*.web"
            };

            if (dialog.ShowDialog() != DialogResult.OK)
                return null;

            return dialog.FileName;
        }

        public static XDocument SaveToXDocument(SnippetDocumentControl snippetControl)
        {
            return SnippetFileSaver.SaveToXDocument(snippetControl.CaptureDocument());
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="snippet"></param>
        /// <param name="saveAs">If false an attempt will be made to save the file back to it's original name or a new name if the file doesn't exist.
        ///                         If true it will save it to a new name no matter what
        ///                         This should enable save as functionality</param>
        public static void Save(SnippetDocumentControl snippet, bool saveAs)
        {
            string filePath;
            bool newFile = !System.IO.File.Exists(snippet.SaveFilePath);
            
            if (newFile || saveAs)
            {
                filePath = GetNewFilePath(snippet);
            }
            else
            {
                filePath = snippet.SaveFilePath;
            }

            // make sure the filepath is not null or empty, because that might indicate the user canceled out of saving and we want to go back
            if (!string.IsNullOrEmpty(filePath))
            {
                var document = snippet.CaptureDocument();

                SnippetFileSaver.Save(document, filePath);

                // propagate any file-state changes back to the UI control
                snippet.SaveFilePath = document.SaveFilePath;
                snippet.IsModified = document.IsModified;
            }
        }
    }
}