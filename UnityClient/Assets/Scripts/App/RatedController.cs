using System;
using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json;
using Ricochet.Client.Game;
using Ricochet.Client.Network;
using Ricochet.Client.Scratchpad;
using SharedLogic;
using UnityEngine;

namespace Ricochet.Client.App
{
    /// <summary>
    /// Rated boards without any widgets: <see cref="Open"/> puts the player's board up (the one they left, else a new one
    /// around their rating), their first solution or giving up is sent, and the answer moves their rating. State lives in
    /// <see cref="RatedState"/>. Joining a lobby ends it.
    /// </summary>
    public class RatedController : MonoBehaviour
    {
        private const float SolvedLockDelay = 0.9f;
        private const float StatusSeconds = 60f;
        private const string ShareLink = "https://playrocade.com";
        // The rating last seen, so Home shows it from the first frame.
        private const string StatusPrefKey = "Ricochet.Rating";

        private GameController _game;
        private ScratchpadController.SavedBoard _practice, _attempt;
        private float _statusAt = -1000f;
        private bool _statusLoading;
        private float _copiedUntil;
        private float _leaderboardAt = -1000f;
        private int _leaderboardPlayed;

        private readonly Dictionary<int, RankBoard> _rankBoards = new Dictionary<int, RankBoard>();
        private readonly HashSet<int> _rankBoardsAsked = new HashSet<int>();

        public RatedState State { get; private set; } = new RatedState();
        /// <summary>Null until it's loaded.</summary>
        public RatingLeaderboard Leaderboard { get; private set; }
        public bool Copied => Time.time < _copiedUntil;

        private ScratchpadController Scratchpad => _game.Scratchpad;
        private NetworkManager Network => _game.Network;

        /// <summary>The rated board is on screen (false while the first one loads: the board stays hidden then).</summary>
        public bool ShowingBoard => State.IsActive && State.Round != null && Scratchpad.Session.Round == State.Round;

