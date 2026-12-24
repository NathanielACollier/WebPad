using System.Reflection;
using System.IO;

namespace WebPad.Utilities
{
    public class ResourceUtilities
    {
        /// <summary>
        /// Reads an embedded text resource from the assembly containing this code
        /// (WebPad.Dependencies.General).
        /// </summary>
        public static string GetEmbeddedResourceString(string resourceName)
        {
            return GetEmbeddedResourceString(Assembly.GetExecutingAssembly(), resourceName);
        }

        /// <summary>
        /// Reads an embedded text resource from an explicit assembly. Use this when the
        /// resource lives in a different assembly than this utility (e.g. WebPad.Core
        /// templates read by callers in WebPad.Core).
        /// </summary>
        public static string GetEmbeddedResourceString(Assembly assembly, string resourceName)
        {
            using (var s = assembly.GetManifestResourceStream(resourceName))
            {
                 using (var reader = new StreamReader(s))
                 {
                     return reader.ReadToEnd();
                 }
            }
        }
    }
}