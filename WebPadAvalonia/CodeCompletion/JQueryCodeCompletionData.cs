using System.Linq;
using System.Text;
using Avalonia.Media;
using WebPad.CodeCompletion.jQueryAPI;

namespace WebPadAvalonia.CodeCompletion
{
    /// <summary>
    /// A jQuery API completion entry (method / property / selector / template-tag) with
    /// its intellisense icon.  Avalonia counterpart of the WPF
    /// <c>WebPad.CodeCompletion.JQueryCodeCompletionData</c>; the WPF rich-Grid signature
    /// rendering is approximated here as a formatted signature + description string.
    /// </summary>
    internal class JQueryCodeCompletionData : CodeCompletionDataBase
    {
        private readonly Entry _entry;

        static readonly IImage IconMethod = CompletionIconUtilities.CreateBitmap("avares://WebPadAvalonia/Resources/Images/Intellisense/VSObject_Method.bmp");
        static readonly IImage IconProperty = CompletionIconUtilities.CreateBitmap("avares://WebPadAvalonia/Resources/Images/Intellisense/VSObject_Properties.bmp");
        static readonly IImage IconSelector = CompletionIconUtilities.CreateBitmap("avares://WebPadAvalonia/Resources/Images/Intellisense/VSObject_Macro.bmp");
        static readonly IImage IconTemplate = CompletionIconUtilities.CreateBitmap("avares://WebPadAvalonia/Resources/Images/Intellisense/Control_Form.bmp");

        public JQueryCodeCompletionData(CodeCompletionBase codeCompletion, Entry entry) : base(codeCompletion, entry.Name)
        {
            _entry = entry;
        }

        public override object Content
        {
            get
            {
                return Text;
            }
        }

        public override IImage Image
        {
            get
            {
                switch (Entry.Type)
                {
                    case MemberType.Method:
                        return IconMethod;
                    case MemberType.Property:
                        return IconProperty;
                    case MemberType.Selector:
                        return IconSelector;
                    case MemberType.TemplateTag:
                        return IconTemplate;
                    default:
                        return IconMethod;
                }
            }
        }

        public override object Description
        {
            get { return RenderDescription(); }
        }

        public Entry Entry
        {
            get { return _entry; }
        }

        /// <summary>
        /// Formats the intellisense popup description with the signature and description
        /// of the current entry.
        /// </summary>
        private object RenderDescription()
        {
            var builder = new StringBuilder();

            foreach (var signature in Entry.Signatures)
            {
                if (Entry.Type == MemberType.TemplateTag)
                {
                    // Templates don't have all the extra member syntax to render
                    builder.AppendLine(Text);
                }
                else
                {
                    if (Entry.Type == MemberType.Method || Entry.Type == MemberType.Property)
                    {
                        builder.Append(Entry.ReturnType + " ");
                    }
                    builder.Append(Text + "(");

                    var renderedFirst = false;
                    foreach (var argument in signature.Arguments)
                    {
                        if (renderedFirst) builder.Append(", ");
                        renderedFirst = true;

                        if (argument.Optional) builder.Append("[");
                        if (argument.Type.ToLower() == "function")
                            builder.Append("function ");
                        builder.Append(argument.Name);
                        if (argument.Optional) builder.Append("]");
                    }
                    builder.AppendLine(")");
                }

                foreach (var argument in signature.Arguments)
                {
                    builder.AppendLine(argument.Name + ": " + argument.Description);
                }
            }

            builder.AppendLine(Entry.Description);

            return builder.ToString();
        }
    }
}