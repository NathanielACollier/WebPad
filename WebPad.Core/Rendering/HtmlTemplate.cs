using System.Linq;
using System.Reflection;
using WebPad.Core;
using WebPad.Utilities;

namespace WebPad.Rendering
{
    /// <summary>
    /// Renders the preview page (ResultsPage.html template) for a
    /// <see cref="SnippetDocument"/>, injecting references, CSS, JavaScript and
    /// line-number anchors.
    /// </summary>
    public class HtmlTemplate
    {
        // NOTE: resources are embedded in WebPad.Core, so the assembly must be passed
        // explicitly (ResourceUtilities itself lives in WebPad.Dependencies.General).
        private static readonly string _basePageHtml = ResourceUtilities.GetEmbeddedResourceString(typeof(HtmlTemplate).Assembly, "WebPad.Core.Resources.Templates.ResultsPage.html");

        private static readonly string _javascriptStartupcode =
            ResourceUtilities.GetEmbeddedResourceString(typeof(HtmlTemplate).Assembly, "WebPad.Core.Resources.startupCode.js");

        public static string GetDocumentText(SnippetDocument snippetDoc)
        {
            string baseHref = snippetDoc.BaseHref;
            if(!string.IsNullOrWhiteSpace(snippetDoc.SaveFilePath))
            {
                baseHref = "/"; // root, because we are going to dynamically determine where the files should come from
            }

            return _basePageHtml.AsTemplated(new
            {
                //References = snippetDoc.References.GetHtml(),
                jsRefs = References.GetHtml(snippetDoc.References.Where(i => i.Type == ReferenceTypes.Javascript)
                ),
                cssRefs = References.GetHtml(snippetDoc.References.Where(i => i.Type == ReferenceTypes.Css)
                    ),
                Javascript = snippetDoc.Javascript,
                Html = HtmlInjectLineNumberAnchors.Inject(snippetDoc.Html),
                CSS = snippetDoc.Css,
                PageTitle = snippetDoc.SaveFileName,
                BaseHref = baseHref,
                javascriptStartupCode = _javascriptStartupcode
            });
        }
    }
}