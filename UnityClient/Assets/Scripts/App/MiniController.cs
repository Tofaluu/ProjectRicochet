using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Ricochet.Client.Game;
using Ricochet.Client.Network;
using Ricochet.Client.Scratchpad;
using SharedLogic;
using UnityEngine;

namespace Ricochet.Client.App
{
    /// <summary>
    /// The mini daily: loads the day's small board, keeps its clock in step with the server's while it's on screen and sends
    /// solutions. It plays by the daily's rules, so it has a <see cref="DailyState"/> of its own.
    /// </summary>
    public class MiniController : MonoBehaviour
    {
        private const float SolvedResetDelay = 0.9f, StatusSeconds = 60f, NoticeTime = 2.5f, SlowSend = 0.7f;
        private const string StatusPrefKey = "Ricochet.Mini";

        private GameController _game;
        private ScratchpadController.SavedBoard _practice, _attempt;
        private bool _statusLoading;
        private float _statusAt = -1000f, _sentAt, _missUntil, _noticeUntil, _copiedUntil;
        private string _miss, _notice;

        public DailyState State { get; private set; } = new DailyState();
        public HomeMini Home { get; private set; } = new HomeMini();

        /// <summary>The day's mini is being loaded or was solved: its calendar is out of date.</summary>
        public event Action DayChanged;

        public bool ShowingBoard => State.Stage == DailyStage.Playing && Scratchpad.Session.Round == State.Round;
        public bool SendingSlowly => State.Submitting && Time.time > _sentAt + SlowSend;
        /// <summary>For a moment after a solve that isn't shorter than the best: what to say, else null.</summary>
        public string Miss => Time.time < _missUntil ? _miss : null;
        public bool Copied => Time.time < _copiedUntil;
        public string Notice => Time.time < _noticeUntil ? _notice : null;

        private ScratchpadController Scratchpad => _game.Scratchpad;
        private NetworkManager Network => _game.Network;

        /// <param name="today">Today's number, to tell whether the kept result is still today's.</param>
        public void Init(GameController game, int today)
        {
            _game = game;
            try
            {
                Home.OnStatus(JsonConvert.DeserializeObject<MiniStatus>(PlayerPrefs.GetString(StatusPrefKey, "")), today);
            }
            catch (JsonException)
            {
                // Unreadable: the card waits for the server.
            }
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

        // ---- The clock, like the daily's: it runs only while the unfinished board is on screen ----

        private bool ClockShouldRun => State.Stage == DailyStage.Playing && State.Number > 0 && !State.IsPerfect && Viewport.PageVisible;

        private void SyncClock()
        {
            if (ClockShouldRun == State.ClockRunning || State.Number <= 0)
                return;
            if (ClockShouldRun)
                State.Resume(Time.time);
            else
                State.Pause(Time.time);
            TellServer(State.ClockRunning);
        }

        // The server paused it when the old connection dropped.
        private void OnReconnected()
        {
            if (State.ClockRunning && ClockShouldRun)
                TellServer(true);
        }

        private async void TellServer(bool run)
        {
            DailyState state = State;
            int number = state.Number;
            try
            {
                double seconds = await (run ? Network.ResumeMiniAsync(GuestIdentity.Id, number) : Network.PauseMiniAsync(GuestIdentity.Id, number));
                if (state.Number == number)
                    state.SyncClock(seconds, Time.time);
            }
            catch (Exception)
            {
                // Offline: the local clock carries on; the server's paused when the connection dropped.
            }
        }

        // ---- Flow ----

        public async void Open(ScratchpadController.SavedBoard practice = null)
        {
            if (State.Stage == DailyStage.Loading || ShowingBoard)
                return;
            if (!State.IsActive)
                _practice = practice ?? Scratchpad.SaveBoard();
            if (!State.IsActive && State.CanReopen(Time.time))
            {
                State.Reopen();
                UsageTracker.Track("mini_open");
                ShowBoard(_attempt != null && _attempt.Round == State.Round ? _attempt : null);
                RefreshLeaderboard();
                return;
            }
            DailyState state = State;
            state.BeginLoading();
            DayChanged?.Invoke();
            try
            {
                Network.ServerUrl = _game.ServerUrl;
                string sentName = _game.PlayerName;
                DailyPuzzleInfo info = await Network.GetMiniAsync(GuestIdentity.Id, sentName, _game.NameChanged);
                _game.AdoptName(sentName, info.Name);
                if (state != State || state.Stage != DailyStage.Loading || Network.IsInLobby)
                    return; // left meanwhile
                state.OnLoaded(info, Time.time);
                Remember();
                UsageTracker.Track("mini_open");
                _attempt = null;
                ShowBoard(null);
                RefreshLeaderboard();
            }
            catch (Exception e)
            {
                if (state.Stage == DailyStage.Loading)
                    state.OnFailed(NetworkManager.DescribeError(e));
            }
        }

        // Also before the solve: its length holds the rows' place until the player is on it.
        private async void RefreshLeaderboard()
        {
            DailyState state = State;
            try
            {
                state.OnLeaderboard(await Network.GetMiniLeaderboardAsync(GuestIdentity.Id, state.Number));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Mini] Leaderboard failed: " + NetworkManager.DescribeError(e));
            }
        }

        // The attempt as it was left, or from the start; a perfect one plays the player's solution and stays locked.
        private void ShowBoard(ScratchpadController.SavedBoard attempt)
        {
            if (attempt != null && !State.IsPerfect)
            {
                Scratchpad.RestoreBoard(attempt);
                return;
            }
            Scratchpad.ShowDaily(State.Round);
            if (State.IsPerfect && State.BestSolution.Length > 0)
                Scratchpad.PlayReplays(new[] { new ReplaySegment("Your solution", State.BestSolution, 0.6f, isPerfect: true) }, 0.5f,
                    lockUntilNextBoard: true, controllable: true);
        }

