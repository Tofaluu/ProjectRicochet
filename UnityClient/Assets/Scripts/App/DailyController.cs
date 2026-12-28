using System;
using Newtonsoft.Json;
using System.Collections;
using System.Collections.Generic;
using Ricochet.Client.Game;
using Ricochet.Client.Network;
using Ricochet.Client.Scratchpad;
using SharedLogic;
using UnityEngine;

namespace Ricochet.Client.App
{
    /// <summary>
    /// The daily puzzle's flow without any widgets: <see cref="Open"/> loads today's board (the server starts the player's
    /// clock), reaching the target sends the solution if it beats their best (else the "not shorter" sound), and the board
    /// goes back to the start so they can keep improving until midnight Eastern; a perfect solve locks it. State lives in
    /// <see cref="DailyState"/>; views read <see cref="State"/> and <see cref="Notice"/>. Joining a lobby ends it.
    /// Past puzzles (<see cref="Archive"/>): a calendar of every puzzle so far; picking a day puts its board up to play again
    /// (no clock, never on that day's leaderboard or the streak), with the player's own solution and the shortest to watch.
    /// </summary>
    public class DailyController : MonoBehaviour
    {
        private const float SolvedResetDelay = 0.9f;
        internal const string ShareLink = "https://playrocade.com";
        // The last streak and puzzle seen, for the home screen's card before today's puzzle is opened (opening it
        // starts the clock, so it isn't fetched just to show the card).
        private const string StreakPrefKey = "Ricochet.DailyStreak";
        private const string NumberPrefKey = "Ricochet.DailyNumber";
        // The last calendar seen, so Home's week shows the past days' results from the first frame (JSON).
        private const string CalendarPrefKey = "Ricochet.HomeCalendar";

        private GameController _game;
        // The practice board the daily puzzle took over (brought back on leaving), and the player's daily attempt (brought
        // back on returning), so switching screens shows the right board at once instead of a fresh one.
        private ScratchpadController.SavedBoard _practice, _attempt;
        private string _notice;
        private float _noticeUntil;

        public DailyState State { get; private set; } = new DailyState();
        public DailyArchive Archive { get; private set; } = new DailyArchive();
        public DailyArchive MiniArchive { get; private set; } = new DailyArchive(isMini: true);

        /// <summary>The past-puzzles screen's: the minis' while those are open, else the dailies'.</summary>
        public DailyArchive Shown => MiniArchive.IsOpen ? MiniArchive : Archive;

        /// <summary>Home's daily card (the week, how others did); loaded by <see cref="RefreshHome"/>.</summary>
        public HomeDaily Home { get; private set; } = new HomeDaily();
        private float _homeLoadedAt = -1000f;
        private bool _homeLoading;

        /// <summary>A short message to show for a moment ("A new daily puzzle is out!", an error), else null.</summary>
        public string Notice => Time.time < _noticeUntil ? _notice : null;

        private const float NoticeTime = 2.5f, SlowSend = 0.7f;
        private string _miss, _copied;
        private int _missNumber;
        private bool _copiedImage;
        private float _missUntil, _copiedUntil, _sentAt;

        /// <summary>For a moment after a solve of this puzzle that isn't shorter than the best: what to say, else null.</summary>
        public string Miss(int number) => number == _missNumber && Time.time < _missUntil ? _miss : null;

        /// <summary>For a moment after sharing copied something (the picture, or the text): what the button says, else null.</summary>
        public string Copied(bool image) => image == _copiedImage && Time.time < _copiedUntil ? _copied : null;

        /// <summary>A solution has been on its way for long enough to say so.</summary>
        public bool SendingSlowly => Time.time > _sentAt + SlowSend;

        /// <summary>The device is about to play as another guest id; then: it does.</summary>
        public event Action PlayerChanging, PlayerChanged;

        /// <summary>The streak as last seen (0 if never played on this device).</summary>
        public int KnownStreak => State.Number > 0 ? State.Streak : PlayerPrefs.GetInt(StreakPrefKey, 0);
        public int KnownNumber => State.Number > 0 ? State.Number : PlayerPrefs.GetInt(NumberPrefKey, 0);

        private ScratchpadController Scratchpad => _game.Scratchpad;
        private NetworkManager Network => _game.Network;
        private bool OnDailyBoard => State.Stage == DailyStage.Playing && Scratchpad.Session.Round == State.Round;
        private bool OnPastBoard => Shown.IsOpen && Shown.Past != null && Scratchpad.Session.Round == Shown.Past.Round;

