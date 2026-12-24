using WebPad.Core;
using WebPad.Rendering;

namespace WebPad.Persistence
{
    /// <summary>
    /// The XML-serializable representation of a WebPad snippet file (.web).
    /// </summary>
    public class Snippet
    {
        public Snippet()
        {
        }
        
        public Snippet(string css, string html, string javascript, References references)
        {
            CSS = css;
            Html = html;
            Javascript = javascript;
            References = references;
        }

        public Snippet(SnippetDocument snippetDocument)
        {
            this.CSS = snippetDocument.Css;

            if(string.IsNullOrWhiteSpace(snippetDocument.ExternalHtmlPath))
            {
                this.Html = snippetDocument.Html;
            }else
            {
                this.Html = ""; // clear it out if it somehow had something
                this.externalHtmlFile = snippetDocument.ExternalHtmlPath;
            }
            
            this.Javascript = snippetDocument.Javascript;
            this.References = snippetDocument.References;

            this.baseHref = snippetDocument.BaseHref;
        }

        public string Html { get; set; }
        public string Javascript { get; set; }
        public string CSS { get; set; }
        public References References { get; set; }


        public string externalHtmlFile { get; set; } // this is to be able to edit angularjs component templates that are just html fragments
        public string baseHref { get; set; } // this is like <head><base href="" /></head>
    }
}