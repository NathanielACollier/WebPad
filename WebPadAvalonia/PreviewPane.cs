using System;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform;
using WebPad.Models;

namespace WebPadAvalonia
{
    /// <summary>
    /// The preview pane: hosts an <see cref="NativeWebView"/> (WebView2 on Windows)
    /// that renders the snippet document served by the in-process preview server.
    /// Avalonia counterpart of the WPF <c>WebPad.Rendering.HtmlRenderer</c>.
    /// </summary>
    public class PreviewPane
    {
        private static nac.Logging.Logger log = new();

        /// <summary>
        /// Fires when the user clicks an element in the preview; carries the
        /// line/column anchors injected into the rendered HTML.
        /// </summary>
        public event Action<object, WebBrowserElementClickedEventArgs> WebBrowserElementClicked;

        /// <summary>
        /// The user data folder the web view should use, pinned to %LOCALAPPDATA%.
        ///
        /// Unless we pass one in, WebView2 derives the folder from the *process*
        /// executable path: "&lt;exe&gt;.WebView2" next to it. When the app is hosted by
        /// dotnet.exe (e.g. 'dotnet run'), that lands inside C:\Program Files where a
        /// normal user process cannot write, and environment creation fails with
        /// E_ACCESSDENIED (0x80070005). Pinning the folder makes the launch method
        /// irrelevant.  (Same fix as the WPF HtmlRenderer.)
        /// </summary>
        private static string WebView2UserDataFolder => System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WebPad", "WebView2");

        /// <summary>The hosted web view control.</summary>
        public NativeWebView WebView { get; }

        public PreviewPane()
        {
            WebView = new NativeWebView();

            // Pin the WebView2 user-data folder so environment creation works no matter
            // how the process was launched (see WebView2UserDataFolder above).
            WebView.EnvironmentRequested += OnEnvironmentRequested;

            // The page calls invokeCSharpAction(payload); the control JSON.stringify's
            // the payload and hands it back here as a string Body, which has the same
            // {type,lineNumber,column} shape the WPF host receives via WebMessageAsJson.
            WebView.WebMessageReceived += OnWebMessageReceived;

            // The WPF renderer re-ran its document-setup script after every navigation
            // (DOMContentLoaded).  NativeWebView has no DOMContentLoaded event, so run
            // the same script when navigation completes.
            WebView.NavigationCompleted += async (_s, _args) =>
            {
                await fireOffJavascriptDocumentsetupCode();
            };

            // Safety net: if a Render() arrives before the WebView2 adapter exists (the
            // WPF version awaited EnsureCoreWebView2Async first), re-navigate here once
            // the adapter is created so the first render is never lost.
            WebView.AdapterCreated += (_s, _args) =>
            {
                if (_lastRequestedUrl != null)
                {
                    WebView.Navigate(_lastRequestedUrl);
                }
            };
        }

        /// <summary>
        /// The url of the most recent <see cref="Render"/> call (null until the first).
        /// </summary>
        private Uri _lastRequestedUrl;

        /// <summary>
        /// Renders <paramref name="snippetDoc"/> in the preview: makes sure the in-process
        /// preview server is running and navigates the web view to it.  Avalonia counterpart
        /// of the WPF <c>HtmlRenderer.Render</c> (the WebView2-environment plumbing differs:
        /// NativeWebView creates the environment itself, with the user-data folder pinned
        /// in <see cref="OnEnvironmentRequested"/>).
        /// </summary>
        public async Task Render(SnippetEditorPane snippetDoc)
        {
            // load the document text into the web view
            if (WebView != null)
            {
                try
                {
                    string url = snippetDoc.EnsureServer();
                    _lastRequestedUrl = new Uri(url);
                    WebView.Navigate(_lastRequestedUrl);
                }
                catch (Exception ex)
                {
                    NativeMessageBox.ShowError(string.Format("Problem with IE browser loading html.  Exception: {0}", ex),
                        "IE HTML Load Exception");
                }
            }
        }

        /// <summary>
        /// Runs the trivial document-setup script the WPF renderer fired after every
        /// navigation (kept for behavioral parity; it only proves script execution works).
        /// </summary>
        private async Task<bool> fireOffJavascriptDocumentsetupCode()
        {
            try
            {
                string resultJSONText = await WebView.InvokeScript(@"
                    ( () => {
                        return {
                            success: true
                        }
                    })();
                ");

                // look at the result
                var result = System.Text.Json.Nodes.JsonNode.Parse(resultJSONText);

                if ((bool)result["success"] == true)
                {
                    return true;
                }
            }
            catch (Exception ex)
            {
                // the setup script is best-effort; a failure here must never tear down the app
                log.Warn($"Document setup script failed: {ex.Message}");
            }

            return false;
        }

        private void OnEnvironmentRequested(object sender, WebViewEnvironmentRequestedEventArgs e)
        {
            if (e is WindowsWebView2EnvironmentRequestedEventArgs winArgs)
            {
                winArgs.UserDataFolder = WebView2UserDataFolder;
            }
        }

        private void OnWebMessageReceived(object sender, WebMessageReceivedEventArgs e)
        {
            try
            {
                var result = JsonSerializer.Deserialize<HtmlTagInjectedAttributes>(e.Body);

                if (string.Equals(result.type, "elementClick", StringComparison.OrdinalIgnoreCase))
                {
                    log.Info($"Element clicked: [Line: {result.lineNumber}; Column: {result.column}] ");
                    this.WebBrowserElementClicked?.Invoke(this.WebView, new WebBrowserElementClickedEventArgs
                    {
                        LineNumber = result.lineNumber,
                        Column = result.column
                    });
                }
            }
            catch (Exception ex)
            {
                // A malformed/foreign message should never tear down the app.
                log.Warn($"Ignoring web message: {ex.Message}");
            }
        }

        /// <summary>
        /// Scrolls the preview to the element anchored at the given line/column.
        /// (Script kept byte-identical to the WPF HtmlRenderer.ScrollBrowserTo so the
        /// two shells behave the same, quirks included.)
        /// </summary>
        public void ScrollBrowserTo(int lineNumber, int column)
        {
            if (WebView != null)
            {
                _ = WebView.InvokeScript($@"
                    // finding element by attribute see: https://stackoverflow.com/questions/2694640/find-an-element-in-dom-based-on-an-attribute-value
                    let target = document.querySelector('[linNumber=""{lineNumber}""] [column=""{column}""]');

                    target.scrollIntoView(); // see: https://developer.mozilla.org/en-US/docs/Web/API/Element/scrollIntoView                   
                ").ContinueWith(t =>
                {
                    log.Info($"Scrolling should be documented for Element[Line: {lineNumber}; column: {column}]");
                });
            }
        }
    }
}