        /// <summary>The selected past puzzle's board is on screen.</summary>
        // While the next past puzzle loads, the board shown (the last one picked, or today's when coming from it) stays up
        // rather than blanking for a moment; coming from practice it stays hidden instead (no flash of the practice board).
        public bool ShowingPastBoard => OnPastBoard || (_holdBoard && Shown.Past == null);
        private bool _holdBoard;

        /// <summary>The daily puzzle's board is on screen (false while it loads or failed: the board stays hidden then).</summary>
        public bool ShowingBoard => OnDailyBoard;

        public void Init(GameController game)
        {
            _game = game;
            Home.Predict(DateTime.UtcNow, CachedCalendar());
            Scratchpad.Solved += OnSolved;
            Viewport.PageVisibilityChanged += SyncClock;
            Network.Reconnected += OnReconnected;
        }

        private void OnDestroy()
        {
            Viewport.PageVisibilityChanged -= SyncClock;
            if (_game == null)
                return;
            if (Scratchpad != null)
                Scratchpad.Solved -= OnSolved;
            Network.Reconnected -= OnReconnected;
        }

        // ---- The clock: it runs only while today's unfinished puzzle is on screen ----

        private bool ClockShouldRun => State.Stage == DailyStage.Playing && State.Number > 0 && !State.IsPerfect && Viewport.PageVisible;

        /// <summary>
        /// Pauses or resumes the clock (and the server's) when the puzzle goes out of sight - tab hidden, window
        /// unfocused on desktop, another screen - or comes back. Every frame, and at once when the tab's visibility changes.
        /// </summary>
        private void SyncClock()
        {
            bool run = ClockShouldRun;
            if (run == State.ClockRunning || State.Number <= 0)
                return;
            int number = State.Number;
            if (run)
            {
                State.Resume(Time.time);
                TellServer(Network.ResumeDailyAsync(GuestIdentity.Id, number), number);
            }
            else
            {
                State.Pause(Time.time);
                TellServer(Network.PauseDailyAsync(GuestIdentity.Id, number), number);
            }
        }

        // The server dropped this player's clock with the old connection: start it again if it should run.
        private void OnReconnected()
        {
            if (State.ClockRunning && ClockShouldRun)
                TellServer(Network.ResumeDailyAsync(GuestIdentity.Id, State.Number), State.Number);
        }

        private async void TellServer(System.Threading.Tasks.Task<double> call, int number)
        {
            try
            {
                double seconds = await call;
                if (State.Number == number)
                    State.SyncClock(seconds, Time.time);
            }
            catch (Exception)
            {
                // Offline: the local clock carries on; the server's paused when the connection dropped.
            }
        }

        // ---- Flow ----

        public async void Open(ScratchpadController.SavedBoard practice = null)
        {
            if (State.Stage == DailyStage.Loading || OnDailyBoard)
                return; // already loading, or already on today's board (a failed load still retries)
            if (Shown.IsOpen)
                Shown.Close(); // the practice board it saved stays the one to go back to
            else if (!State.IsActive)
                _practice = practice ?? Scratchpad.SaveBoard();
            // Opened earlier this visit: show it straight away (the server already started the clock).
            if (!State.IsActive && State.CanReopen(Time.time))
            {
                State.Reopen();
                UsageTracker.Track("daily_open");
                ShowBoard(_attempt != null && _attempt.Round == State.Round ? _attempt : null);
                if (State.HasSolved)
                    RefreshLeaderboard();
                return;
            }
            State.BeginLoading();
            try
            {
                Network.ServerUrl = _game.ServerUrl;
                string sentName = _game.PlayerName;
                DailyPuzzleInfo info = await Network.GetDailyAsync(GuestIdentity.Id, sentName, _game.NameChanged);
                _game.AdoptName(sentName, info.Name);
                if (State.Stage != DailyStage.Loading || Network.IsInLobby)
                    return; // closed, or joined a lobby, meanwhile
                State.OnLoaded(info, Time.time);
                Remember();
                UsageTracker.Track("daily_open");
                _attempt = null;
                ShowBoard(null);
                if (State.HasSolved)
                    RefreshLeaderboard();
                RefreshCalendar();
                if (Archive.Streaks == null)
                    RefreshStreaks(); // ready before its tab is opened
            }
            catch (Exception e)
            {
                State.OnFailed(NetworkManager.DescribeError(e));
            }
        }

