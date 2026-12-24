using System;
using System.Net;
using WebPad.Core;
using WebPad.Utilities;
using nac.WebServer.lib;

namespace WebPad.WebServer
{
    /// <summary>
    /// In-process web server that serves a <see cref="SnippetDocument"/> for previewing:
    /// the root URL renders the document as HTML, other URLs serve static files relative
    /// to the document's save path / base href.
    ///
    /// This class is UI-agnostic. The document is pulled through <c>documentProvider</c>
    /// on every request; the provider implementation is responsible for marshaling to
    /// whatever thread its source lives on (the WPF shell marshals through its Dispatcher).
    /// </summary>
    public class WebPadServerManager
    {
        private static nac.Logging.Logger log = new();

        private nac.WebServer.WebServerManager webManager = new();

        private readonly Func<SnippetDocument> _documentProvider;

        public bool IsRunning
        {
            get { return webManager.IsRunning; }
        }

        public string Url
        {
            get { return webManager.Url; }
        }

        public WebPadServerManager(Func<SnippetDocument> documentProvider)
        {
            this._documentProvider = documentProvider;
            this.webManager.OnNewRequest += WebManager_OnNewRequest;

            nac.WebServer.lib.Log.OnNewMessage += (_s, _args) =>
            {
                log.Info("[" + _args.CallerType + "." + _args.CallingMemberName + "]" + _args.Level + " - " + _args.Message);
            };
        }

        private void WebManager_OnNewRequest(object sender, nac.WebServer.WebServerManager.OnNewRequestEventArgs e)
        {
            if( e.Request.Url.LocalPath == "/")
            {
                serveRootHtml(e.Response);
                return;
            }

            serveStaticFile(e.Request, e.Response);
        }

        private void serveRootHtml(HttpListenerResponse response)
        {
            // serve webpage
            var document = _documentProvider();
            string text = Rendering.HtmlTemplate.GetDocumentText(document);

            response.WriteTextResponse("text/html", text);
        }

        private void serveStaticFile(HttpListenerRequest request, HttpListenerResponse response)
        {
            // try to serve static file
            log.Info($"Incoming request: {request.Url.LocalPath}");
            string baseDirectory = null;

            var document = _documentProvider();

            if (!string.IsNullOrWhiteSpace(document.SaveFilePath))
            {
                baseDirectory = System.IO.Path.GetDirectoryName(document.SaveFilePath) + "\\";
                if (!string.IsNullOrWhiteSpace(document.BaseHref))
                {
                    baseDirectory = PathUtilities.MakeAbsolutePath(baseDirectory, document.BaseHref);
                }
                log.Info($"Base Directory: {baseDirectory}");
                // serve the image???
                string filePath = baseDirectory + request.Url.LocalPath.Replace('/', '\\')
                                                            .Replace("~", "\\");
                log.Info($"Serving static file with [webpath={request.Url.LocalPath}, sysPath={filePath}]");

                if (System.IO.File.Exists(filePath))
                {
                    string ext = System.IO.Path.GetExtension(filePath);
                    var fileInfo = HttpHelper.getFileServeInfo(ext);

                    if (!string.IsNullOrWhiteSpace(fileInfo.contentType))
                    {
                        if (fileInfo.IsBinary == false)
                        {
                            response.WriteTextResponse( fileInfo.contentType, System.IO.File.ReadAllText(filePath));
                        }
                        else
                        {
                            response.WriteBinaryResponse( fileInfo.contentType, System.IO.File.ReadAllBytes(filePath));
                        }
                    }
                    else
                    {
                        // binary octet stream
                        response.WriteBinaryResponse( "application/octet-stream", System.IO.File.ReadAllBytes(filePath));
                    }
                }
                else
                {
                    log.Warn($"File Not Found: {filePath}");
                    response.WriteTextResponse( "application/text", $"ERROR - No File Found at url [{request.Url.LocalPath}]");
                }
            }
        }

        public void Start()
        {
            this.webManager.Start();
        }

        public void Stop()
        {
            this.webManager.Stop();
        }
    }
}