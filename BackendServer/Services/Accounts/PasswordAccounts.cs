using System.Globalization;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using SharedLogic;

namespace BackendServer.Services;

public partial class AccountService
{
    public const string Password = "password";
    private const string BadCode = "That code is invalid or expired. Check it or request a new one.";
    private const string BadLogin = "That email or password didn't match.";
    private static readonly PasswordHasher<string> Hasher = new();
    private static readonly string DummyHash = Hasher.HashPassword("", Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));

    private readonly IAccountMail? _mail;
    private readonly IPasswordBreachCheck _passwordBreachCheck;
    private readonly Dictionary<(string Mode, string Email, string Guest), PasswordCode> _codes = new();
    private readonly Dictionary<(string Action, string Key), AttemptWindow> _attempts = new();
    private readonly byte[] _codeKey = RandomNumberGenerator.GetBytes(32);

    private sealed record PasswordCode(byte[] Hash, DateTime Expires, string? GoogleSubject, string? CurrentPasswordHash)
    {
        public int Tries { get; set; }
    }

    private sealed record AttemptWindow(DateTime Ends)
    {
        public int Count { get; set; }
    }

    public async Task BeginPasswordAsync(string guestId, string mode, string email, string? googleToken, string ip)
    {
        CheckGuestId(guestId);
        string address = ValidateEmail(email);
        string normalized = address.ToUpperInvariant();
        if (_mail?.Enabled != true)
            throw new HubException("Email sign-in is unavailable right now.");
        if (mode is not ("create" or "reset" or "link"))
            throw new HubException("Choose an account action.");

        await _gate.WaitAsync();
        try
        {
            DateTime now = _time.GetUtcNow().UtcDateTime;
            Limit("send", ip, normalized, now, perIp: 10, perEmail: 3, global: 40);
            // The mail plan has a daily limit: one person mustn't use it up, or fill a stranger's inbox.
            Limit("send-day", ip, normalized, now, perIp: 10, perEmail: 6, global: int.MaxValue, minutes: 24 * 60);
            AccountLoginRecord? existing = await _accounts.FindPasswordAsync(normalized);
            string? googleSubject = null;
            if (mode == "link")
            {
                var identity = await _google.ValidateAsync(googleToken ?? "");
                var owner = identity == null ? null : await _accounts.FindByLoginAsync(Google, identity.Subject);
                if (owner?.HomeGuestId != guestId)
                    throw new HubException("Confirm your Google sign-in and try again.");
                if (await _accounts.HasPasswordAsync(owner.Id))
                    throw new HubException("Your account already has a password.");
                googleSubject = identity!.Subject;
            }

            foreach (var expired in _codes.Where(pair => pair.Value.Expires <= now).Select(pair => pair.Key).ToArray())
                _codes.Remove(expired);
            var key = (mode, normalized, guestId);
            string code = RandomNumberGenerator.GetInt32(100_000_000).ToString("D8", CultureInfo.InvariantCulture);
            var challenge = new PasswordCode(HashCode(code), now.AddMinutes(15), googleSubject, existing?.PasswordHash);
            bool canSend = mode == "reset" ? existing?.PasswordHash != null : existing == null;
            if (canSend && _mail.TrySend(address, code, mode == "reset", challenge.Expires))
                _codes[key] = challenge;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<AccountInfo?> FinishPasswordAsync(string guestId, string mode, string email, string? code,
        string password, string? name, bool rename, string ip)
    {
        CheckGuestId(guestId);
        string address = ValidateEmail(email);
        string normalized = address.ToUpperInvariant();
        if (mode is not ("sign-in" or "create" or "reset" or "link"))
            throw new HubException("Choose an account action.");
        if (password == null || password.Length > AccountPasswordPolicy.MaximumLength || password.Length == 0 ||
            (mode != "sign-in" && password.Length < AccountPasswordPolicy.MinimumLength))
            throw new HubException(mode == "sign-in" ? BadLogin :
                $"Use a password between {AccountPasswordPolicy.MinimumLength} and {AccountPasswordPolicy.MaximumLength} characters.");

        var key = (mode, normalized, guestId);
        PasswordCode challenge;
        await _gate.WaitAsync();
        try
        {
            DateTime now = _time.GetUtcNow().UtcDateTime;
            // Tries from one network count there, so nobody can lock another player (or everyone) out.
            string action = mode == "sign-in" ? "sign-in" : "code";
            Limit(action, ip, normalized, now, perIp: 30, perEmail: 60, global: 1200);
            Limit(action + "-pair", ip + " " + normalized, normalized, now, perIp: 10, perEmail: int.MaxValue, global: int.MaxValue);
            if (mode == "sign-in")
            {
                AccountLoginRecord? login = await _accounts.FindPasswordAsync(normalized);
                var result = Hasher.VerifyHashedPassword(normalized, login?.PasswordHash ?? DummyHash, password);
                if (login?.PasswordHash == null || result == PasswordVerificationResult.Failed)
                    throw new HubException(BadLogin);
                if (result == PasswordVerificationResult.SuccessRehashNeeded)
                    await _accounts.UpdatePasswordAsync(normalized, login.PasswordHash, Hasher.HashPassword(normalized, password));
                var account = await _accounts.FindByLoginAsync(Password, normalized)
                    ?? throw new HubException(BadLogin);
                return await FinishSignInAsync(guestId, Password, new ExternalIdentity(normalized, address), name, rename, account, now);
            }

            if (!_codes.TryGetValue(key, out var activeCode) || activeCode.Expires <= now || activeCode.Tries >= 5)
                throw new HubException(BadCode);
            challenge = activeCode;
            if (code?.Length != 8 || !CryptographicOperations.FixedTimeEquals(challenge.Hash, HashCode(code)))
            {
                challenge.Tries++;
                throw new HubException(BadCode);
            }
        }
        finally
        {
            _gate.Release();
        }

        await CheckNewPasswordAsync(password);

        await _gate.WaitAsync();
        try
        {
            // A resend or another successful request may have replaced the code during the lookup.
            DateTime now = _time.GetUtcNow().UtcDateTime;
            if (!_codes.TryGetValue(key, out var activeCode) || !ReferenceEquals(activeCode, challenge) ||
                challenge.Expires <= now || challenge.Tries >= 5)
                throw new HubException(BadCode);
            AccountLoginRecord? login = await _accounts.FindPasswordAsync(normalized);
            if (mode == "reset")
            {
                if (challenge.CurrentPasswordHash == null || login?.PasswordHash != challenge.CurrentPasswordHash ||
                    !await _accounts.UpdatePasswordAsync(normalized, challenge.CurrentPasswordHash, Hasher.HashPassword(normalized, password)))
                    throw new HubException(BadCode);
                foreach (var pending in _codes.Keys.Where(k => k.Mode == "reset" && k.Email == normalized).ToArray())
                    _codes.Remove(pending);
                return null;
            }

            if (login != null)
                throw new HubException("This email is already in use. Try signing in.");
            string hash = Hasher.HashPassword(normalized, password);
            if (mode == "link")
            {
                var owner = await _accounts.FindByLoginAsync(Google, challenge.GoogleSubject!);
                if (owner?.HomeGuestId != guestId || await _accounts.HasPasswordAsync(owner.Id))
                    throw new HubException("Open your profile and confirm your Google sign-in again.");
                await _accounts.AddPasswordAsync(owner.Id, normalized, hash, now);
                _codes.Remove(key);
                return new AccountInfo { GuestId = owner.HomeGuestId, Email = owner.Email ?? address, HasPassword = true };
            }

            var created = await FinishSignInAsync(guestId, Password, new ExternalIdentity(normalized, address), name, rename, null, now, hash);
            _codes.Remove(key);
            return created;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task CheckNewPasswordAsync(string password)
    {
        try
        {
            if (await _passwordBreachCheck.IsBreachedAsync(password))
                throw new HubException("This password appeared in a data breach. Choose a different password.");
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
        {
            // Avoid logging the request path, which contains a password hash prefix.
            _log.LogWarning("Password breach check unavailable.");
            throw new HubException("We couldn't check that password right now. Try again in a moment.");
        }
    }

    private byte[] HashCode(string code) => HMACSHA256.HashData(_codeKey, Encoding.UTF8.GetBytes(code));

    private void Limit(string action, string ip, string email, DateTime now, int perIp, int perEmail, int global,
        int minutes = 10)
    {
        foreach (var expired in _attempts.Where(pair => pair.Value.Ends <= now).Select(pair => pair.Key).ToArray())
            _attempts.Remove(expired);
        var overall = Window(action, "global", now, minutes);
        if (overall.Count >= global)
            throw new HubException("Too many attempts. Try again in a few minutes.");
        string network = "ip:" + ip;
        string address = "email:" + email;
        if (_attempts.GetValueOrDefault((action, network))?.Count >= perIp ||
            _attempts.GetValueOrDefault((action, address))?.Count >= perEmail)
            throw new HubException(minutes > 60 ? "Too many codes today. Try again tomorrow." : "Too many attempts. Try again in a few minutes.");
        overall.Count++;
        Window(action, network, now, minutes).Count++;
        Window(action, address, now, minutes).Count++;
    }

    private AttemptWindow Window(string action, string key, DateTime now, int minutes)
    {
        if (!_attempts.TryGetValue((action, key), out var window))
            _attempts[(action, key)] = window = new AttemptWindow(now.AddMinutes(minutes));
        return window;
    }

    private static string ValidateEmail(string? email)
    {
        string address = email?.Trim() ?? "";
        if (address.Length > 254 || address.Any(char.IsWhiteSpace) ||
            !MailAddress.TryCreate(address, out var parsed) || parsed.Address != address || !parsed.Host.Contains('.'))
            throw new HubException("Enter a valid email address.");
        return address;
    }
}
