using System;
using System.Linq;
using WebPad.Core;
using WebPad.Rendering;

namespace WebPad.Parsing
{
    /// <summary>
    /// Parses a plain HTML file into a UI-agnostic <see cref="SnippetDocument"/>.
    /// </summary>
    public static class HTMLToSnippet
    {

        public static SnippetDocument Parse(string filePath)
        {
            SnippetDocument snippet = new SnippetDocument();
            HtmlAgilityPack.HtmlDocument doc = new HtmlAgilityPack.HtmlDocument();

            doc.Load(filePath);

            snippet.References = GetReferences(doc);
            snippet.Javascript = GetJavaScript(doc);
            snippet.Css = GetStyleSheets(doc);
            snippet.SaveFilePath = filePath;
            snippet.Html = GetBodyHTML(doc);

            return snippet;
        }

        private static References GetReferences(HtmlAgilityPack.HtmlDocument doc)
        {
            References references = new References();

            var cssReferences = doc.DocumentNode.Descendants("link")
                                        .Where(node => node.Attributes.Contains("href") &&
                                                        node.Attributes.Contains("type") &&
                                                        string.Equals(node.Attributes["type"].Value, "text/css", StringComparison.OrdinalIgnoreCase)
                                                )
                                        .Select(node => new Reference
                                        {
                                            Type = ReferenceTypes.Css,
                                            Url = node.Attributes["href"].Value
                                        })
                                        .ToList();

            var javascriptReferences = doc.DocumentNode.Descendants("script")
                                            .Where(node => node.Attributes.Contains("src") &&
                                                        node.Attributes.Contains("type") &&
                                                        string.Equals(node.Attributes["type"].Value, "text/javascript", StringComparison.OrdinalIgnoreCase)
                                                    )
                                            .Select(node => new Reference
                                            {
                                                Type = ReferenceTypes.Javascript,
                                                Url = node.Attributes["src"].Value
                                            })
                                            .ToList();

            foreach( var reference in cssReferences )
            {
                references.Add(reference);
            }

            foreach (var reference in javascriptReferences)
            {
                references.Add(reference);
            }


            return references;
        }




        private static string GetJavaScript(HtmlAgilityPack.HtmlDocument doc)
        {
            var javascriptSections = doc.DocumentNode.Descendants("script")
                                            .Where(node => !node.Attributes.Contains("src") &&
                                                        node.Attributes.Contains("type") &&
                                                        string.Equals(node.Attributes["type"].Value, "text/javascript", StringComparison.OrdinalIgnoreCase)
                                                )
                                            .Select(node => node.InnerText);

            return string.Join(Environment.NewLine, javascriptSections);
        }


        private static string GetStyleSheets(HtmlAgilityPack.HtmlDocument doc)
        {
            var styleSheetSections = doc.DocumentNode.Descendants("style")
                                             .Where(node => node.Attributes.Contains("type") &&
                                                        string.Equals(node.Attributes["type"].Value, "text/css", StringComparison.OrdinalIgnoreCase)
                                                    )
                                            .Select(node => node.InnerText);

            return string.Join(Environment.NewLine, styleSheetSections);
        }


        private static string GetBodyHTML(HtmlAgilityPack.HtmlDocument doc)
        {
            var body = doc.DocumentNode.SelectSingleNode("//body");

            var bodyNodesThatAreNotHTML = body.Descendants()
                .Where(n =>
                    new[] { "script", "style" }
                        .Contains(n.Name, StringComparer.OrdinalIgnoreCase)
                ).ToList();

            foreach (var notHtml in bodyNodesThatAreNotHTML)
            {
                notHtml.Remove();
            }

            return body.InnerHtml;
        }


    }
}