        public void Init(GameController game)
        {
            _game = game;
            try
            {
                State.OnStatus(JsonConvert.DeserializeObject<RatingStatus>(PlayerPrefs.GetString(StatusPrefKey, "")));
            }
            catch (JsonException)
            {
                // Unreadable: a new player's rating until the server answers.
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

        private bool ClockShouldRun => State.Stage == RatedStage.Playing && ShowingBoard && Viewport.PageVisible;

        private void SyncClock()
        {
            bool run = ClockShouldRun;
            if (run == State.ClockRunning)
                return;
            if (run)
                State.Resume(Time.time);
            else
                State.Pause(Time.time);
            TellServer(run);
        }

        // The server paused it when the old connection dropped.
        private void OnReconnected()
        {
            if (State.ClockRunning && ClockShouldRun)
                TellServer(true);
        }

        private async void TellServer(bool run)
        {
            RatedState state = State;
            long board = state.BoardId;
            try
            {
                double seconds = await (run ? Network.ResumeRatedAsync(GuestIdentity.Id, board) : Network.PauseRatedAsync(GuestIdentity.Id, board));
                if (state.BoardId == board && state.Stage == RatedStage.Playing)
                    state.SyncClock(seconds, Time.time);
            }
            catch (Exception)
            {
                // Offline: the local clock carries on; the server's paused when the connection dropped.
            }
        }

        public void Open(ScratchpadController.SavedBoard practice = null)
        {
            if (State.IsActive)
                return;
            _practice = practice ?? Scratchpad.SaveBoard();
            State.IsActive = true;
            switch (State.Stage)
            {
                case RatedStage.Playing:
                    if (_attempt != null && _attempt.Round == State.Round)
                        Scratchpad.RestoreBoard(_attempt);
                    else
                        Scratchpad.ShowDaily(State.Round);
                    break;
                case RatedStage.Sending:
                    Scratchpad.ShowDaily(State.Round);
                    Scratchpad.EndRound();
                    break;
                case RatedStage.Loading:
                    break; // it shows when it arrives
                case RatedStage.Error:
                    Retry();
                    break;
                default:
                    Next();
                    break;
            }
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
            bool wasOnBoard = ShowingBoard;
            _attempt = wasOnBoard && State.Stage == RatedStage.Playing ? Scratchpad.SaveBoard() : null;
            State.IsActive = false;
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

        /// <summary>The device plays as someone else now: their rating and board, not the last player's.</summary>
        public void ChangePlayer()
        {
            Close(backToPractice: true);
            State = new RatedState();
            _attempt = null;
            PlayerPrefs.DeleteKey(StatusPrefKey);
            _statusAt = -1000f;
            Leaderboard = null;
            _leaderboardAt = -1000f;
            _rankBoards.Clear();
        }

        /// <summary>The board that took the player to a rank; null while it isn't known (<see cref="LoadRankBoard"/>).</summary>
        public RankBoard RankBoardOf(int rankFrom) => _rankBoards.TryGetValue(rankFrom, out RankBoard board) ? board : null;

        public bool IsLoadingRankBoard(int rankFrom) => _rankBoardsAsked.Contains(rankFrom);

        public async void LoadRankBoard(int rankFrom)
        {
            if (_rankBoards.ContainsKey(rankFrom) || !_rankBoardsAsked.Add(rankFrom))
                return;
            RatedState state = State;
            try
            {
                Network.ServerUrl = _game.ServerUrl;
                RankBoard board = await Network.GetRankBoardAsync(GuestIdentity.Id, rankFrom);
                if (state == State && board?.Board != null && board.Board.Length > 0)
                    _rankBoards[rankFrom] = board;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Rated] " + NetworkManager.DescribeError(e));
            }
            finally
            {
                _rankBoardsAsked.Remove(rankFrom);
            }
        }

        public async void Next()
        {
            if (State.Stage == RatedStage.Loading || State.Stage == RatedStage.Sending)
                return;
            RatedState state = State;
            state.BeginLoading();
            try
            {
                Network.ServerUrl = _game.ServerUrl;
                string name = _game.PlayerName;
                RatedBoard board = await Network.GetRatedBoardAsync(GuestIdentity.Id, name, _game.NameChanged);
                state.OnBoard(board, Time.time);
                if (state != State)
                    return;
                _game.AdoptName(name, board.Name);
                Remember();
                if (state.IsActive && !Network.IsInLobby)
                    Scratchpad.ShowDaily(state.Round);
            }
            catch (Exception e)
            {
                state.OnFailed(NetworkManager.DescribeError(e));
            }
        }

        public void Retry()
        {
            if (State.Resend())
                Send();
            else
                Next();
        }

        public void GiveUp()
        {
            if (!State.Finish(new Move[0], Time.time))
                return;
            Scratchpad.EndRound();
            Send();
        }

        public void WatchShortest()
        {
            if (State.Shortest == null || !State.IsActive)
                return;
            if (!ShowingBoard)
                Scratchpad.ShowDaily(State.Round);
            Scratchpad.PlayReplays(new[] { new ReplaySegment("Shortest solution", State.Shortest, 0.6f, isShortest: true) }, 0.5f,
                lockUntilNextBoard: true, controllable: true);
        }

        public void ShareLevel()
        {
            if (ShareImage.ShareText(State.ShareText(ShareLink)) != ShareRoute.Sheet)
                _copiedUntil = Time.time + 1.5f;
        }

        /// <summary>Home's rating card, at most once a minute.</summary>
        public async void RefreshStatus()
        {
            if (_statusLoading || Time.time - _statusAt < StatusSeconds)
                return;
            _statusLoading = true;
            _statusAt = Time.time;
            RatedState state = State;
            int played = state.Status.Played;
            try
            {
                Network.ServerUrl = _game.ServerUrl;
                RatingStatus status = await Network.GetRatingAsync(GuestIdentity.Id);
                // A board finished meanwhile brought a newer one.
                if (state == State && (state.Status.Played == played || status.Played > state.Status.Played))
                {
                    state.OnStatus(status);
                    Remember();
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Rated] " + NetworkManager.DescribeError(e));
                _statusAt = Time.time - StatusSeconds + 15f;
            }
            finally
            {
                _statusLoading = false;
            }
        }

        /// <summary>The Puzzles screen's leaderboard: at most once a minute, or after a board.</summary>
        public async void RefreshLeaderboard()
        {
            int played = State.Status.Played;
            if (Time.time - _leaderboardAt < StatusSeconds && played == _leaderboardPlayed)
                return;
            _leaderboardAt = Time.time;
            _leaderboardPlayed = played;
            RatedState state = State;
            try
            {
                Network.ServerUrl = _game.ServerUrl;
                RatingLeaderboard board = await Network.GetRatingLeaderboardAsync(GuestIdentity.Id);
                if (state == State)
                    Leaderboard = board;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Rated] " + NetworkManager.DescribeError(e));
                _leaderboardAt = Time.time - StatusSeconds + 15f;
            }
        }

        private void OnSolved(int moves)
        {
            if (!ShowingBoard || !State.Finish(new List<Move>(Scratchpad.Session.Moves).ToArray(), Time.time))
                return;
            StartCoroutine(LockAfterBurst(State.Round));
            Send();
        }

        // The burst celebrates only while the board is still the player's.
        private IEnumerator LockAfterBurst(RoundSetup round)
        {
            yield return new WaitForSeconds(SolvedLockDelay);
            if (ShowingBoard && State.Round == round && !Scratchpad.Session.IsReplaying)
                Scratchpad.EndRound();
        }

        private async void Send()
        {
            RatedState state = State;
            bool gaveUp = state.Moves.Length == 0;
            try
            {
                Network.ServerUrl = _game.ServerUrl;
                RatedResult result = await Network.FinishRatedBoardAsync(GuestIdentity.Id, state.BoardId, state.Moves);
                state.OnResult(result);
                if (state != State)
                    return;
                if (ShowingBoard && !gaveUp)
                    Scratchpad.OnShortestKnown(state.Shortest.Length);
                Remember();
                UsageTracker.Track("rated_board");
                if (gaveUp)
                    WatchShortest();
            }
            catch (Exception e)
            {
                state.OnFailed(NetworkManager.DescribeError(e));
            }
        }

        private void Remember()
        {
            _statusAt = Time.time;
            PlayerPrefs.SetString(StatusPrefKey, JsonConvert.SerializeObject(State.Status));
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
                Close(backToPractice: false);
            else if (ShowingBoard)
                Scratchpad.Session.Title = Scratchpad.Session.Mode == BoardMode.RoundOver && State.Result != null && State.Result.Moves > 0
                    ? $"Puzzle  ·  solved in {State.Result.Moves}" : "Puzzle";
        }
    }
}
