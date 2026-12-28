using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;

namespace BackendServer.Services
{
    /// <summary>What a browser kept for the game at its old address: the player id (a secret) and the saved settings.</summary>
    public sealed record MoveRequest(string? GuestId, JsonElement Saved);

    /// <param name="GuestId">The new address's own player id, if the player has been there already.</param>
    public sealed record MoveTakeRequest(string? Code, string? GuestId);

    /// <param name="Saved">Null when the new address keeps what it has.</param>
    public sealed record MoveResult(string GuestId, JsonElement? Saved);

    /// <summary>
    /// Takes players along to the game's new address: browsers keep what a site saves per address. The old address's page
    /// leaves it here and gets a code, sends the player on with it after the # (which browsers never send to servers), and the
    /// new page swaps the code for it. In memory only; a code works once and not for long.
    /// </summary>
    public sealed class MoveService
    {
        public const int MaxLength = 32 * 1024;
        public const int MaxWaiting = 2000;
        public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

        private sealed record Waiting(string GuestId, string Saved, DateTime Ends);

        private readonly AccountService _accounts;
        private readonly TimeProvider _time;
        private readonly object _gate = new();
        private readonly Dictionary<string, Waiting> _waiting = new(); // by the code's hash

        public MoveService(AccountService accounts, TimeProvider time)
        {
            _accounts = accounts;
            _time = time;
        }

        /// <summary>The code, or null if this isn't something the game saved (or too many are waiting).</summary>
        public string? Leave(MoveRequest request)
        {
            if (!AccountService.IsGuestId(request.GuestId) || request.Saved.ValueKind != JsonValueKind.Object)
                return null;
            string saved = request.Saved.GetRawText();
            if (saved.Length > MaxLength)
                return null;
            DateTime now = _time.GetUtcNow().UtcDateTime;
            string code = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            lock (_gate)
            {
                foreach (string over in _waiting.Where(w => w.Value.Ends <= now).Select(w => w.Key).ToArray())
                    _waiting.Remove(over);
                if (_waiting.Count >= MaxWaiting)
                    return null;
                _waiting[Hash(code)] = new Waiting(request.GuestId!, saved, now + Lifetime);
            }
            return code;
        }

        /// <summary>Null for a code that was used, is too old or never was one.</summary>
        public async Task<MoveResult?> TakeAsync(MoveTakeRequest request)
        {
            Waiting? left;
            lock (_gate)
            {
                if (request.Code == null || !_waiting.Remove(Hash(request.Code), out left) || left.Ends <= _time.GetUtcNow().UtcDateTime)
                    return null;
            }
            string guestId = AccountService.IsGuestId(request.GuestId)
                ? await _accounts.JoinGuestsAsync(left.GuestId, request.GuestId!)
                : left.GuestId;
            return new MoveResult(guestId, guestId == left.GuestId && guestId != request.GuestId
                ? JsonDocument.Parse(left.Saved).RootElement : null);
        }

        private static string Hash(string code) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
    }
}
