using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Highlighting;
using WebPad.Core;
using WebPad.Rendering;
using WebPadAvalonia.CodeCompletion;

namespace WebPadAvalonia
{
    /// <summary>
    /// The snippet editor pane: CSS / HTML / JavaScript code editors with intellisense,
    /// debounced change notifications and an in-process preview server.  Avalonia
    /// counterpart of the WPF <c>WebPad.UserControls.SnippetDocumentControl</c>, backed
    /// by AvaloniaEdit <see cref="TextEditor"/> controls instead of ICSharpCode.AvalonEdit.
    ///
    /// The pane builds its root <see cref="Grid"/> (exposed via <see cref="Root"/>) which
    /// the main window places inside a snippet tab.
    /// </summary>
    public class SnippetEditorPane
    {
        private static nac.Logging.Logger log = new();

        /// <summary>
        /// Fires (debounced ~400ms) after the HTML editor caret moves, carrying the
        /// line/column of the caret.
        /// </summary>
        public event Action<object, HtmlEditorCaretPositionChangeEventArgs> HtmlEditorCaretPositionChangeDelayedEvent;

        /// <summary>
        /// Fires (debounced ~400ms) after the HTML editor text changes.
        /// </summary>
        public event Action<object, EventArgs> HtmlEditorTextChangeDelayedEvent;

        private readonly CodeCompletionBase _htmlCompletion;
        private readonly CodeCompletionBase _javascriptCompletion;
        private readonly CodeCompletionBase _css3SelectorCompletion;

        private WebPad.WebServer.WebPadServerManager _internalServer;

        private readonly TextEditor txtCss;
        private readonly TextEditor txtHtml;
        private readonly TextEditor txtJavascript;

        private readonly Grid _root;

        // don't want rapid firing of Position change events.  We are going to make a
        // HtmlEditorCaretPositionDelayedChange (debounce) timer.
        private readonly DispatcherTimer _htmlTextEditorCaretPositionChangeDelayTimer;
        private readonly DispatcherTimer _htmlTextEditorTextChangeDelayTimer;

        public SnippetEditorPane()
        {
            try
            {
                References = new References();
                References.AddDefaults();

                txtCss = MakeEditor("CSS");
                txtHtml = MakeEditor("HTML");
                txtJavascript = MakeEditor("JavaScript");

                _css3SelectorCompletion = new CSSCodeCompletion(txtCss);
                _htmlCompletion = new HtmlCodeCompletion(txtHtml);
                _javascriptCompletion = new JQueryCodeCompletion(txtJavascript);

                _root = BuildLayout();

                _htmlTextEditorCaretPositionChangeDelayTimer = new DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(400)
                };
                _htmlTextEditorTextChangeDelayTimer = new DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(400)
                };

                _htmlTextEditorCaretPositionChangeDelayTimer.Tick += HtmlTextEditorCaretPositionChangeDelayTimer_Tick;
                txtHtml.TextArea.Caret.PositionChanged += HTMLTextEditorCaret_PositionChanged;

