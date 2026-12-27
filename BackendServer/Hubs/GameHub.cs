using BackendServer.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using System.Net;
using SharedLogic;

namespace BackendServer.Hubs
{
    /// <summary>
    /// SignalR endpoint. Hub instances only live for one call, so all state and the
    /// round timer live in <see cref="LobbyManager"/>.
    /// </summary>
    public class GameHub : Hub
    {
        private readonly LobbyManager _lobbies;
        private readonly DailyService _daily;
        private readonly AccountService _accounts;
        private readonly RatingService _rating;
        private readonly ReminderService _reminders;
        private readonly MiniService _mini;

        public GameHub(LobbyManager lobbies, DailyService daily, AccountService accounts, RatingService rating, ReminderService reminders,
            MiniService mini)
        {
            _mini = mini;
            _rating = rating;
            _reminders = reminders;
            _lobbies = lobbies;
            _daily = daily;
            _accounts = accounts;
        }

        [HubMethodName(HubMethods.SignInWithGoogle)]
        public Task<AccountInfo> SignInWithGoogle(string guestId, string idToken, string name, bool nameChanged, int protocolVersion)
        {
            CheckVersion(protocolVersion);
            return _accounts.SignInWithGoogleAsync(guestId, idToken, name, nameChanged);
        }

        [HubMethodName(HubMethods.GetAccount)]
        public Task<AccountInfo?> GetAccount(string guestId) => _accounts.GetAccountAsync(guestId);

        [HubMethodName(HubMethods.DeleteAccount)]
        public Task DeleteAccount(string guestId) => _accounts.DeleteAccountAsync(guestId);

        [HubMethodName(HubMethods.BeginPassword)]
        public Task BeginPassword(string guestId, string mode, string email, string? googleToken, int protocolVersion)
        {
            CheckVersion(protocolVersion);
            return _accounts.BeginPasswordAsync(guestId, mode, email, googleToken, AccountClientIp());
        }

        [HubMethodName(HubMethods.FinishPassword)]
        public Task<AccountInfo?> FinishPassword(string guestId, string mode, string email, string? code, string password,
            string name, bool nameChanged, int protocolVersion)
        {
            CheckVersion(protocolVersion);
            return _accounts.FinishPasswordAsync(guestId, mode, email, code, password, name, nameChanged, AccountClientIp());
        }

        private string AccountClientIp()
        {
            var http = Context.GetHttpContext();
            if (http != null && http.RequestServices.GetRequiredService<IOptions<AccountOptions>>().Value.UseCaddyClientIp &&
                IPAddress.TryParse(http.Request.Headers["X-Ricochet-Client-IP"], out var forwarded))
                return forwarded.ToString();
            return http?.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        }

        private static void CheckVersion(int protocolVersion)
        {
            if (protocolVersion < HubMethods.ProtocolVersion)
                throw new HubException("Your game is out of date. Please download the latest version.");
            if (protocolVersion > HubMethods.ProtocolVersion)
                throw new HubException("The server is running an older version than your game. Ask the host to update it.");
        }

        [HubMethodName(HubMethods.JoinLobby)]
        public Task<string> JoinLobby(string playerName, string lobbyCode, int protocolVersion, string playerId)
        {
            CheckVersion(protocolVersion);
            return _lobbies.JoinAsync(Context.ConnectionId, playerName, lobbyCode, playerId);
        }

        [HubMethodName(HubMethods.GetDaily)]
        public Task<DailyPuzzleInfo> GetDaily(string guestId, string name, bool nameChanged, int protocolVersion)
        {
            CheckVersion(protocolVersion);
            return _daily.GetDailyAsync(guestId, name, Context.ConnectionId, nameChanged);
        }

        [HubMethodName(HubMethods.Rename)]
        public Task<string> Rename(string guestId, string name) => _daily.RenameAsync(guestId, name);

        [HubMethodName(HubMethods.PauseDaily)]
        public Task<double> PauseDaily(string guestId, int number) =>
            _daily.PauseDailyAsync(guestId, number, Context.ConnectionId);

        [HubMethodName(HubMethods.ResumeDaily)]
        public Task<double> ResumeDaily(string guestId, int number) =>
            _daily.ResumeDailyAsync(guestId, number, Context.ConnectionId);

        [HubMethodName(HubMethods.SubmitDaily)]
        public Task<DailyResult> SubmitDaily(string guestId, int number, byte[] moves) =>
            _daily.SubmitAsync(guestId, number, moves);

        [HubMethodName(HubMethods.GetDailyLeaderboard)]
        public Task<DailyLeaderboard> GetDailyLeaderboard(string guestId, int number) =>
            _daily.GetLeaderboardAsync(guestId, number);

        [HubMethodName(HubMethods.GetDailyCalendar)]
        public Task<DailyCalendar> GetDailyCalendar(string guestId) => _daily.GetCalendarAsync(guestId);

        [HubMethodName(HubMethods.GetPastDaily)]
        public Task<DailyPastInfo> GetPastDaily(string guestId, int number) => _daily.GetPastAsync(guestId, number);

        [HubMethodName(HubMethods.SubmitPastDaily)]
        public Task<DailyPastResult> SubmitPastDaily(string guestId, int number, byte[] moves) =>
            _daily.SubmitPastAsync(guestId, number, moves);

        [HubMethodName(HubMethods.ShowDailySolution)]
        public Task<DailySolution> ShowDailySolution(string guestId, int number) => _daily.ShowSolutionAsync(guestId, number);

        [HubMethodName(HubMethods.GetStreakLeaderboard)]
        public Task<StreakLeaderboard> GetStreakLeaderboard(string guestId) => _daily.GetStreakLeaderboardAsync(guestId);