        // Today's board: the player's attempt as they left it, or from the start. Already perfect: their solution plays,
        // then the board stays on the solved position (locked: nothing to improve).
        private void ShowBoard(ScratchpadController.SavedBoard attempt)
        {
            if (State.IsPerfect && State.BestSolution.Length > 0)
            {
                Scratchpad.ShowDaily(State.Round);
                Scratchpad.PlayReplays(new[] { new ReplaySegment("Your solution", State.BestSolution, 0.6f, isPerfect: true) }, 0.5f,
                    lockUntilNextBoard: true, controllable: true); // their own solution: pause and step freely
            }
            else if (attempt != null)
                Scratchpad.RestoreBoard(attempt);
            else
                Scratchpad.ShowDaily(State.Round);
        }

        /// <summary>Closes for another puzzle: its board stays up until that one arrives, and the practice board to go back to goes along.</summary>
        public ScratchpadController.SavedBoard HandOver()
        {
            if (!State.IsActive && !Shown.IsOpen)
                return null;
            ScratchpadController.SavedBoard practice = _practice;
            Close(backToPractice: practice == null);
            return practice;
        }

        public void Close(bool backToPractice)
        {
            bool wasOnBoard = OnDailyBoard || OnPastBoard;
            if (OnDailyBoard)
                _attempt = Scratchpad.SaveBoard();
            State.Close();
            Shown.Close();
            if (wasOnBoard)
                Scratchpad.Session.Title = null;
            if (backToPractice)
            {
                if (_practice != null)
                    Scratchpad.RestoreBoard(_practice);
                else
                    Scratchpad.PlayOffline();
            }
            _practice = null;
        }

        /// <summary>
        /// The device now plays as another guest id (signed in or out): today's puzzle and the calendar are the old
        /// player's, so they're dropped (the clock paused on the server first) and, if the player was on them, loaded again.
        /// </summary>
        public void ChangePlayer(string guestId)
        {
            bool daily = State.IsActive, archive = Shown.IsOpen, minis = MiniArchive.IsOpen;
            if (State.ClockRunning && State.Number > 0)
            {
                int number = State.Number;
                State.Pause(Time.time);
                TellServer(Network.PauseDailyAsync(GuestIdentity.Id, number), number);
            }
            if (daily || archive)
                Close(backToPractice: true);
            PlayerChanging?.Invoke();
            GuestIdentity.Switch(guestId);
            PlayerChanged?.Invoke();
            State = new DailyState();
            Archive = new DailyArchive();
            MiniArchive = new DailyArchive(isMini: true);
            _attempt = null;
            PlayerPrefs.DeleteKey(StreakPrefKey);
            PlayerPrefs.DeleteKey(NumberPrefKey);
            // Home's card was the other player's: start it over and load this player's.
            PlayerPrefs.DeleteKey(CalendarPrefKey);
            Home = new HomeDaily();
            Home.Predict(DateTime.UtcNow);
            RefreshHome(force: true);
            if (daily)
                Open();
            else if (archive)
                OpenArchive(minis ? MiniArchive : Archive);
        }

        /// <summary>Shares the result as text (Wordle style: a square per move).</summary>
        public ShareRoute Share()
        {
            ShareRoute route = ShareImage.ShareText(State.ShareText(ShareLink));
            if (route != ShareRoute.Sheet)
                ShowCopied("Copied!", image: false);
            return route;
        }

        /// <summary>Shares the result as a picture of today's board as it started (colors: the robots', in RobotColor order).</summary>
        public ShareRoute ShareAsImage(string[] colors)
        {
            ShareCard card = ShareCard.ForDaily(State, ShareLink);
            card.Colors = colors;
            ShareRoute route = ShareImage.Share(JsonConvert.SerializeObject(card), State.ShareText(ShareLink));
            if (route != ShareRoute.Sheet)
                ShowCopied(route == ShareRoute.ImageCopied ? "Image copied!" : "Copied!", image: true);
            return route;
        }

        private void OnSolved(int moves)
        {
            if (OnPastBoard)
            {
                OnPastSolved(moves);
                return;
            }
            if (!OnDailyBoard)
                return;
            Move[] solution = new List<Move>(Scratchpad.Session.Moves).ToArray();
            if (!State.IsImprovement(moves))
            {
                Scratchpad.View.MarkNotShorter();
                ShowMiss(State.Number, moves, State.BestMoves);
            }
            else
            {
                Submit(solution);
                if (moves <= State.ShortestLength)
                {
                    Scratchpad.MarkShortest();
                    // The best possible: the puzzle is done; the solved board stays, locked (after the burst, which
                    // celebrates the player's own solve only while the board is still theirs).
                    StartCoroutine(LockAfterBurst(State.Round));
                    return;
                }
            }
            // Back to the start to look for a shorter one (a longer solution is a dead end).
            Scratchpad.ResetAfter(SolvedResetDelay);
        }

