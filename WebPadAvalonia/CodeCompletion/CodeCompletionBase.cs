using System;
using System.Collections.Generic;
using Avalonia.Input;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Editing;
using WebPad.Utilities;

namespace WebPadAvalonia.CodeCompletion
{
    /// <summary>
    /// Base class that wires AvaloniaEdit code completion to a <see cref="TextEditor"/>.
    /// Avalonia counterpart of the WPF <c>WebPad.CodeCompletion.CodeCompletionBase</c>
    /// (same activation-character / request-insertion behaviour, retargeted from
    /// ICSharpCode.AvalonEdit to AvaloniaEdit).
    /// </summary>
    internal abstract class CodeCompletionBase
    {
        private readonly TextEditor _textEditor;
        private readonly string _activatedOn;
        private CompletionWindow _completionWindow;

        protected CodeCompletionBase(TextEditor textEditor, string activatedOn)
        {
            _textEditor = textEditor;
            _activatedOn = activatedOn;
            _textEditor.TextArea.TextEntering += OnTextEntering;
            _textEditor.TextArea.TextEntered += OnTextEntered;
        }

        /// <summary>
        /// The key press that caused the intellisense to be displayed.
        /// </summary>
        protected string ActivatedOn { get; set; }

        protected abstract void AddCompletionData(IList<ICompletionData> data);

        private void OnTextEntered(object sender, TextInputEventArgs e)
        {
            if (e.Text.NotContainedWithin(_activatedOn))
                return;

            ActivatedOn = e.Text;
            _completionWindow = new CompletionWindow(_textEditor.TextArea);
            var data = _completionWindow.CompletionList.CompletionData;

            AddCompletionData(data);
            _completionWindow.Show();
            _completionWindow.Closed += (obj, args) => _completionWindow = null;
        }

        private void OnTextEntering(object sender, TextInputEventArgs e)
        {
            if (e.Text.Length <= 0 || _completionWindow == null) return;
            if (char.IsLetterOrDigit(e.Text[0])) return;
            _completionWindow.CompletionList.RequestInsertion(e);
        }
    }
}