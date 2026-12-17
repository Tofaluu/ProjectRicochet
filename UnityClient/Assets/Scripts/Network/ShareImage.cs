#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Ricochet.Client.Network
{
    /// <summary>How a result went out: the system share sheet, an image (and text) copied, or text copied.</summary>
    public enum ShareRoute { Sheet = 1, ImageCopied = 2, TextCopied = 3 }

    /// <summary>
    /// Shares the daily result as text, or as a picture drawn by the page (Plugins/WebGL/Share.jslib from a Game/ShareCard as JSON);
    /// outside browsers the text is copied instead.
    /// </summary>
    public static class ShareImage
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern int Ricochet_ShareImage(string cardJson, string text);

        [DllImport("__Internal")]
        private static extern int Ricochet_ShareText(string text);
#endif

        /// <summary>The result as text: the share sheet on phones, else copied.</summary>
        public static ShareRoute ShareText(string text)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return (ShareRoute)Ricochet_ShareText(text);
#else
            Clipboard.Copy(text);
            return ShareRoute.TextCopied;
#endif
        }

        public static ShareRoute Share(string cardJson, string text)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return (ShareRoute)Ricochet_ShareImage(cardJson, text);
#else
            Clipboard.Copy(text);
            return ShareRoute.TextCopied;
#endif
        }
    }
}
