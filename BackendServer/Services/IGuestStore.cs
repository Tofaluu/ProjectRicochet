namespace BackendServer.Services
{
    /// <summary>
    /// Anything stored under a guest id besides the daily puzzle's results. Accounts and guest aliases move or delete it along
    /// with them, so a new table can't be forgotten there.
    /// </summary>
    public interface IGuestStore
    {
        /// <summary>Moves everything of <paramref name="from"/> to <paramref name="into"/>; returns the rows moved.</summary>
        Task<int> MergeGuestAsync(string from, string into);

        Task DeleteGuestAsync(string guestId);
    }
}
