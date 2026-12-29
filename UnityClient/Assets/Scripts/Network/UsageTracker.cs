using System;
using System.Text;
using Ricochet.Client.App;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;

namespace Ricochet.Client.Network
{
    /// <summary>
    /// Reports a few usage events (opening the game, a practice solve, joining a lobby, opening / solving the daily) to
    /// the server's <c>/api/events</c>, with the device's guest id, so the developer can see whether people come back.
    /// Fire and forget: failures are ignored. A device marked internal (<c>?internal=1</c> once in the browser,
    /// <c>-internal</c> on the desktop, always in the Editor; <c>?internal=0</c> unmarks it) still reports, flagged,
    /// and the stats leave it out. Added by <c>AppUI</c> at start-up.
    /// Only someone who has tapped, clicked or pressed a key counts as a player (link checkers open the game too): the first
    /// one is an event of its own. Leaving while the game loads is counted by the web page (index.html).
    /// From then on, while the game is on screen, it also pings <c>/api/online</c> about once a minute (and as soon as the tab shows
    /// again), for the stats page's "online now".
    /// </summary>
    public class UsageTracker : MonoBehaviour
    {
        private const string InternalPrefKey = "Ricochet.Internal";
        private const float PingSeconds = 60f;

        private static UsageTracker _instance;
        private Func<string> _hubUrl;
        private bool _touched;
        private float _nextPing; // realtime; 0 = ping on the next visible frame

        public static bool IsInternal => Application.isEditor || PlayerPrefs.GetInt(InternalPrefKey, 0) == 1;

        /// <summary>Marks (or unmarks) this device as the developer's own.</summary>
        public static void SetInternal(bool isInternal)
        {
            PlayerPrefs.SetInt(InternalPrefKey, isInternal ? 1 : 0);
            PlayerPrefs.Save();
            Viewport.RememberInternal(isInternal);
        }

        /// <param name="hubUrl">The game server's hub URL (events go to the same server).</param>
        public void Init(Func<string> hubUrl)
        {
            _instance = this;
            _hubUrl = hubUrl;
            Viewport.RememberInternal(IsInternal);
        }

        /// <summary>
        /// One of the server's known kinds: visit, practice_solve, lobby_join, daily_open, daily_solve, tutorial_start,
        /// tutorial_finish, tutorial_skip, tutorial_lesson_1 to tutorial_lesson_6, rated_board, reminder_on, reminder_open, first_tap.
        /// </summary>
        public static void Track(string kind)
        {
            if (_instance != null)
                _instance.Send(kind);
        }

        [Serializable]
        private class FeedbackMessage
        {
            public string guestId, text, email, device;
            public bool @internal;
        }

        /// <summary>Sends a player's message. <paramref name="done"/> gets the server's answer: 204 is saved, 0 is no connection.</summary>
        public static void SendFeedback(string text, string email, string device, Action<long> done)
        {
            var message = new FeedbackMessage { guestId = GuestIdentity.Id, text = text, email = email, device = device, @internal = IsInternal };
            _instance.Post("/api/feedback", JsonUtility.ToJson(message), done);
        }

        private void Update()
        {
            if (_hubUrl == null)
                return;
            if (!_touched)
            {
                if (Pointer.current?.press.wasPressedThisFrame != true && Keyboard.current?.anyKey.wasPressedThisFrame != true)
                    return;
                _touched = true;
                Send("first_tap");
            }
            if (!Viewport.PageVisible)
            {
                _nextPing = 0f; // ping as soon as it shows again
                return;
            }
            if (Time.realtimeSinceStartup < _nextPing)
                return;
            _nextPing = Time.realtimeSinceStartup + PingSeconds;
            Post("/api/online", "{\"guestId\":\"" + GuestIdentity.Id + "\",\"internal\":" + (IsInternal ? "true" : "false") + "}");
        }

        private void Send(string kind) =>
            Post("/api/events", "{\"guestId\":\"" + GuestIdentity.Id + "\",\"kind\":\"" + kind + "\",\"device\":\"" + (Viewport.TouchPrimary ? "phone" : "computer")
                + "\",\"internal\":" + (IsInternal ? "true" : "false") + "}");

        private void Post(string endpoint, string json, Action<long> done = null)
        {
            string hub = _hubUrl();
            int path = hub.LastIndexOf("/gamehub", StringComparison.OrdinalIgnoreCase);
            string url = (path >= 0 ? hub.Substring(0, path) : hub.TrimEnd('/')) + endpoint;

            var request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST)
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json)),
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = 10,
            };
            request.SetRequestHeader("Content-Type", "application/json");
            request.SendWebRequest().completed += _ =>
            {
                long code = request.responseCode;
                request.Dispose();
                done?.Invoke(code);
            };
        }
    }
}
