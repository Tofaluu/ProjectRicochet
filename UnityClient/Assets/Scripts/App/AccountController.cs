using System;
using System.Threading.Tasks;
using Ricochet.Client.Network;
using SharedLogic;
using UnityEngine;

namespace Ricochet.Client.App
{
    /// <summary>
    /// Optional accounts (the profile popover): signing in with Google hands this device the account's guest id, so the
    /// daily puzzle, streak and past plays follow the player to every device they sign in on (the server merges this
    /// device's progress in). Signing out starts a fresh guest; deleting removes the account and its results for good.
    /// Who's signed in is remembered on the device (<see cref="Email"/>) and checked with the server once a visit.
    /// </summary>
    public class AccountController
    {
        private const string EmailPrefKey = "Ricochet.AccountEmail";

        private readonly GameController _game;
        private readonly DailyController _daily;
        private bool _checked, _checking;
        private float _checkRetryAt;

        public AccountController(GameController game, DailyController daily)
        {
            _game = game;
            _daily = daily;
        }

        /// <summary>Who the player is signed in as, or null while playing as a guest.</summary>
        public string Email
        {
            get
            {
                string email = PlayerPrefs.GetString(EmailPrefKey, null);
                return string.IsNullOrEmpty(email) ? null : email;
            }
            private set
            {
                if (value == null)
                    PlayerPrefs.DeleteKey(EmailPrefKey);
                else
                    PlayerPrefs.SetString(EmailPrefKey, value);
                PlayerPrefs.Save();
            }
        }

        public bool SignedIn => Email != null;
        public bool CanAddPassword => SignedIn && _checked && !_hasPassword && GoogleSignIn.Supported;
        public bool Busy { get; private set; }
        private bool _hasPassword;

        /// <summary>The outcome of the last action ("Signed in", an error), or null.</summary>
        public string Message { get; private set; }

        public void ClearMessage() => Message = null;

        /// <summary>A sign-in failed: <see cref="Message"/> says why (the profile closes while Google's dialog is up).</summary>
        public event Action SignInFailed;

        public event Action SignedInNow;

        /// <summary>The player asked to delete the account and hasn't confirmed or cancelled yet.</summary>
        public bool ConfirmingDelete { get; set; }

        private NetworkManager Network => _game.Network;

        /// <summary>Once a visit (when the profile opens): still signed in? The account may have been deleted elsewhere.</summary>
        public async void Check()
        {
            if (_checked || _checking || !SignedIn || Busy || Time.unscaledTime < _checkRetryAt)
                return;
            _checking = true;
            string guestId = GuestIdentity.Id;
            try
            {
                Network.ServerUrl = _game.ServerUrl;
                AccountInfo account = await Network.GetAccountAsync(guestId);
                if (Busy || !SignedIn || GuestIdentity.Id != guestId)
                    return;
                _checkRetryAt = 0;
                _checked = true;
                if (account == null)
                {
                    BecomeGuest();
                    Message = "Your account was deleted, so you're playing as a guest.";
                }
                else
                {
                    _hasPassword = account.HasPassword;
                    if (!string.IsNullOrEmpty(account.Email))
                        Email = account.Email;
                }
            }
            catch (Exception e)
            {
                _checkRetryAt = Time.unscaledTime + 10f;
                Debug.LogWarning("[Account] Check failed: " + NetworkManager.DescribeError(e));
            }
            finally
            {
                _checking = false;
            }
        }

        public async void SignIn()
        {
            if (Busy)
                return;
            Busy = true;
            Message = null;
            try
            {
                string token = await GoogleSignIn.RequestTokenAsync("Sign in to Ricochet",
                    "Keep your streak and daily results on every device you sign in on.");
                if (token == null)
                    return; // closed the dialog
                Network.ServerUrl = _game.ServerUrl;
                string sentName = _game.PlayerName;
                AccountInfo account = await Network.SignInWithGoogleAsync(GuestIdentity.Id, token, sentName, _game.NameChanged);
                ApplySignIn(account, sentName);
            }
            catch (Exception e)
            {
                Message = NetworkManager.DescribeError(e);
                Busy = false;
                SignInFailed?.Invoke();
            }
            finally
            {
                Busy = false;
            }
        }

        public async Task<string> ConfirmGoogleAsync()
        {
            Busy = true;
            try
            {
                return await GoogleSignIn.RequestTokenAsync("Confirm your Google sign-in",
                    "Use the Google account you signed in with to add a password.");
            }
            finally
            {
                Busy = false;
            }
        }

        public Task BeginPasswordAsync(string mode, string email, string googleToken)
        {
            Network.ServerUrl = _game.ServerUrl;
            return Network.BeginPasswordAsync(GuestIdentity.Id, mode, email, googleToken);
        }

        public async Task FinishPasswordAsync(string mode, string email, string code, string password)
        {
            Network.ServerUrl = _game.ServerUrl;
            string sentName = _game.PlayerName;
            AccountInfo account = await Network.FinishPasswordAsync(GuestIdentity.Id, mode, email, code, password, sentName,
                _game.NameChanged);
            if (mode == "link")
            {
                _hasPassword = account.HasPassword;
                Message = "Password added.";
            }
            else if (mode != "reset")
                ApplySignIn(account, sentName);
        }

        private void ApplySignIn(AccountInfo account, string sentName)
        {
            _game.AdoptName(sentName, account.Name, claimed: false); // before ChangePlayer reloads the daily with it
            Email = string.IsNullOrEmpty(account.Email) ? "your Google account" : account.Email;
            _hasPassword = account.HasPassword;
            _checked = true;
            if (account.GuestId != GuestIdentity.Id)
                _daily.ChangePlayer(account.GuestId);
            SignedInNow?.Invoke();
            Message = account.Merged ? "Signed in. This device's results were added to your account." : "Signed in.";
        }

        public void ShowMessage(string message) => Message = message;

        public void SignOut()
        {
            if (Busy || !SignedIn)
                return;
            BecomeGuest();
            Message = "Signed out. Sign in again any time to pick up where you left off.";
        }

        public async void DeleteAccount()
        {
            if (Busy || !SignedIn)
                return;
            ConfirmingDelete = false;
            Busy = true;
            Message = null;
            try
            {
                Network.ServerUrl = _game.ServerUrl;
                await Network.DeleteAccountAsync(GuestIdentity.Id);
                BecomeGuest();
                Message = "Your account and its results were deleted.";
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

        // A fresh guest on this device: the account's id stays the account's.
        private void BecomeGuest()
        {
            Email = null;
            _checked = false;
            _hasPassword = false;
            ConfirmingDelete = false;
            ReminderPush.Unsubscribe(); // the reminder is the account's, not this browser's next player's
            _daily.ChangePlayer(GuestIdentity.NewId());
        }
    }
}
