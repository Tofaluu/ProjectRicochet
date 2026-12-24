using System;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Ricochet.Client.Game;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
using AOT;
#endif

namespace Ricochet.Client.Network
{
    /// <summary>This browser's subscription to notifications.</summary>
    public sealed class PushSubscription
    {
        [JsonProperty("endpoint")] public string Endpoint;
        [JsonProperty("p256dh")] public string P256dh;
        [JsonProperty("auth")] public string Auth;
    }

    /// <summary>Notifications in the browser (<c>Plugins/WebGL/Reminder.jslib</c>); other builds have none.</summary>
    public static class ReminderPush
    {
        /// <summary>A reminder was clicked while the game is open.</summary>
        public static event Action Clicked;

#if UNITY_WEBGL && !UNITY_EDITOR
        private delegate void AnswerCallback(int kind, string text);
        private delegate void ClickCallback();

        [DllImport("__Internal")] private static extern int Ricochet_PushSupport();
        [DllImport("__Internal")] private static extern void Ricochet_PushSubscribe(string key, AnswerCallback callback);
        [DllImport("__Internal")] private static extern void Ricochet_PushUnsubscribe();
        [DllImport("__Internal")] private static extern void Ricochet_OnReminderClick(ClickCallback callback);
        [DllImport("__Internal")] private static extern void Ricochet_TimeZone(AnswerCallback callback);

        private static TaskCompletionSource<PushSubscription> _pending;
        private static string _zone;

        [MonoPInvokeCallback(typeof(AnswerCallback))]
        private static void OnSubscribed(int kind, string text)
        {
            TaskCompletionSource<PushSubscription> pending = _pending;
            _pending = null;
            if (kind < 0)
                pending?.TrySetException(new Exception(text));
            else
                pending?.TrySetResult(kind > 0 ? JsonConvert.DeserializeObject<PushSubscription>(text) : null);
        }

        [MonoPInvokeCallback(typeof(ClickCallback))]
        private static void OnClicked() => Clicked?.Invoke();

        [MonoPInvokeCallback(typeof(AnswerCallback))]
        private static void OnZone(int kind, string text) => _zone = text;

        public static PushSupport Support => (PushSupport)Ricochet_PushSupport();
        public static void ListenForClicks() => Ricochet_OnReminderClick(OnClicked);
        public static void Unsubscribe() => Ricochet_PushUnsubscribe();

        /// <summary>Where the player lives, e.g. "America/Toronto".</summary>
        public static string TimeZone
        {
            get
            {
                Ricochet_TimeZone(OnZone);
                return string.IsNullOrEmpty(_zone) ? "UTC" : _zone;
            }
        }

        /// <summary>Asks the player if needed; null if they said no.</summary>
        public static Task<PushSubscription> SubscribeAsync(string serverKey)
        {
            _pending?.TrySetResult(null);
            var pending = new TaskCompletionSource<PushSubscription>();
            _pending = pending;
            Ricochet_PushSubscribe(serverKey, OnSubscribed);
            return pending.Task;
        }
#else
        public static PushSupport Support => PushSupport.None;
        public static void ListenForClicks() { }
        public static void Unsubscribe() { }
        public static string TimeZone => TimeZoneInfo.Local.Id;
        public static Task<PushSubscription> SubscribeAsync(string serverKey) => Task.FromResult<PushSubscription>(null);
#endif
    }
}
