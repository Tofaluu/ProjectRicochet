using SharedLogic;

namespace BackendServer.Services
{
    /// <summary>
    /// One player per name: the first to take it keeps it, always with an account, else until they've been away for
    /// <see cref="HeldFor"/>. Players who already shared a name when this came in (2026-12-24) keep it.
    /// </summary>
    public static class NameClaims
    {
        public static readonly TimeSpan HeldFor = TimeSpan.FromDays(60);

        // One claim at a time, so two players can't take a name at once.
        private static readonly SemaphoreSlim Gate = new(1, 1);

        /// <summary>
        /// Gives the player the name if it's free. Returns the name they have now: the old one (or
        /// <see cref="DailyService.DefaultName"/>) if it was taken.
        /// </summary>
        public static async Task<string> ClaimAsync(IDailyStore store, IAccountStore? accounts, string guestId, string name, DateTime now)
        {
            await Gate.WaitAsync();
            try
            {
                string? stored = await store.GetNameAsync(guestId);
                name = LooksUnnamed(name) ? DailyService.DefaultName : DailyService.CleanName(name);
                // Their own name in other capitals is always theirs, also one they share from before.
                if (stored == null || Key(name) != Key(stored))
                {
                    (bool taken, IReadOnlyList<string> away) = await HoldersAsync(store, accounts, guestId, name, now);
                    if (taken)
                        name = DailyService.CleanName(stored);
                    else
                        foreach (string holder in away)
                            await store.SetNameAsync(holder, DailyService.DefaultName, now);
                }
                if (name != stored)
                    await store.SetNameAsync(guestId, name, now);
                return name;
            }
            finally
            {
                Gate.Release();
            }
        }

        public static async Task<bool> IsTakenAsync(IDailyStore store, IAccountStore? accounts, string guestId, string name, DateTime now) =>
            (await HoldersAsync(store, accounts, guestId, DailyService.CleanName(name), now)).Taken;

        /// <summary>
        /// Takes the name, and any that looks like it, from everyone who has it and gives it to nobody again. Returns how many
        /// players lost it.
        /// </summary>
        public static async Task<int> BlockAsync(IDailyStore store, string name, DateTime now)
        {
            name = DailyService.CleanName(name);
            if (LooksUnnamed(name))
                return 0;
            await Gate.WaitAsync();
            try
            {
                await store.BlockNameAsync(new BlockedNameRecord { Key = Key(name), Name = name, AtUtc = now });
                List<DailyPlayerRecord> holders = (await store.GetPlayersAsync()).Where(p => Key(p.Name) == Key(name)).ToList();
                foreach (DailyPlayerRecord holder in holders)
                    await store.SetNameAsync(holder.GuestId, DailyService.DefaultName, now);
                return holders.Count;
            }
            finally
            {
                Gate.Release();
            }
        }

        // Reads every player: names change rarely, and there are few enough.
        private static async Task<(bool Taken, IReadOnlyList<string> Away)> HoldersAsync(IDailyStore store, IAccountStore? accounts, string guestId,
            string name, DateTime now)
        {
            var away = new List<string>();
            if (name == DailyService.DefaultName)
                return (false, away);
            if (LooksUnnamed(name) || !NameFilter.IsAllowed(name))
                return (true, away);
            string key = Key(name);
            if ((await store.GetBlockedNamesAsync()).Any(b => b.Key == key))
                return (true, away);
            foreach (DailyPlayerRecord other in await store.GetPlayersAsync())
            {
                // Nicknames count: they're on the leaderboards too.
                if (other.GuestId == guestId || Key(DailyService.ListedName(other.GuestId, other.Name)) != key)
                    continue;
                if (now - other.LastSeenUtc < HeldFor || (accounts != null && await accounts.FindByHomeAsync(other.GuestId) != null))
                    return (true, away);
                away.Add(other.GuestId);
            }
            return (false, away);
        }

        private static bool LooksUnnamed(string name) => Key(name) is "" or "player";

        private static string Key(string name) => PlayerNames.Key(name);
    }
}
