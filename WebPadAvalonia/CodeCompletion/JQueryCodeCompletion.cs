using System.Collections.Generic;
using System.Linq;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using WebPad.CodeCompletion.jQueryAPI;
using WebPad.Utilities;

namespace WebPadAvalonia.CodeCompletion
{
    /// <summary>
    /// jQuery member/selector completion.  Activated by "." (members) or a double-quote
    /// (selectors).  Data is pulled from the embedded jQuery API XML via the reusable
    /// <see cref="Loader"/> in WebPad.Dependencies.General.  Avalonia counterpart of the
    /// WPF <c>WebPad.CodeCompletion.JQueryCodeCompletion</c>.
    /// </summary>
    internal class JQueryCodeCompletion : CodeCompletionBase
    {
        private const string ActivationCharacters = @".""";
        private readonly IList<CodeCompletionDataBase> _memberCompletionData = new List<CodeCompletionDataBase>();
        private readonly IList<CodeCompletionDataBase> _selectorCompletionData = new List<CodeCompletionDataBase>();

        public JQueryCodeCompletion(TextEditor textEditor) : base(textEditor, ActivationCharacters)
        {
            ExtractIntellisenseFromXml();
        }

        private void ExtractIntellisenseFromXml()
        {
            var loader = new Loader();
            var docs = loader.LoadFromResource();

            docs.Entries
                .Where(entry => entry.Type == MemberType.Method || entry.Type == MemberType.Property)
                .Select(entry => new JQueryCodeCompletionData(this, entry))
                .Apply(cc => _memberCompletionData.Add(cc))
                .ToList();

            docs.Entries
                .Where(entry => entry.Type == MemberType.Selector)
                .Select(entry => new JQueryCodeCompletionData(this, entry))
                .Apply(cc => _selectorCompletionData.Add(cc))
                .ToList();
        }

        protected override void AddCompletionData(IList<ICompletionData> data)
        {
            data.Clear();
            if (ActivatedOn == ".")
                _memberCompletionData.Apply(data.Add).ToList();
            if (ActivatedOn == @"""")
                _selectorCompletionData.Apply(data.Add).ToList();
        }
    }
}