        private IEnumerator LockAfterBurst(RoundSetup round)
        {
            yield return new WaitForSeconds(SolvedResetDelay);
            if (Scratchpad.Session.Round == round && (State.Stage == DailyStage.Playing || OnPastBoard))
                Scratchpad.EndRound();
        }

        private async void Submit(Move[] solution)
        {
            State.OnSubmitting();
            _sentAt = Time.time;
            try
            {
                DailyResult result = await Network.SubmitDailyAsync(GuestIdentity.Id, State.Number, solution);
                bool firstSolve = !State.HasSolved;
                State.OnSubmitted(result);
                Remember();
                if (firstSolve && result.Improved)
                    UsageTracker.Track("daily_solve");
                RefreshLeaderboard();
                RefreshCalendar();
                if (firstSolve && Archive.Streaks != null)
                    RefreshStreaks();
            }
            catch (Exception e)
            {
                string message = NetworkManager.DescribeError(e);
                if (message.Contains("is over"))
                {
                    // Midnight passed while playing: today's puzzle instead.
                    Show("A new daily puzzle is out!");
                    Open();
                    return;
                }
                State.OnFailed(message);
            }
        }

        private async void RefreshLeaderboard()
        {
            try
            {
                State.OnLeaderboard(await Network.GetDailyLeaderboardAsync(GuestIdentity.Id, State.Number));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Daily] Leaderboard failed: " + NetworkManager.DescribeError(e));
            }
        }

        // ---- Past puzzles ----

        /// <summary>
        /// The past-puzzles screen of the dailies or the minis, with <paramref name="number"/> (else the latest past day) on the board. Coming from
        /// today's puzzle keeps the player's attempt for later, like any screen switch.
        /// </summary>
        public void OpenArchive(DailyArchive archive, int number = 0, ScratchpadController.SavedBoard practice = null)
        {
            _missUntil = 0f;
            _holdBoard = OnDailyBoard || OnPastBoard;
            if (State.IsActive)
            {
                if (OnDailyBoard)
                    _attempt = Scratchpad.SaveBoard();
                State.Close();
            }
            else if (!Shown.IsOpen)
                _practice = practice ?? Scratchpad.SaveBoard();
            archive.Open();
            if (number == 0)
                number = archive.LatestPast; // known already when the day's screen loaded the calendar
            if (number > 0)
                SelectPast(number);
            LoadCalendar(archive, number);
        }

        /// <summary>Puts a past day's puzzle on the board.</summary>
        public async void SelectPast(int number)
        {
            DailyArchive archive = Shown;
            if (!archive.IsOpen || number < 1 || (archive.Today > 0 && number >= archive.Today))
                return;
            if (archive.Selected == number && (archive.LoadingPast || archive.Past?.Number == number))
                return;
            archive.Select(number);
            try
            {
                // The day's leaderboard comes with it, so the card and the board change together.
                System.Threading.Tasks.Task<DailyLeaderboard> boardCall = archive.IsMini
                    ? Network.GetMiniLeaderboardAsync(GuestIdentity.Id, number) : Network.GetDailyLeaderboardAsync(GuestIdentity.Id, number);
                DailyPastInfo info = await (archive.IsMini
                    ? Network.GetPastMiniAsync(GuestIdentity.Id, number) : Network.GetPastDailyAsync(GuestIdentity.Id, number));
                DailyLeaderboard board = null;
                try
                {
                    board = await boardCall;
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[Daily] Past leaderboard failed: " + NetworkManager.DescribeError(e));
                }
                if (!archive.IsOpen || archive.Selected != number || Network.IsInLobby)
                    return;
                archive.OnPast(info);
                archive.Past.OnLeaderboard(board);
                Scratchpad.ShowDaily(archive.Past.Round);
                _holdBoard = true;
            }
            catch (Exception e)
            {
                if (archive.Selected == number)
                    archive.OnFailed(NetworkManager.DescribeError(e));
            }
        }