        /// <summary>Closes for another puzzle: its board stays up until that one arrives, and the practice board to go back to goes along.</summary>
        public ScratchpadController.SavedBoard HandOver()
        {
            if (!State.IsActive)
                return null;
            ScratchpadController.SavedBoard practice = _practice;
            Close(backToPractice: practice == null);
            return practice;
        }

        public void Close(bool backToPractice)
        {
            if (!State.IsActive)
                return;
            if (ShowingBoard)
            {
                _attempt = Scratchpad.SaveBoard();
                Scratchpad.Session.Title = null;
            }
            State.Close();
            if (backToPractice)
            {
                if (_practice != null)
                    Scratchpad.RestoreBoard(_practice);
                else
                    Scratchpad.PlayOffline();
            }
            _practice = null;
        }

        /// <summary>The device is about to play as someone else: their mini, not the last player's.</summary>
        public void ChangePlayer()
        {
            Close(backToPractice: true);
            if (State.ClockRunning)
            {
                State.Pause(Time.time);
                TellServer(false);
            }
            State = new DailyState();
            Home = new HomeMini();
            _attempt = null;
            _statusAt = -1000f;
            PlayerPrefs.DeleteKey(StatusPrefKey);
        }

        /// <summary>Home's card, at most once a minute.</summary>
        public async void RefreshStatus()
        {
            if (_statusLoading || Time.time - _statusAt < StatusSeconds)
                return;
            _statusLoading = true;
            _statusAt = Time.time;
            HomeMini home = Home;
            try
            {
                Network.ServerUrl = _game.ServerUrl;
                MiniStatus status = await Network.GetMiniStatusAsync(GuestIdentity.Id);
                if (home != Home)
                {
                    _statusAt = -1000f; // the player changed meanwhile: ask again for this one
                    return;
                }
                home.OnStatus(status, 0);
                Keep();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Mini] " + NetworkManager.DescribeError(e));
                _statusAt = Time.time - StatusSeconds + 15f;
            }
            finally
            {
                _statusLoading = false;
            }
        }

        private void OnSolved(int moves)
        {
            if (!ShowingBoard)
                return;
            if (!State.IsImprovement(moves))
            {
                Scratchpad.View.MarkNotShorter();
                _miss = DailyState.MissLine(moves, State.BestMoves);
                _missUntil = Time.time + NoticeTime;
            }
            else
            {
                Submit(new List<Move>(Scratchpad.Session.Moves).ToArray());
                if (moves <= State.ShortestLength)
                {
                    Scratchpad.MarkShortest();
                    StartCoroutine(LockAfterBurst(State.Round));
                    return;
                }
            }
            Scratchpad.ResetAfter(SolvedResetDelay);
        }

        private IEnumerator LockAfterBurst(RoundSetup round)
        {
            yield return new WaitForSeconds(SolvedResetDelay);
            if (ShowingBoard && State.Round == round && !Scratchpad.Session.IsReplaying)
                Scratchpad.EndRound();
        }

        private async void Submit(Move[] solution)
        {
            DailyState state = State;
            state.OnSubmitting();
            _sentAt = Time.time;
            try
            {
                DailyResult result = await Network.SubmitMiniAsync(GuestIdentity.Id, state.Number, solution);
                bool first = !state.HasSolved;
                state.OnSubmitted(result);
                if (state != State)
                    return;
                Remember();
                RefreshLeaderboard();
                DayChanged?.Invoke();
                if (first)
                    UsageTracker.Track("mini_solve");
            }
            catch (Exception e)
            {
                string message = NetworkManager.DescribeError(e);
                if (message.Contains("is over"))
                    LoadNext();
                else if (state.IsActive)
                    state.OnFailed(message);
            }
        }

        public void Share()
        {
            if (ShareImage.ShareText(State.ShareText(DailyController.ShareLink, mini: true)) != ShareRoute.Sheet)
                _copiedUntil = Time.time + 1.5f;
        }

        // Midnight passed.
        private void LoadNext()
        {
            if (!State.IsActive)
                return;
            _notice = "A new mini is out!";
            _noticeUntil = Time.time + NoticeTime;
            DailyState old = State;
            old.Pause(Time.time);
            State = new DailyState();
            State.BeginLoading();
            State.OnFailed(""); // active, with nothing loaded: Open asks the server
            Open();
        }

        private void Remember()
        {
            Home.OnToday(State);
            _statusAt = Time.time;
            Keep();
        }

        private void Keep()
        {
            PlayerPrefs.SetString(StatusPrefKey, JsonConvert.SerializeObject(Home.Status));
            PlayerPrefs.Save();
        }

        private void Update()
        {
            if (_game == null)
                return;
            SyncClock();
            if (!State.IsActive)
                return;
            if (Network.IsInLobby)
            {
                Close(backToPractice: false);
                return;
            }
            if (!ShowingBoard)
                return;
            Scratchpad.Session.Title = State.IsPerfect ? "Mini  ·  perfect!" : State.HasSolved ? $"Mini  ·  best {State.BestMoves}  ·  {DailyState.Clock(State.Elapsed(Time.time))}"
                : $"Mini  ·  {DailyState.Clock(State.Elapsed(Time.time))}";
            if (State.UntilNext(Time.time) <= 0)
                LoadNext();
        }
    }
}
