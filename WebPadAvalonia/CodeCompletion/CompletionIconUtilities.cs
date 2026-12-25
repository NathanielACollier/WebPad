using System;
using System.IO;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace WebPadAvalonia.CodeCompletion
{
    /// <summary>
    /// Loads completion-list icons from the app's embedded Avalonia resources.  The WPF
    /// shell used <c>BitmapUtilities.CreateTransparentBitmap</c> with a pack URI; here we
    /// load the same BMPs from the avares:// embedded resources.  Failures degrade to a
    /// null image so completion still works without icons.
    /// </summary>
    internal static class CompletionIconUtilities
    {
        public static IImage CreateBitmap(string avaresUri)
        {
            try
            {
                using (var stream = AssetLoader.Open(new Uri(avaresUri)))
                {
                    // Copy into a managed MemoryStream so the Bitmap is not tied to the
                    // (disposed) asset stream lifetime.
                    var ms = new MemoryStream();
                    stream.CopyTo(ms);
                    ms.Position = 0;
                    return new Bitmap(ms);
                }
            }
            catch
            {
                return null;
            }
        }
    }
}