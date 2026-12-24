using System;
using Ricochet.Client.Game;
using Ricochet.Client.Network;
using SharedLogic;
using UnityEngine;

namespace Ricochet.Client.App
{
    /// <summary>The daily reminder's switch: asks the browser for notifications and tells the server when to send.</summary>
    public class ReminderController
    {
        private const string DeclinedPrefKey = "Ricochet.ReminderDeclined";

        private readonly GameController _game;
        private bool _loading;
        private float _retryAt, _hourDue = -1f;

        public ReminderController(GameController game) => _game = game;

        /// <summary>Null until the server answers.</summary>
        public ReminderInfo Info { get; private set; }
        public bool Busy { get; private set; }
        /// <summary>Why the last change didn't work, or null.</summary>
        public string Message { get; private set; }
        /// <summary>Turned on from the offer this visit (it then says so instead of disappearing).</summary>
        public bool JustTurnedOn { get; private set; }

        public ReminderWay Way => Info == null ? ReminderWay.None
            : ReminderOffer.Way(ReminderPush.Support, !string.IsNullOrEmpty(Info.PushKey), Info.CanEmail);

        /// <summary>"No thanks" to the offer: never made again on this device (Settings still has it).</summary>
        public bool Declined => PlayerPrefs.GetInt(DeclinedPrefKey, 0) == 1;

        public void Decline()
        {
            PlayerPrefs.SetInt(DeclinedPrefKey, 1);
            PlayerPrefs.Save();
        }

        /// <summary>The device plays as someone else now.</summary>
        public void Forget()
        {
            Info = null;
            Message = null;
            JustTurnedOn = false;
            _retryAt = 0f;
            _hourDue = -1f;
        }

        public async void Load()
        {
            if (Info != null || _loading || Time.unscaledTime < _retryAt)
                return;
            _loading = true;
            string guestId = GuestIdentity.Id;
            try
            {
                _game.Network.ServerUrl = _game.ServerUrl;
                ReminderInfo info = await _game.Network.GetReminderAsync(guestId);
                if (guestId == GuestIdentity.Id)
                    Info = info;
            }
            catch (Exception e)
            {
                _retryAt = Time.unscaledTime + 15f;
                Debug.LogWarning("[Reminder] " + NetworkManager.DescribeError(e));
            }
            finally
            {
                _loading = false;
            }
        }

        /// <summary>Signed in since: the address to write to may have changed.</summary>
        public void Reload()
        {
            Info = null;
            Load();
        }

        public void TurnOn(bool byEmail, bool fromOffer = false) =>
            Change(new ReminderChange { On = true, Hour = Info?.Hour ?? 18, ByEmail = byEmail }, fromOffer);

        public void TurnOff() => Change(new ReminderChange { Hour = Info?.Hour ?? 18, ByEmail = Info?.ByEmail ?? false }, false);

        /// <summary>Shown at once, sent once the player stops stepping (<see cref="Tick"/>).</summary>
        public void SetHour(int hour)
        {
            if (Info == null)
                return;
            Info.Hour = (hour + 24) % 24;
            if (Info.On) // before that it goes with turning it on
                _hourDue = Time.unscaledTime + 0.7f;
        }

        public void Tick()
        {
            if (_hourDue < 0f || Time.unscaledTime < _hourDue || Busy || Info == null)
                return;
            _hourDue = -1f;
            Change(new ReminderChange { On = Info.On, Hour = Info.Hour, ByEmail = Info.ByEmail }, false);
        }

        private async void Change(ReminderChange change, bool fromOffer)
        {
            if (Busy || Info == null)
                return;
            Busy = true;
            Message = null;
            bool turningOn = change.On && !Info.On;
            string guestId = GuestIdentity.Id;
            try
            {
                if (change.On && !change.ByEmail && (turningOn || Info.ByEmail))
                {
                    PushSubscription subscription = await ReminderPush.SubscribeAsync(Info.PushKey);
                    if (subscription == null)
                    {
                        Message = "Notifications are blocked. You can allow them in your browser's settings.";
                        return;
                    }
                    change.Endpoint = subscription.Endpoint;
                    change.P256dh = subscription.P256dh;
                    change.Auth = subscription.Auth;
                }
                change.TimeZone = ReminderPush.TimeZone;
                _game.Network.ServerUrl = _game.ServerUrl;
                ReminderInfo info = await _game.Network.SetReminderAsync(guestId, change);
                if (guestId != GuestIdentity.Id)
                    return;
                Info = info;
                JustTurnedOn = fromOffer && info.On;
                if (turningOn && info.On)
                    UsageTracker.Track("reminder_on");
            }
            catch (Exception e)
            {
                Message = NetworkManager.DescribeError(e);
            }
            finally
            {
                Busy = false;
            }
        }
    }
}
