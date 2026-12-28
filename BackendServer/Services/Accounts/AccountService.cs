using System.Text.RegularExpressions;
using Google.Apis.Auth;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using SharedLogic;

namespace BackendServer.Services
{
    /// <summary>Checks a sign-in token from Google (faked in tests).</summary>
    public interface IGoogleTokenValidator
    {
        /// <summary>Who the token is for, or null if it isn't a valid Google ID token for our client id.</summary>
        Task<ExternalIdentity?> ValidateAsync(string idToken);
    }

    /// <summary>
    /// Verifies Google ID tokens locally (Google's signing keys, fetched and cached by Google.Apis.Auth): signature,
    /// issuer, expiry and that it was issued for <see cref="AccountOptions.GoogleClientId"/>.
    /// </summary>
    public sealed class GoogleTokenValidator : IGoogleTokenValidator
    {
        private readonly AccountOptions _options;

        public GoogleTokenValidator(IOptions<AccountOptions> options)
        {
            _options = options.Value;
        }

        public async Task<ExternalIdentity?> ValidateAsync(string idToken)
        {
            if (string.IsNullOrWhiteSpace(_options.GoogleClientId) || string.IsNullOrWhiteSpace(idToken))
                return null;
            try
            {
                GoogleJsonWebSignature.Payload payload = await GoogleJsonWebSignature.ValidateAsync(idToken,
                    new GoogleJsonWebSignature.ValidationSettings { Audience = new[] { _options.GoogleClientId } });
                return new ExternalIdentity(payload.Subject, payload.EmailVerified ? payload.Email : null);
            }
            catch (InvalidJwtException)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Optional accounts on top of guest ids (user, 2026-11-04): an account is a "home" guest id plus the sign-ins that
    /// lead to it. Signing in on a device hands that device the home id, so every device of the account plays as the same
    /// guest and the daily puzzle's code doesn't change. The first sign-in claims the device's own guest id as the home;
    /// signing in elsewhere merges that device's guest progress into the home (<see cref="IDailyStore.MergeGuestAsync"/>:
    /// on days both played, the better result stays). Signing out is the client's: it starts a fresh guest id.
    /// </summary>
    public partial class AccountService
    {
        public const string Google = "google";
        private static readonly Regex GuestIdPattern = new("^[A-Za-z0-9_-]{16,64}$");

        private readonly IAccountStore _accounts;
        private readonly IDailyStore _daily;
        private readonly IUsageStore _usage;
        private readonly IReadOnlyList<IGuestStore> _others;
        private readonly IGoogleTokenValidator _google;
        private readonly TimeProvider _time;
        private readonly ILogger<AccountService> _log;
        private readonly SemaphoreSlim _gate = new(1, 1); // one sign-in at a time: no duplicate accounts from a double tap

        public AccountService(IAccountStore accounts, IDailyStore daily, IUsageStore usage, IGoogleTokenValidator google,
            TimeProvider time, ILogger<AccountService> log, IPasswordBreachCheck passwordBreachCheck, IAccountMail? mail = null,
            IEnumerable<IGuestStore>? others = null)
        {
            _accounts = accounts;
            _daily = daily;
            _usage = usage;
            _others = others?.ToList() ?? new List<IGuestStore>();
            _google = google;
            _time = time;
            _log = log;
            _mail = mail;
            _passwordBreachCheck = passwordBreachCheck;
        }

        /// <param name="name">The device's name (see <see cref="SignInAsync"/> for which name the account keeps).</param>
        /// <param name="rename">The player changed their name on this device since it last heard the stored one.</param>
        public async Task<AccountInfo> SignInWithGoogleAsync(string guestId, string idToken, string? name = null, bool rename = false)
        {
            CheckGuestId(guestId);
            ExternalIdentity identity = await _google.ValidateAsync(idToken)
                ?? throw new HubException("Google sign-in didn't work. Please try again.");
            return await SignInAsync(guestId, Google, identity, name, rename);
        }

        /// <summary>
        /// Names (2026-11-14): the account's name is the home guest id's daily name, and devices adopt it
        /// (<see cref="AccountInfo.Name"/>), so a new device or a private window never overwrites it with its own default.
        /// Signing in on the device that is the home itself keeps that device's name if it renamed meanwhile; elsewhere the
        /// account's name stands, unless it never chose one (still the default) and this device has.
        /// </summary>
        private async Task<AccountInfo> SignInAsync(string guestId, string provider, ExternalIdentity identity, string? deviceName, bool rename)
        {
            DateTime now = _time.GetUtcNow().UtcDateTime;
            await _gate.WaitAsync();
            try
            {
                AccountRecord? account = await _accounts.FindByLoginAsync(provider, identity.Subject);
                return await FinishSignInAsync(guestId, provider, identity, deviceName, rename, account, now);
            }
            finally
            {
                _gate.Release();
            }
        }

        // The caller holds the account gate.
        private async Task<AccountInfo> FinishSignInAsync(string guestId, string provider, ExternalIdentity identity,
            string? deviceName, bool rename, AccountRecord? account, DateTime now, string? passwordHash = null)
        {
            // A device already playing as another account's home keeps that progress there.
            bool deviceIsAnAccount = await _accounts.FindByHomeAsync(guestId) is { } owner && owner.Id != account?.Id;
            bool merged = false;
            if (account == null)
            {
                account = await _accounts.CreateAsync(deviceIsAnAccount ? NewGuestId() : guestId, provider, identity.Subject,
                    identity.Email, now, passwordHash);
                _log.LogInformation("New account {Id} ({Provider})", account.Id, provider);
                await RecordAsync(UsageService.AccountNew, account.HomeGuestId, guestId, now);
            }
            else
            {
                if (account.HomeGuestId != guestId && !deviceIsAnAccount)
                {
                    merged = await _daily.MergeGuestAsync(guestId, account.HomeGuestId) > 0;
                    foreach (IGuestStore store in _others)
                        merged |= await store.MergeGuestAsync(guestId, account.HomeGuestId) > 0;
                }
                await _accounts.TouchAsync(account.Id, identity.Email, now);
                await RecordAsync(UsageService.SignIn, account.HomeGuestId, guestId, now);
            }
            string name = await SettleNameAsync(account.HomeGuestId, guestId, DailyService.CleanName(deviceName), rename, now);
            return new AccountInfo { GuestId = account.HomeGuestId, Email = identity.Email ?? account.Email ?? "", Merged = merged,
                Name = name, HasPassword = provider == Password || await _accounts.HasPasswordAsync(account.Id) };
        }

        /// <summary>
        /// One player with progress under two ids of their own (the game's old and new address, <see cref="MoveService"/>):
        /// merges them like a sign-in does and returns the id to play as. Two accounts stay apart.
        /// </summary>
        public async Task<string> JoinGuestsAsync(string old, string current)
        {
            CheckGuestId(old);
            CheckGuestId(current);
            if (old == current)
                return current;
            await _gate.WaitAsync();
            try
            {
                bool intoCurrent = await _accounts.FindByHomeAsync(current) != null;
                if (intoCurrent && await _accounts.FindByHomeAsync(old) != null)
                    return current;
                (string from, string into) = intoCurrent ? (old, current) : (current, old);
                string? name = await _daily.GetNameAsync(from);
                await _daily.MergeGuestAsync(from, into);
                foreach (IGuestStore store in _others)
                    await store.MergeGuestAsync(from, into);
                if (name != null)
                    await SettleNameAsync(into, from, name, false, _time.GetUtcNow().UtcDateTime);
                return into;
            }
            finally
            {
                _gate.Release();
            }
        }

        /// <summary>The account this guest id is the home of, or null (a plain guest, or the account was deleted).</summary>
        public async Task<AccountInfo?> GetAccountAsync(string guestId)
        {
            CheckGuestId(guestId);
            AccountRecord? account = await _accounts.FindByHomeAsync(guestId);
            return account == null ? null : new AccountInfo { GuestId = account.HomeGuestId, Email = account.Email ?? "",
                HasPassword = await _accounts.HasPasswordAsync(account.Id) };
        }

        /// <summary>
        /// Deletes the account whose home this guest id is and everything stored under it: daily results, past plays, the
        /// name, rating, reminder, usage events. Other devices still holding the id become fresh guests.
        /// </summary>
        public async Task DeleteAccountAsync(string guestId)
        {
            CheckGuestId(guestId);
            await _gate.WaitAsync();
            try
            {
                AccountRecord account = await _accounts.FindByHomeAsync(guestId)
                    ?? throw new HubException("There's no account to delete. Sign in first.");
                await _daily.DeleteGuestAsync(account.HomeGuestId);
                foreach (IGuestStore store in _others)
                    await store.DeleteGuestAsync(account.HomeGuestId);
                await _usage.DeleteGuestAsync(account.HomeGuestId);
                await _accounts.DeleteAsync(account.Id);
                _log.LogInformation("Deleted account {Id}", account.Id);
            }
            finally
            {
                _gate.Release();
            }
        }

        private async Task<string> SettleNameAsync(string home, string device, string deviceName, bool rename, DateTime now)
        {
            string? stored = await _daily.GetNameAsync(home);
            bool deviceWins = home == device
                ? stored == null || rename
                : (stored == null || stored == DailyService.DefaultName) && deviceName != DailyService.DefaultName;
            if (!deviceWins)
                return stored ?? deviceName;
            return await NameClaims.ClaimAsync(_daily, _accounts, home, deviceName, now);
        }

        // For the stats page; a failure here never fails the sign-in.
        private async Task RecordAsync(string kind, string homeGuestId, string deviceGuestId, DateTime now)
        {
            try
            {
                await UsageService.RecordAccountAsync(_usage, kind, homeGuestId, deviceGuestId, now);
            }
            catch (Exception e)
            {
                _log.LogWarning(e, "Couldn't record a {Kind} event", kind);
            }
        }

        private static string NewGuestId() => Guid.NewGuid().ToString("N");

        public static bool IsGuestId(string? guestId) => guestId != null && GuestIdPattern.IsMatch(guestId);

        private static void CheckGuestId(string guestId)
        {
            if (!IsGuestId(guestId))
                throw new HubException("That player id isn't valid.");
        }
    }
}
