using System;

namespace WebPadAvalonia
{
    /// <summary>
    /// Carries the HTML editor caret position (line + column within the line) that a
    /// debounced text/caret change produced.  Avalonia counterpart of the WPF
    /// <c>WebPad.UserControls.HtmlEditorCaretPositionChangeEventArgs</c>.
    /// </summary>
    public class HtmlEditorCaretPositionChangeEventArgs : EventArgs
    {
        public int LineNumber { get; set; }

        public int Column { get; set; } // position in the line where the caret is
    }

    /// <summary>
    /// Raised when the user clicks an element inside the preview web view; carries the
    /// line/column anchors that were injected into the rendered HTML.  Avalonia
    /// counterpart of the WPF <c>WebPad.Rendering.WebBrowserElementClickedEventArgs</c>
    /// (same string-typed members as the WPF version).
    /// </summary>
    public class WebBrowserElementClickedEventArgs : EventArgs
    {
        public string LineNumber { get; set; }

        public string Column { get; set; }
    }
}