        private async void LoadCalendar(DailyArchive archive, int selecting)
        {
            try
            {
                Network.ServerUrl = _game.ServerUrl;
                DailyCalendar calendar = await (archive.IsMini
                    ? Network.GetMiniCalendarAsync(GuestIdentity.Id) : Network.GetDailyCalendarAsync(GuestIdentity.Id));
                archive.OnCalendar(calendar);
                if (!archive.IsMini)
                    OnHomeCalendar(calendar);
                // Nothing picked yet: the latest past day.
                if (archive.IsOpen && selecting == 0 && archive.Selected == 0)
                    SelectPast(archive.LatestPast);
            }
            catch (Exception e)
            {
                archive.OnFailed(NetworkManager.DescribeError(e));
            }
        }

        /// <summary>The mini screen's last days.</summary>
        public async void RefreshMiniCalendar()
        {
            DailyArchive archive = MiniArchive;
            try
            {
                Network.ServerUrl = _game.ServerUrl;
                archive.OnCalendar(await Network.GetMiniCalendarAsync(GuestIdentity.Id));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Mini] Calendar failed: " + NetworkManager.DescribeError(e));
            }
        }

        private async void RefreshCalendar()
        {
            try
            {
                DailyCalendar calendar = await Network.GetDailyCalendarAsync(GuestIdentity.Id);
                Archive.OnCalendar(calendar);
                OnHomeCalendar(calendar);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Daily] Calendar failed: " + NetworkManager.DescribeError(e));
            }
        }

        private void OnHomeCalendar(DailyCalendar calendar)
        {
            Home.OnCalendar(calendar);
            try
            {
                PlayerPrefs.SetString(CalendarPrefKey, Newtonsoft.Json.JsonConvert.SerializeObject(calendar));
                PlayerPrefs.Save();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Daily] Couldn't keep the calendar: " + e.Message);
            }
        }

        private static DailyCalendar CachedCalendar()
        {
            try
            {
                string json = PlayerPrefs.GetString(CalendarPrefKey, "");
                return json.Length > 0 ? Newtonsoft.Json.JsonConvert.DeserializeObject<DailyCalendar>(json) : null;
            }
            catch (Exception)
            {
                return null; // an unreadable cache just means no past results until the server answers
            }
        }

        /// <summary>
        /// Home's card: the calendar and today's leaderboard, at most once a minute unless <paramref name="force"/>. Neither
        /// starts the player's clock (only opening the puzzle does).
        /// </summary>
        public async void RefreshHome(bool force = false)
        {
            if (_homeLoading || (!force && Time.time - _homeLoadedAt < 60f))
                return;
            _homeLoading = true;
            _homeLoadedAt = Time.time;
            HomeDaily home = Home;
            try
            {
                Network.ServerUrl = _game.ServerUrl;
                DailyCalendar calendar = await Network.GetDailyCalendarAsync(GuestIdentity.Id);
                if (home != Home)
                {
                    _homeLoadedAt = -1000f; // the player changed meanwhile: this was theirs, load again
                    return;
                }
                Archive.OnCalendar(calendar);
                OnHomeCalendar(calendar);
                if (calendar.Today > 0)
                    home.OnLeaderboard(await Network.GetDailyLeaderboardAsync(GuestIdentity.Id, calendar.Today));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Daily] Home card failed: " + NetworkManager.DescribeError(e));
                _homeLoadedAt = Time.time - 45f; // try again in a quarter of a minute
            }
            finally
            {
                _homeLoading = false;
            }
        }

        public async void RefreshStreaks()
        {
            try
            {
                Network.ServerUrl = _game.ServerUrl;
                Archive.OnStreaks(await Network.GetStreakLeaderboardAsync(GuestIdentity.Id));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Daily] Streaks failed: " + NetworkManager.DescribeError(e));
            }
        }

        /// <summary>Plays the player's own best solution of the selected past puzzle (on the day or later).</summary>
        public void WatchMine()
        {
            PastPuzzle past = Shown.Past;
            if (past == null || past.MySolution.Length == 0)
                return;
            ShowPastBoard();
            Scratchpad.PlayReplays(new[] { new ReplaySegment("Your solution", past.MySolution, 0.6f, isPerfect: past.IsPerfect) }, 0.5f,
                lockUntilNextBoard: false, controllable: true);
        }

        /// <summary>Plays the selected past puzzle's shortest solution (asking the server the first time: the day is then marked as seen).</summary>
        public async void ShowShortest()
        {
            DailyArchive archive = Shown;
            PastPuzzle past = archive.Past;
            if (past == null)
                return;
            if (past.Shortest == null)
            {
                try
                {
                    archive.OnSolution(await (archive.IsMini
                        ? Network.ShowMiniSolutionAsync(GuestIdentity.Id, past.Number) : Network.ShowDailySolutionAsync(GuestIdentity.Id, past.Number)));
                }
                catch (Exception e)
                {
                    Show(NetworkManager.DescribeError(e));
                    return;
                }
                if (archive.Past != past || past.Shortest == null)
                    return;
            }
            ShowPastBoard();
            Scratchpad.PlayReplays(new[] { new ReplaySegment("Shortest solution", past.Shortest, 0.6f, isShortest: true) }, 0.5f,
                lockUntilNextBoard: false, controllable: true);
        }

        /// <summary>The selected past puzzle from the start (after a perfect solve locked it, or to try again).</summary>
        public void RestartPast()
        {
            if (Shown.Past != null)
                Scratchpad.ShowDaily(Shown.Past.Round);
        }

        // The board may have moved on (a lobby, another screen): put the past puzzle back first.
        private void ShowPastBoard()
        {
            if (!OnPastBoard)
                Scratchpad.ShowDaily(Shown.Past.Round);
        }

        private void OnPastSolved(int moves)
        {
            PastPuzzle past = Shown.Past;
            Move[] solution = new List<Move>(Scratchpad.Session.Moves).ToArray();
            if (!past.IsImprovement(moves))
            {
                Scratchpad.View.MarkNotShorter();
                ShowMiss(past.Number, moves, past.BestMoves);
            }
            else
            {
                SubmitPast(past, solution);
                if (moves <= past.ShortestLength)
                {
                    Scratchpad.MarkShortest();
                    StartCoroutine(LockAfterBurst(past.Round));
                    return;
                }
            }
            Scratchpad.ResetAfter(SolvedResetDelay);
        }

        private async void SubmitPast(PastPuzzle past, Move[] solution)
        {
            DailyArchive archive = Shown;
            past.OnSubmitting();
            _sentAt = Time.time;
            try
            {
                DailyPastResult result = await (archive.IsMini
                    ? Network.SubmitPastMiniAsync(GuestIdentity.Id, past.Number, solution) : Network.SubmitPastDailyAsync(GuestIdentity.Id, past.Number, solution));
                if (archive.Past == past)
                    archive.OnSubmitted(result);
                else
                    past.OnSubmitted(result);
            }
            catch (Exception e)
            {
                past.OnSubmitFailed();
                Show(NetworkManager.DescribeError(e));
            }
        }

        private void Remember()
        {
            PlayerPrefs.SetInt(StreakPrefKey, State.Streak);
            PlayerPrefs.SetInt(NumberPrefKey, State.Number);
        }

        private void Show(string notice)
        {
            _notice = notice;
            _noticeUntil = Time.time + NoticeTime;
        }

        private void ShowMiss(int number, int moves, int best)
        {
            _miss = DailyState.MissLine(moves, best);
            _missNumber = number;
            _missUntil = Time.time + NoticeTime;
        }

        private void ShowCopied(string text, bool image)
        {
            _copied = text;
            _copiedImage = image;
            _copiedUntil = Time.time + NoticeTime;
        }

        private void Update()
        {
            if (_game == null)
                return;
            SyncClock();
            // A lobby takes the board over.
            if ((State.IsActive || Shown.IsOpen) && Network.IsInLobby)
                Close(backToPractice: false);
            if (OnPastBoard)
            {
                PastPuzzle past = Shown.Past;
                string title = $"{Shown.Kind} #{past.Number}  ·  ";
                Scratchpad.Session.Title = title + (past.IsPerfect ? "perfect" : past.BestMoves > 0 ? $"best {past.BestMoves}" : $"{past.Date:MMM d}");
                return;
            }
            if (!OnDailyBoard)
                return;
            Scratchpad.Session.Title = State.IsPerfect ? $"Daily #{State.Number}  ·  perfect!"
                : State.HasSolved ? $"Daily #{State.Number}  ·  best {State.BestMoves}  ·  {DailyState.Clock(State.Elapsed(Time.time))}"
                : $"Daily #{State.Number}  ·  {DailyState.Clock(State.Elapsed(Time.time))}";
            if (State.UntilNext(Time.time) <= 0f && State.Stage == DailyStage.Playing)
            {
                Show("A new daily puzzle is out!");
                Open();
            }
        }
    }
}