        [HubMethodName(HubMethods.GetMiniStatus)]
        public Task<MiniStatus> GetMiniStatus(string guestId, int protocolVersion)
        {
            CheckVersion(protocolVersion);
            return _mini.GetStatusAsync(guestId);
        }

        [HubMethodName(HubMethods.GetMini)]
        public Task<DailyPuzzleInfo> GetMini(string guestId, string name, bool nameChanged, int protocolVersion)
        {
            CheckVersion(protocolVersion);
            return _mini.GetAsync(guestId, Context.ConnectionId, name, nameChanged);
        }

        [HubMethodName(HubMethods.PauseMini)]
        public Task<double> PauseMini(string guestId, int number) => _mini.PauseAsync(guestId, number, Context.ConnectionId);

        [HubMethodName(HubMethods.ResumeMini)]
        public Task<double> ResumeMini(string guestId, int number) => _mini.ResumeAsync(guestId, number, Context.ConnectionId);

        [HubMethodName(HubMethods.SubmitMini)]
        public Task<DailyResult> SubmitMini(string guestId, int number, byte[] moves) => _mini.SubmitAsync(guestId, number, moves);

        [HubMethodName(HubMethods.GetMiniLeaderboard)]
        public Task<DailyLeaderboard> GetMiniLeaderboard(string guestId, int number) => _mini.GetLeaderboardAsync(guestId, number);

        [HubMethodName(HubMethods.GetMiniCalendar)]
        public Task<DailyCalendar> GetMiniCalendar(string guestId) => _mini.GetCalendarAsync(guestId);

        [HubMethodName(HubMethods.GetPastMini)]
        public Task<DailyPastInfo> GetPastMini(string guestId, int number) => _mini.GetPastAsync(guestId, number);

        [HubMethodName(HubMethods.SubmitPastMini)]
        public Task<DailyPastResult> SubmitPastMini(string guestId, int number, byte[] moves) =>
            _mini.SubmitPastAsync(guestId, number, moves);

        [HubMethodName(HubMethods.ShowMiniSolution)]
        public Task<DailySolution> ShowMiniSolution(string guestId, int number) => _mini.ShowSolutionAsync(guestId, number);

        [HubMethodName(HubMethods.GetRating)]
        public Task<RatingStatus> GetRating(string guestId, int protocolVersion)
        {
            CheckVersion(protocolVersion);
            return _rating.GetStatusAsync(guestId);
        }

        [HubMethodName(HubMethods.GetRatedBoard)]
        public Task<RatedBoard> GetRatedBoard(string guestId, string name, bool nameChanged, int protocolVersion)
        {
            CheckVersion(protocolVersion);
            return _rating.GetBoardAsync(guestId, name, nameChanged, Context.ConnectionId);
        }

        [HubMethodName(HubMethods.PauseRated)]
        public Task<double> PauseRated(string guestId, long boardId) => _rating.PauseAsync(guestId, boardId, Context.ConnectionId);

        [HubMethodName(HubMethods.ResumeRated)]
        public Task<double> ResumeRated(string guestId, long boardId) => _rating.ResumeAsync(guestId, boardId, Context.ConnectionId);

        [HubMethodName(HubMethods.GetRatingLeaderboard)]
        public Task<RatingLeaderboard> GetRatingLeaderboard(string guestId) => _rating.GetLeaderboardAsync(guestId);

        [HubMethodName(HubMethods.GetRankBoard)]
        public Task<RankBoard> GetRankBoard(string guestId, int rankFrom) => _rating.GetRankBoardAsync(guestId, rankFrom);

        [HubMethodName(HubMethods.FinishRatedBoard)]
        public Task<RatedResult> FinishRatedBoard(string guestId, long boardId, byte[] moves) =>
            _rating.FinishAsync(guestId, boardId, moves);

        [HubMethodName(HubMethods.GetReminder)]
        public Task<ReminderInfo> GetReminder(string guestId) => _reminders.GetAsync(guestId);

        [HubMethodName(HubMethods.SetReminder)]
        public Task<ReminderInfo> SetReminder(string guestId, ReminderChange change) => _reminders.SetAsync(guestId, change);

        [HubMethodName(HubMethods.LeaveLobby)]
        public Task LeaveLobby() => _lobbies.LeaveAsync(Context.ConnectionId);

        [HubMethodName(HubMethods.StartMatch)]
        public Task StartMatch() => _lobbies.StartMatchAsync(Context.ConnectionId);

        [HubMethodName(HubMethods.UpdateSettings)]
        public Task UpdateSettings(MatchSettings settings) =>
            _lobbies.UpdateSettingsAsync(Context.ConnectionId, settings);

        [HubMethodName(HubMethods.SubmitSolution)]
        public Task SubmitSolution(int roundNumber, byte[] moves) =>
            _lobbies.SubmitAsync(Context.ConnectionId, roundNumber, moves);

        [HubMethodName(HubMethods.RecordSolution)]
        public Task RecordSolution(int roundNumber, byte[] moves) =>
            _lobbies.RecordAsync(Context.ConnectionId, roundNumber, moves);

        [HubMethodName(HubMethods.SetDone)]
        public Task SetDone(int roundNumber, bool done) =>
            _lobbies.SetDoneAsync(Context.ConnectionId, roundNumber, done);

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            // Unlike LeaveLobby, the seat is kept for a while in case they reconnect.
            await _lobbies.DisconnectAsync(Context.ConnectionId);
            await _daily.DisconnectedAsync(Context.ConnectionId);
            await _rating.DisconnectedAsync(Context.ConnectionId);
            await _mini.DisconnectedAsync(Context.ConnectionId);
            await base.OnDisconnectedAsync(exception);
        }
    }
}
