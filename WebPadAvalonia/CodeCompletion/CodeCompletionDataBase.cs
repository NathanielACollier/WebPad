using System;
using Avalonia.Media;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;

namespace WebPadAvalonia.CodeCompletion
{
    /// <summary>
    /// A simple <see cref="ICompletionData"/> entry that inserts its <see cref="Text"/>
    /// on completion.  Avalonia counterpart of the WPF
    /// <c>WebPad.CodeCompletion.CodeCompletionDataBase</c>.
    /// </summary>
    internal class CodeCompletionDataBase : ICompletionData
    {
        protected readonly CodeCompletionBase CodeCompletion;

        public CodeCompletionDataBase(CodeCompletionBase codeCompletion, string text)
        {
            CodeCompletion = codeCompletion;
            Text = text;
        }

        public CodeCompletionDataBase(CodeCompletionBase codeCompletion, string text, string description)
        {
            CodeCompletion = codeCompletion;
            Text = text;
            Description = description;
        }

        public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs)
        {
            textArea.Document.Replace(completionSegment, Text);
        }

        public virtual IImage Image
        {
            get { return null; }
        }

        public string Text { get; private set; }

        public virtual object Description { get; private set; }

        public virtual object Content
        {
            get { return Text; }
        }

        public double Priority
        {
            get { return 0; }
        }
    }
}