                txtHtml.TextChanged += HTMLTextEditor_TextChanged;
                _htmlTextEditorTextChangeDelayTimer.Tick += HtmlTextEditorTextChangeDelayTimer_Tick;
            }
            catch (Exception e)
            {
                //todo: Need to improve the error handling!!
                System.Diagnostics.Debug.WriteLine(e);
            }
        }

        private static TextEditor MakeEditor(string highlightingName)
        {
            return new TextEditor
            {
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                ShowLineNumbers = true,
                SyntaxHighlighting = HighlightingManager.Instance.GetDefinition(highlightingName)
            };
        }

        /// <summary>
        /// Builds the CSS/HTML/JavaScript layout: CSS over HTML on the left (with a
        /// horizontal splitter), JavaScript on the right (with a vertical splitter).
        /// </summary>
        private Grid BuildLayout()
        {
            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // left column: CSS over HTML
            var leftGrid = new Grid();
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(5) });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var cssPane = MakeLabeledPane("CSS", txtCss);
            Grid.SetRow(cssPane, 0);
            leftGrid.Children.Add(cssPane);

            var cssHtmlSplitter = new GridSplitter
            {
                Height = 5,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            Grid.SetRow(cssHtmlSplitter, 1);
            leftGrid.Children.Add(cssHtmlSplitter);

            var htmlPane = MakeLabeledPane("HTML", txtHtml);
            Grid.SetRow(htmlPane, 2);
            leftGrid.Children.Add(htmlPane);

            Grid.SetColumn(leftGrid, 0);
            root.Children.Add(leftGrid);

            var htmlJsSplitter = new GridSplitter
            {
                Width = 5,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            Grid.SetColumn(htmlJsSplitter, 1);
            root.Children.Add(htmlJsSplitter);

            var jsPane = MakeLabeledPane("JavaScript", txtJavascript);
            Grid.SetColumn(jsPane, 2);
            root.Children.Add(jsPane);

            return root;
        }

        private static DockPanel MakeLabeledPane(string label, TextEditor editor)
        {
            var pane = new DockPanel();
            var labelBlock = new TextBlock { Text = label, FontSize = 10 };
            DockPanel.SetDock(labelBlock, Dock.Top);
            pane.Children.Add(labelBlock);
            pane.Children.Add(editor); // last child fills the remaining space
            return pane;
        }

        #region Debounced change handlers

        private void HtmlTextEditorTextChangeDelayTimer_Tick(object sender, EventArgs e)
        {
            // stop the timer
            _htmlTextEditorTextChangeDelayTimer.Stop();
            // do action based on the text changing
            HtmlEditorTextChangeDelayedEvent?.Invoke(this, new EventArgs());
        }

        private void HTMLTextEditor_TextChanged(object sender, EventArgs e)
        {
            // delay trigger event
            _htmlTextEditorTextChangeDelayTimer.Stop();
            _htmlTextEditorTextChangeDelayTimer.Start();
        }

        private void HtmlTextEditorCaretPositionChangeDelayTimer_Tick(object sender, EventArgs e)
        {
            // stop the timer
            _htmlTextEditorCaretPositionChangeDelayTimer.Stop();
            // calculate line position
            var pos = txtHtml.CaretOffset;
            var line = txtHtml.Document.GetLineByOffset(pos);
            int posInLine = pos - line.Offset;
            int lineNumber = line.LineNumber;
            // log it for now
            log.Info($"Caret position changed in text editor.  [Line={lineNumber}, CharAt={posInLine}]");

            HtmlEditorCaretPositionChangeDelayedEvent?.Invoke(this, new HtmlEditorCaretPositionChangeEventArgs
            {
                LineNumber = lineNumber,
                Column = posInLine
            });
        }

        private void HTMLTextEditorCaret_PositionChanged(object sender, EventArgs e)
        {
            _htmlTextEditorCaretPositionChangeDelayTimer.Stop();
            _htmlTextEditorCaretPositionChangeDelayTimer.Start();
        }

        #endregion

        /// <summary>
        /// Moves the HTML editor caret to the given line/column (used when an element in
        /// the preview is clicked).
        /// </summary>
        public void SetHTMLEditorPosition(string lineNumberText, string columnText)
        {
            if (!int.TryParse(lineNumberText, out int lineNumber))
            {
                throw new ArgumentException("Not a valid integer", "lineNumberText");
            }

            if (!int.TryParse(columnText, out int column))
            {
                throw new ArgumentException("Not a valid integer", "columnText");
            }

            if (txtHtml != null && txtHtml.TextArea != null)
            {
                var line = txtHtml.Document.GetLineByNumber(lineNumber);

                if (line != null)
                {
                    int newOffset = line.Offset + column;
                    txtHtml.TextArea.Caret.Offset = newOffset;
                    txtHtml.TextArea.Caret.BringCaretToView();
                }
            }
        }

        #region Document state

        public bool IsModified
        {
            get { return txtHtml.IsModified || txtJavascript.IsModified || txtCss.IsModified; }
            set { txtHtml.IsModified = value; txtJavascript.IsModified = value; txtCss.IsModified = value; }
        }

        // keep up with the save file path so that we can save back to a file
        public string SaveFilePath { get; set; }

        // we are going to use the filename for the tab header
        public string SaveFileName
        {
            get
            {
                return Path.GetFileName(SaveFilePath);
            }
        }

        public string Html
        {
            get { return txtHtml.Text; }
            set { txtHtml.Text = value; }
        }

        public References References { get; set; }

        public string ExternalHtmlPath { get; set; }

        public string BaseHref { get; set; }

        public string Javascript
        {
            get { return txtJavascript.Text; }
            set { txtJavascript.Text = value; }
        }

        public string CSS
        {
            get { return txtCss.Text; }
            set { txtCss.Text = value; }
        }

        /// <summary>The root control of this pane (placed inside a snippet tab).</summary>
        public Grid Root
        {
            get { return _root; }
        }

        public TextEditor HtmlEditor { get { return txtHtml; } }
        public TextEditor JavascriptEditor { get { return txtJavascript; } }
        public TextEditor CssEditor { get { return txtCss; } }

        /// <summary>
        /// Captures the current editor contents and document state into a UI-agnostic
        /// <see cref="SnippetDocument"/> snapshot. Must be called on the UI thread.
        /// </summary>
        public SnippetDocument CaptureDocument()
        {
            return new SnippetDocument
            {
                Html = txtHtml.Text,
                Javascript = txtJavascript.Text,
                Css = txtCss.Text,
                References = References,
                SaveFilePath = SaveFilePath,
                ExternalHtmlPath = ExternalHtmlPath,
                BaseHref = BaseHref,
                IsModified = IsModified
            };
        }

        /// <summary>
        /// Document provider for the internal web server. The server pulls documents
        /// from request threads, so marshal to the UI thread to read editor state.
        /// </summary>
        private SnippetDocument CaptureDocumentForServer()
        {
            return Dispatcher.UIThread.Invoke(new Func<SnippetDocument>(CaptureDocument));
        }

        /// <summary>
        /// Returns the url of the internal preview server, and makes sure it is running.
        /// </summary>
        public string EnsureServer()
        {
            if (this._internalServer == null)
            {
                log.Info("Creating new Web Server");
                this._internalServer = new WebPad.WebServer.WebPadServerManager(CaptureDocumentForServer);
            }

            if (!this._internalServer.IsRunning)
            {
                this._internalServer.Start();
                log.Info("Starting web server");
            }

            log.Info($"Web server url is: {this._internalServer.Url}");
            return this._internalServer.Url;
        }

        #endregion
    }
}