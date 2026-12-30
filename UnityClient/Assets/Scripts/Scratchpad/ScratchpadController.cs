using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Ricochet.Client.App;
using Ricochet.Client.Board;
using Ricochet.Client.Game;
using SharedLogic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Ricochet.Client.Scratchpad
{
    /// <summary>The controls that work by key or by clicking them on the controls card (<see cref="ScratchpadController.Perform"/>).</summary>
    public enum ControlAction
    {
        Undo,
        Reset,
        NewBoard,
        Hint,
        Shortest,
        ReplayPause,
        ReplayBack,
        ReplayForward,
    }

    /// <summary>
    /// Drives the <see cref="BoardSession"/> the player sees: input, replay timing, offline boards and
    /// hints, and the camera. The state lives in <see cref="Session"/>; <see cref="BoardView"/> draws the
    /// board and the UI (App/AppUI) what's around it.
    /// </summary>
    /// <remarks>
    /// Controls: click a robot (or 1-4, or Q / E / Tab along the board) to select it, arrows / WASD or drag to move,
    /// Z / Backspace to undo, R to reset, N for a new board, H for the shortest solution (offline).
    /// </remarks>
    public class ScratchpadController : MonoBehaviour
    {
        // In cells; small so a short flick counts (the move dots are there for precise moves).
        private const float MinDragDistance = 0.25f;
        // After watching another solution, its final position stays up this long before the player's attempt returns.
        private const float WatchHoldSeconds = 1f;

        [SerializeField] private BoardView _boardView;
        [SerializeField] private Camera _camera;
        [Tooltip("0 picks a random seed each board.")]
        [SerializeField] private int _seed;

        private bool _dragging;
        // On touch screens: the press is on a robot, so letting go doesn't tap anything else.
        private bool _grabbed;
        private readonly List<(float X, float Y)> _spots = new List<(float X, float Y)>();
        private Vector3 _dragStart;
        private Coroutine _replay;
        private int _lastTick;
        // Where the selected robot would stop in each direction (indexed by Direction), for the move dots.
        private readonly GridPos?[] _previewStops = new GridPos?[4];
        private bool _previewShown;

        /// <summary>What's on the board; views read it.</summary>
        public BoardSession Session { get; } = new BoardSession();
        public Camera Camera => _camera;
        public BoardView View => _boardView;

        /// <summary>The player's own move just solved the board (raised before the slide plays), with the move count.</summary>
        public event System.Action<int> Solved;
        /// <summary>
        /// Where on screen the board should be fitted (pixels, origin bottom-left), set by the UI, which reserves an area
        /// for it; null = the whole screen.
        /// </summary>
        public System.Func<Rect> BoardArea { get; set; }

        /// <summary>Extra "the player is typing" check for a UI's text fields (keys then don't move robots).</summary>
        public static System.Func<bool> TypingInOtherUI { get; set; }

        /// <summary>Set by the UI: whether a press at this screen position is on the UI (or the board is hidden), not the board.</summary>
        public static System.Func<Vector2, bool> PointerBlocked { get; set; }

        private void Start()
        {
            if (_camera == null)
                _camera = Camera.main;
            if (Session.Round == null)
                NewBoard();
        }

        /// <summary>Shows the server's board for an online round.</summary>
        public void LoadRound(RoundSetup round)
        {
            // The board arriving is the "go" after a countdown.
            bool afterCountdown = Session.IsCountingDown;
            Show(round, practice: false);
            if (afterCountdown)
                _boardView.PlayStart();
        }

        /// <summary>The first-time tutorial's board: practice, but no new board or hint (the tutorial has its own Skip).</summary>
        /// <param name="celebrateShortest">The lesson about the fewest moves: finding them gets the full celebration.</param>
        public void ShowTutorial(RoundSetup round, int shortest, bool celebrateShortest)
        {
            Show(round, practice: true);
            _tutorial = true;
            _celebrateShortest = celebrateShortest;
            _shownShortest = shortest;
            Session.Title = "Tutorial";
        }

        public bool IsTutorial => _tutorial;

        /// <summary>Selects a robot for the player (the tutorial points them at the one to move).</summary>
        public void SelectRobot(RobotColor robot) => Select(robot);

        /// <summary>The tutorial's suggested move (null = none): its stop dot pulses and a dotted trail leads there.</summary>
        public void ShowHint(Move? hint)
        {
            GridPos? stop = null;
            if (hint is Move move && Session.Round != null && Session.IsOnBoard(move.Robot))
                stop = GameRules.ComputeStop(Session.Round.Grid, Session.Robots, move.Robot, move.Direction);
            _boardView.ShowHint(hint?.Robot ?? RobotColor.Green, stop);
        }

        /// <summary>Back to offline practice (e.g. between matches): a fresh random board, N / H enabled.</summary>
        public void PlayOffline() => NewBoard();

        /// <summary>Puts the robots back at the round's start and clears the move list (same as pressing R).</summary>
        public void ResetToStart() => Apply(Session.Reset, popIn: true);

        /// <summary>Dims the board under a countdown until the next board arrives (<see cref="LoadRound"/>).</summary>
        public void ShowCountdown(float seconds, string caption)
        {
            CancelSearch();
            Session.StartCountdown(Time.time, seconds, caption);
            _dragging = false;
        }

        /// <summary>The round is over and there's nothing to replay: the board stays, locked.</summary>
        public void EndRound()
        {
            CancelSearch();
            Session.EndRound();
            _dragging = false;
        }

        /// <summary>
        /// Puts the robots back at the round's start and plays <paramref name="moves"/> one every
        /// <paramref name="stepSeconds"/>. With <paramref name="lockUntilNextBoard"/> the board stays locked
        /// on the final position until the next board; otherwise the player can carry on (R to retry).
        /// </summary>
        public void PlayReplay(IReadOnlyList<Move> moves, float stepSeconds, bool lockUntilNextBoard = true)
        {
            // A short beat on the starting position so the first move is easy to follow.
            PlayReplays(new[] { new ReplaySegment("Shortest solution", moves, stepSeconds, isShortest: true) },
                Mathf.Min(0.5f, stepSeconds), lockUntilNextBoard);
        }

        /// <summary>
        /// Plays several solutions one after another (e.g. the winner's, then the shortest), each from the
        /// round's start after <paramref name="pauseSeconds"/> on the starting position.
        /// </summary>
        /// <param name="controllable">May the player pause and step it? Default: practice replays that don't lock the
        /// board (the hint, the match history), never a round's.</param>
        public void PlayReplays(IReadOnlyList<ReplaySegment> segments, float pauseSeconds, bool lockUntilNextBoard = true,
            bool? controllable = null)
        {
            CancelSearch();
            StopReplay();
            bool canControl = controllable ?? (!lockUntilNextBoard && Session.IsPractice);
            _replayPause = pauseSeconds;
            _replayLocks = lockUntilNextBoard;
            _replayControllable = canControl;
            _replay = StartCoroutine(ReplayRoutine(segments, pauseSeconds, lockUntilNextBoard, canControl));
        }

        private IEnumerator ReplayRoutine(IReadOnlyList<ReplaySegment> segments, float pauseSeconds, bool lockUntilNextBoard,
            bool controllable)
        {
            _dragging = false;
            foreach (ReplaySegment segment in segments)
            {
                Apply(() => Session.BeginReplay(segment, controllable, lockUntilNextBoard));
                yield return Wait(pauseSeconds);
                yield return PlaySteps(segment);
            }
            _replay = null;
            Session.FinishReplays(lockUntilNextBoard);
        }

        // Steps the replay on from wherever it is (the player may have stepped it while paused).
        private IEnumerator PlaySteps(ReplaySegment segment)
        {
            while (Session.ReplayStep < segment.Moves.Count)
            {
                if (Session.ReplayPaused)
                {
                    yield return null;
                    continue;
                }
                RobotPositions before = Session.Robots;
                Session.ReplayNextMove();
                MarkPerfectEnd();
                _boardView.ShowSelection(Session.Selected);
                _boardView.ShowRobots(Session.Robots, instant: false);
                // Landings on an even beat, so a longer slide sets off earlier.
                float slide = _boardView.SlideSeconds(before, Session.Robots), next = slide;
                if (Session.ReplayStep < segment.Moves.Count
                    && GameRules.TryMove(Session.Round.Grid, Session.Robots, segment.Moves[Session.ReplayStep], out RobotPositions after))
                    next = _boardView.SlideSeconds(Session.Robots, after);
                yield return Wait(segment.StepSeconds + slide - next);
            }
        }

        // The last move of the player's own shortest solve gets the full celebration again.
        private void MarkPerfectEnd()
        {
            if (Session.CurrentReplay.IsPerfect && Session.ReplayStep == Session.CurrentReplay.Moves.Count)
                MarkShortest();
        }

        // Like WaitForSeconds, but the clock stops while the replay is paused.
        private IEnumerator Wait(float seconds)
        {
            float waited = 0f;
            while (waited < seconds)
            {
                yield return null;
                if (!Session.ReplayPaused)
                    waited += Time.deltaTime;
            }
        }

        // ---- Practice replay controls: pause/play and one move back or forward ----

        private float _replayPause;
        private bool _replayLocks;
        private bool _replayControllable;

        /// <summary>Pauses or resumes a practice replay; at its end, plays it again from the start.</summary>
        public void ToggleReplayPause()
        {
            if (!Session.CanControlReplay)
                return;
            FinishRun();
            ReplaySegment segment = Session.CurrentReplay;
            if (Session.ReplayFinished)
            {
                PlayReplays(new[] { segment }, _replayPause, _replayLocks, _replayControllable);
                return;
            }
            Session.SetReplayPaused(!Session.ReplayPaused);
            if (!Session.ReplayPaused && _replay == null)
                _replay = StartCoroutine(ContinueReplay(segment)); // stepped back after it had finished
        }

        private IEnumerator ContinueReplay(ReplaySegment segment)
        {
            yield return PlaySteps(segment);
            _replay = null;
            Session.FinishReplays(_replayLocks);
        }

        /// <summary>One move forward (+1) or back (-1) in a practice replay; pauses it.</summary>
        public void StepReplay(int direction)
        {
            if (!Session.CanControlReplay)
                return;
            FinishRun();
            Session.SetReplayPaused(true);
            if (direction > 0 ? Session.ReplayStepForward() : Session.ReplayStepBack())
            {
                if (direction > 0)
                    MarkPerfectEnd();
                _boardView.ShowSelection(Session.Selected);
                // Forward slides like the replay; back slides back along the same path, without the bump.
                _boardView.ShowRobots(Session.Robots, instant: false, quiet: direction < 0);
            }
        }

        // A quick run through the replay to another move. The session is already there; only the board still shows the way.
        private sealed class ReplayRun
        {
            public ReplaySegment Segment;
            public RobotPositions[] Path;
            public float From, StartedAt, Seconds;
            public int To;
            // Its last move is still to come, played as usual so the robot is seen reaching the target.
            public bool ThenLast;

            public int Goal => ThenLast ? To + 1 : To;
            public float At(float time) => Mathf.Lerp(From, To, (time - StartedAt) / Seconds);
        }

        private ReplayRun _run;

        /// <summary>Where a controllable replay is, or is on its way to.</summary>
        public int ReplayGoal => _run != null ? _run.Goal : Session.ReplayStep;

        /// <summary>
        /// To <paramref name="step"/> moves into a controllable replay, and pauses it: the next move over is played (or taken
        /// back) as usual, a further one is a quick run through the moves between.
        /// </summary>
        public void SeekReplay(int step)
        {
            if (!Session.CanControlReplay)
                return;
            step = Mathf.Clamp(step, 0, Session.CurrentReplay.Moves.Count);
            int away = step - ReplayGoal;
            if (away == 0)
            {
                Session.SetReplayPaused(true);
                return;
            }
            if (_run == null && Mathf.Abs(away) == 1)
            {
                StepReplay(away);
                return;
            }
            float from = _run != null ? _run.At(Time.time) : Session.ReplayStep;
            bool last = step == Session.CurrentReplay.Moves.Count;
            int to = last ? step - 1 : step;
            float wait = from >= Session.CurrentReplay.Moves.Count ? _boardView.LeaveSolve() : 0f;
            Session.SetReplayPaused(true);
            Session.SeekReplay(to);
            _run = new ReplayRun
            {
                Segment = Session.CurrentReplay, Path = Session.ReplayPath(), From = from, To = to, ThenLast = last, StartedAt = Time.time + wait,
                Seconds = Viewport.ReducedMotion ? 0.001f : Mathf.Min(0.5f, 0.18f + 0.045f * Mathf.Abs(to - from)),
            };
            _boardView.ShowSelection(Session.Selected);
        }

        private void TickRun()
        {
            if (_run == null)
                return;
            if (Session.CurrentReplay != _run.Segment)
                _run = null;
            else if (Time.time >= _run.StartedAt + _run.Seconds)
                FinishRun();
            else if (Time.time >= _run.StartedAt)
                _boardView.ShowAlong(_run.Path, _run.Segment.Moves, _run.At(Time.time));
        }

        private void FinishRun()
        {
            ReplayRun run = _run;
            _run = null;
            if (run == null || Session.CurrentReplay != run.Segment)
                return;
            _boardView.ShowAlong(run.Path, run.Segment.Moves, run.To);
            if (run.ThenLast)
                StepReplay(1);
        }

        // Space pauses/plays, comma and period step (like a video player's frame keys).
        private void HandleReplayKeys(Keyboard keyboard)
        {
            if (keyboard.spaceKey.wasPressedThisFrame) Perform(ControlAction.ReplayPause);
            if (keyboard.commaKey.wasPressedThisFrame) Perform(ControlAction.ReplayBack);
            if (keyboard.periodKey.wasPressedThisFrame) Perform(ControlAction.ReplayForward);
        }

        /// <summary>
        /// Whether a control does anything right now (the overlay greys out the ones that don't). Mirrors the keys:
        /// new board and shortest are practice only, undo/reset need a board taking moves - except that a practice
        /// hint still playing can be cut short with reset or new board - and the replay controls need a controllable replay.
        /// </summary>
        public bool CanPerform(ControlAction action)
        {
            if (_search != null)
                return action == ControlAction.NewBoard; // stops looking
            switch (action)
            {
                case ControlAction.ReplayPause:
                case ControlAction.ReplayBack:
                case ControlAction.ReplayForward:
                    return Session.CanControlReplay;
                case ControlAction.Undo:
                    return Session.AcceptsInput;
                case ControlAction.Reset:
                    return Session.AcceptsInput || Session.CanStopReplay || (Session.IsPractice && Session.IsReplaying);
                case ControlAction.NewBoard:
                    return Session.IsPractice && !_tutorial && (Session.AcceptsInput || Session.IsReplaying);
                case ControlAction.Hint:
                    return Session.IsPractice && !_tutorial && Session.AcceptsInput && !Session.IsSolved && !Session.IsHoldingReplay;
                case ControlAction.Shortest:
                    return Session.IsPractice && !_tutorial && Session.AcceptsInput;
                default:
                    return false;
            }
        }

        /// <summary>A control from the keyboard or a click on the overlay's controls card: both go through here.</summary>
        public void Perform(ControlAction action)
        {
            if (!CanPerform(action))
                return;
            if (_search != null)
            {
                CancelSearch();
                return;
            }
            switch (action)
            {
                case ControlAction.ReplayPause: ToggleReplayPause(); break;
                case ControlAction.ReplayBack: StepReplay(-1); break;
                case ControlAction.ReplayForward: StepReplay(1); break;
                case ControlAction.Undo: Undo(); break;
                case ControlAction.Reset:
                    if (!Session.AcceptsInput)
                        StopReplay(); // the practice hint, cut short
                    ResetToStart();
                    break;
                case ControlAction.NewBoard: NewBoard(); break;
                case ControlAction.Hint: RequestHint(next: true); break;
                case ControlAction.Shortest: RequestHint(next: false); break;
            }
        }

        /// <summary>
        /// During a round: plays <paramref name="segment"/> (e.g. the current best) on this board, holds the final
        /// position a moment, then puts the player's own attempt back. Cut short by anything else taking the
        /// board (the round ending, a new board).
        /// </summary>
        public void WatchSolution(ReplaySegment segment)
        {
            if (!Session.AcceptsInput)
                return;
            var attempt = new List<Move>(Session.Moves);
            StopReplay();
            _replay = StartCoroutine(WatchRoutine(segment, attempt, Session.Round));
        }

        private IEnumerator WatchRoutine(ReplaySegment segment, List<Move> attempt, RoundSetup round)
        {
            yield return ReplayRoutine(new[] { segment }, Mathf.Min(0.5f, segment.StepSeconds), lockUntilNextBoard: true,
                controllable: false);
            yield return new WaitForSeconds(WatchHoldSeconds);
            if (Session.Round == round && Session.CurrentReplay == segment && !Session.IsCountingDown)
                Apply(() => Session.Restore(attempt));
        }

        /// <summary>A finished board from the match history, as a practice board to look at and try.</summary>
        public void ShowHistoryBoard(RoundSetup round) => Show(round, practice: true);

        /// <summary>A board put aside while another screen borrows the board (the daily puzzle), to bring back as it was.</summary>
        public sealed class SavedBoard
        {
            internal RoundSetup Round;
            internal bool Practice;
            internal int Seed, Shortest;
            internal List<Move> Moves;
        }

        /// <summary>The board shown and the player's moves on it (null while a practice board is still being searched for).</summary>
        public SavedBoard SaveBoard() => Session.Round == null || _search != null ? null : new SavedBoard
        {
            Round = Session.Round,
            Practice = Session.IsPractice,
            Seed = Session.Seed,
            Shortest = _shownShortest,
            Moves = Session.IsReplaying || Session.IsSolved ? new List<Move>() : new List<Move>(Session.Moves),
        };

        /// <summary>Shows a saved board again, robots where the player left them.</summary>
        public void RestoreBoard(SavedBoard saved)
        {
            Show(saved.Round, saved.Practice, saved.Seed, deal: false);
            _shownShortest = saved.Shortest;
            if (saved.Moves.Count > 0)
                Apply(() => Session.Restore(saved.Moves));
        }

        /// <summary>The daily puzzle's board: played like a round (no new board or hint), from the join screen.</summary>
        public void ShowDaily(RoundSetup round) => Show(round, practice: false);

        /// <summary>Plays a solution on the board shown (e.g. from the match history); the player's next move starts afresh.</summary>
        public void ShowSolution(ReplaySegment segment) =>
            PlayReplays(new[] { segment }, Mathf.Min(0.5f, segment.StepSeconds), lockUntilNextBoard: false);

        private void StopReplay()
        {
            if (_replay != null)
                StopCoroutine(_replay);
            _replay = null;
            _run = null;
            Session.StopReplay();
        }

        // ---- Offline hint (H): solve in the background, then replay the shortest solution ----

        // The quicker pace of the shortest-solution replay in a lobby (a player's replay is 1 s/move).
        private const float HintStepSeconds = 0.6f;
        // Generated boards solve in well under a second; this only guards against a pathological one.
        private static readonly System.TimeSpan ShortestTimeLimit = System.TimeSpan.FromMilliseconds(60);
        private static readonly System.TimeSpan HintTimeLimit = System.TimeSpan.FromSeconds(30);
        private Task<SolverResult> _hintTask;
        private RoundSetup _hintRound;

        // The next move only, from where the robots are now; shown until they move.
        private bool _hintNext;
        private RobotPositions _hintRobots;
        private Move? _nextMove;

        private void RequestHint(bool next)
        {
            if (_hintTask != null)
                return;
            RoundSetup round = Session.Round;
            RobotPositions robots = next ? Session.Robots : round.Robots;
            _hintRound = round;
            _hintNext = next;
            _hintRobots = robots;
            Session.HintText = "Finding the shortest solution...";
#if UNITY_WEBGL && !UNITY_EDITOR
            // Browsers have no threads: solve right here (usually ~1 ms; a rare hard board stalls a moment).
            _hintTask = Task.FromResult(Solver.Solve(round.Grid, robots, round.Target, timeLimit: HintTimeLimit));
#else
            _hintTask = Task.Run(() => Solver.Solve(round.Grid, robots, round.Target, timeLimit: HintTimeLimit));
#endif
        }

        // Called every frame; applies the hint once the background solve finishes.
        private void CheckHint()
        {
            if (_hintTask == null || !_hintTask.IsCompleted)
                return;

            Task<SolverResult> task = _hintTask;
            _hintTask = null;
            if (_hintRound != Session.Round)
                return; // the board changed while solving

            if (task.IsFaulted)
            {
                Session.HintText = "Couldn't solve this board.";
                Debug.LogException(task.Exception);
                return;
            }
            SolverResult result = task.Result;
            if (!result.Solved)
            {
                Session.HintText = result.HitLimit
                    ? $"Gave up after {result.Elapsed.TotalSeconds:0} s. This board is extremely hard."
                    : "This board has no solution.";
                return;
            }
            if (_hintNext)
            {
                Session.HintText = null;
                if (!Session.AcceptsInput || !Session.Robots.Equals(_hintRobots) || result.Moves.Length == 0)
                    return;
                _nextMove = result.Moves[0];
                Select(_nextMove.Value.Robot);
                ShowHint(_nextMove);
                return;
            }
            PlayReplay(result.Moves, HintStepSeconds, lockUntilNextBoard: false);
            Session.HintText = $"Shortest solution: {result.Moves.Length} moves (found in {result.Elapsed.TotalSeconds:0.0} s). " +
                "Make a move to try it yourself.";
        }

        // ---- Practice boards: the same search as the server's (BoardSearch), a few solves per frame ----

        // Browsers have no threads, so the search runs on the main thread in slices this long; the board is
        // dimmed meanwhile, so a slow solve's hitch doesn't show.
        private const float SearchSliceSeconds = 0.025f;
        // Like the server: after this long, the longest board found so far.
        private const float PracticeSearchSeconds = 20f;
        // Shorter than the server's 5 s, as one solve blocks a frame; boards it gives up on are skipped.
        private static readonly System.TimeSpan PracticeSolverLimit = System.TimeSpan.FromSeconds(2);
        private BoardSearch _search;
        private int _searchSeed;
        private float _searchStarted;
        // The shown practice board's shortest solution length when a search found it, else 0 (unknown).
        private int _shownShortest;

        /// <summary>The practice board's shortest solution length if known (a board from the search), else 0.</summary>
        public int PracticeShortest => Session.IsPractice ? _shownShortest : 0;

        /// <summary>"Finding a board..." while a practice board is being searched for, else null.</summary>
        public string SearchStatus => _search == null ? null
            : !PuzzleMode ? "Finding a board..."
            : _search.Longest == null ? $"Finding a {_search.MinMoves}-move board..."
            : $"Finding a {_search.MinMoves}-move board...\nclosest so far: {_search.LongestMoves.Length}";

        /// <summary>
        /// Turns exact-length practice boards on (deals one, unless the board shown already has the length) or
        /// off (the board stays; N deals plain random boards again).
        /// </summary>
        /// <summary>
        /// Plain random practice boards for now, even with puzzle mode saved on (e.g. the Play with friends screen); the
        /// saved setting isn't touched. Changing it swaps a practice board that no longer fits (a puzzle board here, or a
        /// plain one once puzzle mode applies again).
        /// </summary>
        public bool PlainPractice
        {
            get => _plainPractice;
            set
            {
                if (_plainPractice == value)
                    return;
                _plainPractice = value;
                DealIfUnfit();
            }
        }

        /// <summary>With <see cref="PlainPractice"/>: mini boards (a lobby set to them).</summary>
        public bool PlainMini
        {
            get => _plainMini;
            set
            {
                if (_plainMini == value)
                    return;
                _plainMini = value;
                DealIfUnfit();
            }
        }

        private void DealIfUnfit()
        {
            if (_tutorial || !Session.IsPractice || (Session.IsReplaying && RightSize))
                return;
            if (!RightSize || (PuzzleMode ? _shownShortest != PlayerSettings.PracticeMoves : _shownShortest > 0 || _search != null))
                NewBoard();
        }

        private bool RightSize => Session.Round != null && Session.Round.Grid.Width == (MiniMode ? MiniBoard.Size : BoardGenerator.BoardSize);

        private bool _plainPractice, _plainMini;
        // The tutorial's board is shown (ShowTutorial; any other board clears it).
        private bool _tutorial, _celebrateShortest;
        private bool PuzzleMode => PlayerSettings.PracticeExact && !_plainPractice;
        private bool MiniMode => _plainPractice ? _plainMini : PlayerSettings.PracticeMini;

        public void SetPracticeMini(bool on)
        {
            if (PlayerSettings.PracticeMini == on)
                return;
            PlayerSettings.PracticeMini = on;
            if (Session.IsPractice)
                NewBoard();
        }

        public void SetPracticeExact(bool on)
        {
            PlayerSettings.PracticeExact = on;
            if (!on)
            {
                CancelSearch();
                if (Session.IsPractice && !RightSize)
                    NewBoard();
            }
            else if (Session.IsPractice && _shownShortest != PlayerSettings.PracticeMoves)
                NewBoard();
        }

        /// <summary>
        /// Saves the practice boards' length and deals a board of that length (unless the one shown already is).
        /// </summary>
        public void SetPracticeMoves(int moves)
        {
            PlayerSettings.PracticeMoves = moves;
            if (_search != null || (Session.IsPractice && _shownShortest != moves))
                NewBoard();
        }

        private void NewBoard()
        {
            _searchSeed = _seed != 0 ? _seed : Random.Range(1, int.MaxValue);
            bool mini = MiniMode;
            if (!PuzzleMode && !mini)
            {
                // Any random board, its length unknown.
                RoundSetup generated = BoardGenerator.GenerateRound(new System.Random(_searchSeed));
                Show(BoardCodec.Decode(BoardCodec.Encode(generated)), practice: true, _searchSeed);
                return;
            }
            if (Session.Round == null)
            {
                // Nothing on screen yet (the game just started): a random board to dim while searching.
                RoundSetup placeholder = mini ? MiniBoard.Generate(new System.Random(_searchSeed), RobotColor.Green)
                    : BoardGenerator.GenerateRound(new System.Random(_searchSeed));
                Show(BoardCodec.Decode(BoardCodec.Encode(placeholder)), practice: true, _searchSeed, deal: false); // dimmed while searching
            }
            // A mini of any length is searched for too: many random ones are trivial or can't be solved.
            int moves = PlayerSettings.PracticeMoves;
            _search = new BoardSearch(PuzzleMode ? moves : MatchSettings.DefaultMinMoves, new System.Random(_searchSeed), PracticeSolverLimit,
                maxMoves: PuzzleMode ? moves : MiniBoard.DefaultMaxMoves, mini: mini);
            _searchStarted = Time.realtimeSinceStartup;
            _dragging = false;
            StepSearch(); // usually done at once: no dimmed frame
        }

        private void StepSearch()
        {
            float sliceStart = Time.realtimeSinceStartup;
            do
            {
                bool outOfTime = Time.realtimeSinceStartup - _searchStarted >= PracticeSearchSeconds;
                if (_search.Step(noTimeLimit: outOfTime && _search.Longest == null) || (outOfTime && _search.Longest != null))
                {
                    RoundSetup found = _search.Longest;
                    int shortest = _search.LongestMoves.Length;
                    _search = null;
                    // Go through the wire format so the scratchpad sees exactly what a networked client would.
                    Show(BoardCodec.Decode(BoardCodec.Encode(found)), practice: true, _searchSeed);
                    _shownShortest = PuzzleMode ? shortest : 0;
                    return;
                }
            } while (Time.realtimeSinceStartup - sliceStart < SearchSliceSeconds);
        }

        private void CancelSearch() => _search = null;

        // deal: a board new to the player - its robots pop in one after another (not a board brought back as it was).
        private void Show(RoundSetup round, bool practice, int seed = 0, bool deal = true)
        {
            CancelSearch();
            _tutorial = false;
            _shownShortest = 0;
            StopReplay();
            Session.Load(round, practice, seed);
            _nextMove = null;
            _boardView.ShowHint(RobotColor.Green, null);
            _boardView.ShowPick(null);
            _boardView.Build(round, Session.Robots);
            if (deal && !Ricochet.Client.App.Viewport.ReducedMotion)
                _boardView.DealIn();
            _boardView.ShowSelection(Session.Selected);
            FrameCamera();
        }

        // Every frame, so resizing the window (or the browser) keeps the board in view.
        private void LateUpdate()
        {
            if (Session.Round != null)
                FrameCamera();
        }

        // Runs a change to the session, then shows where the robots ended up.
        private void Apply(System.Action change, bool popIn = false)
        {
            change();
            _boardView.ShowSelection(Session.Selected);
            _boardView.ShowRobots(Session.Robots, instant: true, popIn: popIn);
        }

        private void Select(RobotColor robot)
        {
            Session.Select(robot); // a robot off the board (a lesson that doesn't use it) stays unselected
            _boardView.ShowSelection(Session.Selected, picked: true);
        }

        /// <summary>A match with replays: a shortest solve's big burst and tune come in its replay, not on the solver's board.</summary>
        public bool TuneWaits { get; set; }

        private void TryMove(Direction direction)
        {
            ClearShownSolution();
            if (Session.TryMove(direction))
            {
                _boardView.ShowRobots(Session.Robots, instant: false);
                if (Session.IsSolved)
                {
                    if (!(TuneWaits && !Session.IsPractice) && IsShortest(Session.Moves.Count))
                        MarkShortest();
                    Solved?.Invoke(Session.Moves.Count);
                }
            }
        }

        /// <summary>The server's shortest length for the board, once the round or puzzle is over: a solve that matches it gets the full celebration.</summary>
        public void OnShortestKnown(int shortest)
        {
            if (shortest > 0 && Session.IsSolved && !Session.IsReplaying && Session.Moves.Count <= shortest)
                _boardView.ConfirmShortest(Session.Stops());
        }

        /// <summary>The solve that's sliding in is the shortest: the whole board celebrates when it lands, and its moves play as a tune.</summary>
        public void MarkShortest() => _boardView.MarkShortest(Session.Stops());

        // Nobody could solve the board in fewer moves. The search is quick up to about 9 moves; a harder board that takes
        // too long gets the normal celebration, unless the daily or the server's answer says otherwise.
        private bool IsShortest(int moves)
        {
            if (_tutorial && !_celebrateShortest)
                return false;
            if (_shownShortest > 0)
                return moves <= _shownShortest;
            SolverResult result = Solver.Solve(Session.Round, maxMoves: moves, timeLimit: ShortestTimeLimit);
            return result.Solved && moves <= result.Moves.Length;
        }

        /// <summary>
        /// Puts the solved board back to the start the moment its burst ends (<paramref name="seconds"/> when there is none),
        /// unless it changed meanwhile (new board, replays, the player undid) or <paramref name="stillWanted"/> says no.
        /// </summary>
        public void ResetAfter(float seconds, System.Func<bool> stillWanted = null) =>
            StartCoroutine(ResetSolvedBoard(Session.Round, seconds, stillWanted));

        private IEnumerator ResetSolvedBoard(RoundSetup round, float seconds, System.Func<bool> stillWanted)
        {
            yield return new WaitForSeconds(seconds); // by then the robot has landed
            while (Time.time < _boardView.CelebrationEnds)
                yield return null;
            if (Session.Round == round && Session.IsSolved && !Session.IsReplaying && (stillWanted == null || stillWanted()))
                ResetToStart();
        }

        private void Undo()
        {
            if (Session.IsHoldingReplay)
            {
                ClearShownSolution();
                return;
            }
            if (Session.Undo())
            {
                _boardView.ShowSelection(Session.Selected); // the robot sliding back
                _boardView.ShowRobots(Session.Robots, instant: false, quiet: true); // slides back along its path
            }
        }

        // The practice hint's solution is still on the board: snap back to the start (no diagonal slides)
        // before the player's own move.
        private void ClearShownSolution()
        {
            if (Session.IsHoldingReplay)
                Apply(Session.Reset);
        }

        private void Update()
        {
            CheckHint();
            if (_nextMove.HasValue && !(Session.AcceptsInput && Session.Robots.Equals(_hintRobots)))
            {
                _nextMove = null;
                ShowHint(null);
            }
            _boardView.ShowMode(Session.Mode, Session.IsReplaying && Session.CurrentReplay.IsPerfect);
            TickRun();
            _boardView.ShowMoves(_run != null ? Mathf.CeilToInt(_run.At(Time.time)) : Session.Moves.Count);
            Keyboard keys = Keyboard.current;
            if (keys != null && keys.mKey.wasPressedThisFrame && !IsTypingInUI())
                PlayerSettings.Muted = !PlayerSettings.Muted;
            TickCountdown();
            if (_search != null)
            {
                // N or Esc stops looking (the current board stays); robots stay put meanwhile.
                if (keys != null && !IsTypingInUI() && (keys.nKey.wasPressedThisFrame || keys.escapeKey.wasPressedThisFrame))
                    CancelSearch();
                else
                    StepSearch();
                _dragging = false;
                UpdateMovePreview();
                return;
            }
            if (!Session.AcceptsInput)
            {
                _dragging = false;
                if (keys != null && !IsTypingInUI())
                    HandleReplayKeys(keys);
                HandleHintShortcuts();
                UpdateMovePreview();
                return;
            }
            HandleKeyboard();
            HandlePointer();
            UpdateMovePreview();
        }

        // A beep on each countdown second (3, 2, 1).
        private void TickCountdown()
        {
            int second = Session.IsCountingDown ? Mathf.CeilToInt(Session.CountdownLeft(Time.time)) : 0;
            if (second != _lastTick && second > 0)
                _boardView.PlayTick();
            _lastTick = second;
        }

        // The move dots (PlayerSettings.MovePreview): where the selected robot would stop, while the player can move it.
        private void UpdateMovePreview()
        {
            // The tutorial teaches with the dots, so they show there even if the player turned them off.
            bool show = (PlayerSettings.MovePreview || _tutorial || _nextMove.HasValue) && Session.AcceptsInput && !Session.IsHoldingReplay && !Session.IsSolved
                && _search == null;
            if (show)
            {
                RobotColor robot = Session.Selected;
                GridPos from = Session.Robots[robot];
                for (int i = 0; i < _previewStops.Length; i++)
                {
                    GridPos stop = GameRules.ComputeStop(Session.Round.Grid, Session.Robots, robot, (Direction)i);
                    _previewStops[i] = stop == from ? (GridPos?)null : stop;
                }
                _boardView.ShowMovePreview(robot, _previewStops);
            }
            else if (_previewShown)
            {
                _boardView.ShowMovePreview(Session.Selected, null);
            }
            _previewShown = show;
        }

        // A click on one of the selected robot's move dots makes that move.
        private bool TryMoveToDot(GridPos cell)
        {
            if (!_previewShown)
                return false;
            for (int i = 0; i < _previewStops.Length; i++)
            {
                if (_previewStops[i] == cell)
                {
                    TryMove((Direction)i);
                    return true;
                }
            }
            return false;
        }

        // A replay of the player's choosing can be cut short (a round's can't): R back to the start, N a new board.
        private void HandleHintShortcuts()
        {
            Keyboard keyboard = Keyboard.current;
            if (!Session.IsReplaying || keyboard == null || IsTypingInUI())
                return;
            if (keyboard.rKey.wasPressedThisFrame)
                Perform(ControlAction.Reset);
            else if (keyboard.nKey.wasPressedThisFrame)
                Perform(ControlAction.NewBoard);
        }

        private void HandleKeyboard()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || IsTypingInUI())
                return;

            HandleReplayKeys(keyboard); // a finished practice replay still on the board
            if (keyboard.digit1Key.wasPressedThisFrame) Select(RobotColor.Red);
            if (keyboard.digit2Key.wasPressedThisFrame) Select(RobotColor.Blue);
            if (keyboard.digit3Key.wasPressedThisFrame) Select(RobotColor.Green);
            if (keyboard.digit4Key.wasPressedThisFrame) Select(RobotColor.Yellow);
            // Along the board: E / Tab the next robot to the right, Q / Shift+Tab the next to the left.
            bool back = keyboard.qKey.wasPressedThisFrame || (keyboard.tabKey.wasPressedThisFrame && keyboard.shiftKey.isPressed);
            bool next = keyboard.eKey.wasPressedThisFrame || (keyboard.tabKey.wasPressedThisFrame && !keyboard.shiftKey.isPressed);
            if (back || next)
            {
                Session.SelectNext(back ? -1 : 1);
                _boardView.ShowSelection(Session.Selected, picked: true);
            }

            if (keyboard.upArrowKey.wasPressedThisFrame || keyboard.wKey.wasPressedThisFrame) TryMove(Direction.Up);
            if (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame) TryMove(Direction.Right);
            if (keyboard.downArrowKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame) TryMove(Direction.Down);
            if (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame) TryMove(Direction.Left);

            if (keyboard.zKey.wasPressedThisFrame || keyboard.backspaceKey.wasPressedThisFrame) Perform(ControlAction.Undo);
            if (keyboard.rKey.wasPressedThisFrame) Perform(ControlAction.Reset);
            // Offline practice only (CanPerform); online it would give the answer away.
            if (keyboard.nKey.wasPressedThisFrame) Perform(ControlAction.NewBoard);
            if (keyboard.hKey.wasPressedThisFrame) Perform(ControlAction.Shortest);
        }

        // Typing in the UI (a name, a lobby code) shouldn't also move robots.
        private static bool IsTypingInUI() => TypingInOtherUI != null && TypingInOtherUI();

        // Press on a robot to select it; release after dragging to move it in the drag's main direction.
        // Pressing one of the move dots moves there. Pointer covers both mouse and touch.
        private void HandlePointer()
        {
            Pointer pointer = Pointer.current;
            if (pointer == null || _camera == null)
                return;

            Vector3 world = _camera.ScreenToWorldPoint(pointer.position.ReadValue());

            if (pointer.press.wasPressedThisFrame && PointerBlocked != null && PointerBlocked(pointer.position.ReadValue()))
                return;
            if (pointer.press.wasPressedThisFrame)
            {
                if (App.Viewport.TouchPrimary)
                {
                    GridState grid = Session.Round.Grid;
                    if (world.x < -0.5f || world.y < -0.5f || world.x > grid.Width + 0.5f || world.y > grid.Height + 0.5f)
                        return;
                    int spot = SpotAt(world, TouchPick.Reach(float.MaxValue));
                    _grabbed = spot >= 0 && spot < Robot.Count;
                    if (_grabbed)
                        Select((RobotColor)spot);
                    _dragging = true;
                    _dragStart = world;
                    return;
                }
                GridPos cell = BoardView.WorldToCell(world);
                if (TryMoveToDot(cell))
                    return;
                foreach (RobotColor robot in new[] { RobotColor.Red, RobotColor.Blue, RobotColor.Green, RobotColor.Yellow })
                {
                    if (Session.Robots[robot] == cell)
                    {
                        Select(robot);
                        _dragging = true;
                        _dragStart = world;
                    }
                }
            }

            if (pointer.press.wasReleasedThisFrame && _dragging)
            {
                _dragging = false;
                Vector3 delta = world - _dragStart;
                bool touch = App.Viewport.TouchPrimary;
                float cell = _camera.pixelHeight / (2f * _camera.orthographicSize) / App.Viewport.PixelRatio;
                if (delta.magnitude < (touch ? TouchPick.SwipeFrom(cell) : MinDragDistance))
                {
                    int spot = touch && !_grabbed ? SpotAt(world, TouchPick.Reach(cell)) : -1;
                    if (spot >= Robot.Count)
                        TryMove((Direction)(spot - Robot.Count));
                    else if (spot >= 0)
                        Select((RobotColor)spot);
                    return;
                }
                // A swipe that didn't start on a robot moves the selected one.
                if (Mathf.Abs(delta.x) > Mathf.Abs(delta.y))
                    TryMove(delta.x > 0 ? Direction.Right : Direction.Left);
                else
                    TryMove(delta.y > 0 ? Direction.Up : Direction.Down);
            }
        }

        // The robot (0-3) or move dot (4-7, by direction) nearest to a finger, or -1.
        private int SpotAt(Vector3 world, float reach)
        {
            _spots.Clear();
            for (int i = 0; i < Robot.Count; i++)
            {
                GridPos at = Session.Robots[(RobotColor)i];
                _spots.Add((at.X + 0.5f, at.Y + 0.5f));
            }
            foreach (GridPos? stop in _previewStops)
                _spots.Add(_previewShown && stop is GridPos dot ? (dot.X + 0.5f, dot.Y + 0.5f) : (float.MaxValue, 0f));
            return TouchPick.Nearest(world.x, world.y, _spots, reach);
        }

        // Fits the board into the area the UI reserves for it.
        public void FrameCamera()
        {
            if (_camera == null || Session?.Round == null)
                return;

            float width = Session.Round.Grid.Width;
            float height = Session.Round.Grid.Height;
            // Fit the board and its frame into the UI's area (or the whole screen), centred.
            Rect area = BoardArea != null ? BoardArea() : new Rect(0f, 0f, _camera.pixelWidth, _camera.pixelHeight);
            const float pad = 0.45f;
            float ppu = Mathf.Max(1f, Mathf.Min(area.width / (width + 2f * pad), area.height / (height + 2f * pad)));
            _camera.orthographic = true;
            _camera.orthographicSize = _camera.pixelHeight / ppu / 2f;
            _camera.transform.position = new Vector3(
                width / 2f + (_camera.pixelWidth / 2f - area.center.x) / ppu,
                height / 2f + (_camera.pixelHeight / 2f - area.center.y) / ppu, -10f);
        }
    }
}
