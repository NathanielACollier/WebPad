using System.Collections.Generic;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;

namespace WebPadAvalonia.CodeCompletion
{
    /// <summary>
    /// HTML tag completion, activated by "&lt;".  Avalonia counterpart of the WPF
    /// <c>WebPad.CodeCompletion.HtmlCodeCompletion</c>.
    /// </summary>
    internal class HtmlCodeCompletion : CodeCompletionBase
    {
        private const string ActivationCharacters = "<";

        public HtmlCodeCompletion(TextEditor textEditor) : base(textEditor, ActivationCharacters)
        {
        }

        protected override void AddCompletionData(IList<ICompletionData> data)
        {
            data.Add(new CodeCompletionDataBase(this, "<!-- -->", "A comment"));
            data.Add(new CodeCompletionDataBase(this, "<!DOCTYPE"));
            data.Add(new CodeCompletionDataBase(this, "a"));
            data.Add(new CodeCompletionDataBase(this, "abbr"));
            data.Add(new CodeCompletionDataBase(this, "acronym"));
            data.Add(new CodeCompletionDataBase(this, "address"));
            data.Add(new CodeCompletionDataBase(this, "area"));
            data.Add(new CodeCompletionDataBase(this, "b"));
            data.Add(new CodeCompletionDataBase(this, "base"));
            data.Add(new CodeCompletionDataBase(this, "bdo"));
            data.Add(new CodeCompletionDataBase(this, "big"));
            data.Add(new CodeCompletionDataBase(this, "blockquote"));
            data.Add(new CodeCompletionDataBase(this, "body"));
            data.Add(new CodeCompletionDataBase(this, "br"));
            data.Add(new CodeCompletionDataBase(this, "button"));
            data.Add(new CodeCompletionDataBase(this, "caption"));
            data.Add(new CodeCompletionDataBase(this, "p", "Paragraph"));
        }
    }
}