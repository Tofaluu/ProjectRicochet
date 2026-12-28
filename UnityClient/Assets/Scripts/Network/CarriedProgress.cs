#if UNITY_WEBGL && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Ricochet.Client.Network
{
    /// <summary>
    /// The player's progress and settings from the game's old address (carry.js in the page's files), saved here before
    /// anything reads them.
    /// </summary>
    internal static class CarriedProgress
    {
        [DllImport("__Internal")] private static extern string Ricochet_TakeCarried();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        private static void Apply()
        {
            string text = Ricochet_TakeCarried();
            if (string.IsNullOrEmpty(text))
                return;
            try
            {
                foreach (JProperty saved in JObject.Parse(text).Properties())
                {
                    if (!saved.Name.StartsWith("Ricochet.", StringComparison.Ordinal))
                        continue;
                    if (saved.Value.Type == JTokenType.Integer)
                        PlayerPrefs.SetInt(saved.Name, (int)saved.Value);
                    else if (saved.Value.Type == JTokenType.String)
                        PlayerPrefs.SetString(saved.Name, (string)saved.Value);
                }
                PlayerPrefs.Save();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }
    }
}
#endif
