using Ricochet.Client.Game;
using Ricochet.Client.Theme;
using SharedLogic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ricochet.Client.App
{
    // The mini daily: its card on Home and its screen.
    public partial class AppUI
    {
        private MiniController _mini;
        private VisualElement _homeMini, _homeMiniStreakRow, _miniStats, _miniSquares, _miniBoard, _miniRows, _miniPast, _miniStrip;
        private Label _homeMiniTitle, _homeMiniSub, _homeMiniStreak;
        private Label _miniHeader, _miniHeadline, _miniMoves, _miniMovesLabel, _miniTime, _miniStreak, _miniDetail, _miniNotice, _miniNextIn, _miniBoardEmpty;
        private Button _homeMiniPlay, _miniOn, _miniShare, _miniRetry, _miniAll;
        private StreakFlame _homeMiniFlame, _miniFlame;
        private string _shownMiniSquares, _shownMiniRows, _shownMiniStrip;
        private bool _allMiniRows;
        // The best the screen last showed, so a new one gets its moment.
        private int _miniSeen, _miniSeenNumber;

        private void BindMini()
        {
            _screens[Screen.Mini] = _root.Q("screen-mini");
            _homeMini = _root.Q("home-mini");
            _homeMini.Insert(0, new MiniIcon(Theme, 62f));
            _homeMini.RegisterCallback<ClickEvent>(_ => OpenMini());
            _homeMiniTitle = _root.Q<Label>("home-mini-title");
            _homeMiniSub = _root.Q<Label>("home-mini-sub");
            _homeMiniPlay = Click("home-mini-play", OpenMini);
            _homeMiniStreak = _root.Q<Label>("home-mini-streak");
            _homeMiniStreakRow = _homeMiniStreak.parent;
            _homeMiniFlame = new StreakFlame(Theme, 28f);
            _homeMiniStreakRow.Insert(0, _homeMiniFlame);

            _miniHeader = _root.Q<Label>("mini-header");
            _miniHeadline = _root.Q<Label>("mini-headline");
            _miniStats = _root.Q("mini-stats");
            _miniMoves = _root.Q<Label>("mini-moves");
            _miniMovesLabel = _root.Q<Label>("mini-moves-label");
            _miniTime = _root.Q<Label>("mini-time");
            _miniStreak = _root.Q<Label>("mini-streak");
            _miniFlame = FlameBeside(_miniStreak);
            _miniDetail = _root.Q<Label>("mini-detail");
            _miniSquares = _root.Q("mini-squares");
            _miniNotice = _root.Q<Label>("mini-notice");
            _miniNextIn = _root.Q<Label>("mini-next-in");
            _miniBoard = _root.Q("mini-board");
            _miniRows = _root.Q("mini-rows");
            _miniBoardEmpty = _root.Q<Label>("mini-board-empty");
            _miniAll = Click("mini-all", () => _allMiniRows = !_allMiniRows);
            _miniOn = Click("mini-on", () =>
            {
                if (DailyWaits)
                    OpenDaily();
                else
                    OpenRated();
            });
            _miniShare = Click("mini-share", _mini.Share);
            _miniRetry = Click("mini-retry", _mini.Open);
            _miniPast = _root.Q("mini-past");
            _miniStrip = _root.Q("mini-strip");
            Click("mini-see-all", () => OpenPastMini(0));
            _mini.DayChanged += _daily.RefreshMiniCalendar;
            _daily.PlayerChanging += _mini.ChangePlayer;
        }

        private void OpenPastMini(int number)
        {
            LeavePuzzles();
            _daily.OpenArchive(_daily.MiniArchive, number);
        }

        private bool DailyWaits => _daily.Home.HasData && !_daily.Home.Solved;

        private void OpenMini()
        {
            if (_game.Match.InLobby)
            {
                AskToLeave(OpenMini);
                return;
            }
            if (_mini.State.IsActive)
                return;
            LeavePuzzles();
            _allMiniRows = false;
            _mini.Open();
        }

        // Each of them borrows the board: only one at a time.
        private void LeavePuzzles()
        {
            if (_daily.State.IsActive || _daily.Shown.IsOpen)
                _daily.Close(backToPractice: true);
            _rated.Close(backToPractice: true);
            _mini.Close(backToPractice: true);
        }

        private void ShowHomeMini()
        {
            HomeMini home = _mini.Home;
            if (Current == Screen.Home && !_tutorial.IsActive)
                _mini.RefreshStatus();
            _homeMiniTitle.text = home.Title(Compact);
            _homeMiniSub.text = home.Subline(Compact);
            _homeMini.EnableInClassList("is-perfect", home.Perfect);
            _homeMiniPlay.text = home.Solved ? "Keep going" : "Play";
            Display(_homeMiniPlay, !home.Perfect);
            Display(_homeMiniStreakRow, home.Perfect && home.Streak > 0);
            _homeMiniStreak.text = home.StreakLine;
            _homeMiniFlame.Show(home.Solved ? FlameState.Lit : FlameState.Waiting, _still);
        }

        private void ShowMini()
        {
            DailyState mini = _mini.State;
            float now = Time.time;
            bool error = mini.Stage == DailyStage.Error, loading = mini.Stage == DailyStage.Loading;
            bool solved = mini.Stage == DailyStage.Playing && mini.HasSolved;
            _miniHeader.text = mini.Number > 0 ? $"MINI DAILY  ·  {mini.Weekday.ToUpperInvariant()}" : "MINI DAILY";
            string miss = solved ? _mini.Miss : null;
            _miniHeadline.EnableInClassList("is-miss", miss != null);
            _miniHeadline.text = miss ?? (_mini.SendingSlowly ? "Sending..." : loading ? "Loading today's mini..." : error ? "Couldn't load the mini"
                : mini.IsPerfect ? "Perfect solve!" : solved ? $"Solved in {mini.BestMoves} moves" : "Today's mini");
            Display(_miniStats, !error);

            // On a phone the panel slides up once the board has had its burst.
            bool newBest = solved && _miniSeenNumber == mini.Number && mini.BestMoves != _miniSeen;
            if (!newBest || !Compact || BurstDone())
            {
                if (newBest)
                {
                    if (Compact)
                        _sheetTarget = 1f;
                    if (!_still)
                    {
                        Pop(_miniMoves, "is-pop", 120, 320);
                        if (_miniSeen == 0)
                            Pop(_miniStreak, "is-pop", 500, 320);
                    }
                }
                _miniSeenNumber = mini.Number;
                _miniSeen = solved ? mini.BestMoves : 0;
                _miniFlame.Show(solved ? FlameState.Lit : FlameState.Waiting, _still, 500);
            }

            _miniMoves.text = solved ? $"{mini.BestMoves}/{mini.ShortestLength}" : "?";
            _miniMovesLabel.text = solved ? "moves" : "best possible";
            _miniTime.text = DailyState.Clock(mini.IsPerfect ? mini.BestSeconds : mini.Elapsed(now));
            _miniTime.EnableInClassList("stat-value--long", _miniTime.text.Length > 5);
            _miniStreak.text = (mini.Number > 0 ? mini.Streak : _mini.Home.Streak).ToString();
            _miniDetail.text = error ? mini.Error
                : solved && !mini.IsPerfect ? $"{mini.BestMoves} moves in {DailyState.Clock(mini.BestSeconds)}. It can be shorter." : "";
            Display(_miniDetail, _miniDetail.text.Length > 0);
            FillSquares(_miniSquares, solved ? mini.BestSolution : new Move[0], ref _shownMiniSquares);
            Display(_miniOn.parent, solved);
            _miniOn.text = DailyWaits ? "Today's daily" : "Play a puzzle";
            _miniShare.text = _mini.Copied ? "Copied!" : "Share";
            Display(_miniRetry, error);
            _miniNotice.text = _mini.Notice ?? "";
            Display(_miniNotice, _miniNotice.text.Length > 0);
            ShowMiniLeaderboard(mini, solved, error, loading);
            ShowStrip(_daily.MiniArchive, _miniPast, _miniStrip, OpenPastMini, error, ref _shownMiniStrip);
            _miniNextIn.text = mini.Stage == DailyStage.Playing ? $"Next mini in {DailyState.Countdown(mini.UntilNext(now))}" : "";
        }

        private void ShowMiniLeaderboard(DailyState mini, bool solved, bool error, bool loading)
        {
            DailyLeaderboard board = mini.Leaderboard;
            bool listed = solved && board?.Top != null && board.MyRank > 0;
            // Just solved: numbered rows hold the board's place until it comes with the player on it.
            int expected = solved && !listed && board?.Top != null ? board.Top.Length + 1 : 0;
            Display(_miniBoard, !error);
            _miniBoardEmpty.text = listed || expected > 0 ? "" : solved || loading ? "Loading..." : "Solve it to see the board.";
            Display(_miniBoardEmpty, _miniBoardEmpty.text.Length > 0);
            FillLeaderboard(_miniRows, listed ? board : null, expected, mini.BestMoves, mini.BestSeconds, _allMiniRows, ref _shownMiniRows);
            ShowAllButton(_miniAll, listed ? board.Top.Length : expected, _allMiniRows);
        }

        /// <summary>A little board with three robots.</summary>
        private sealed class MiniIcon : Drawing
        {
            private const float Cell = 10.6f, Edge = 2.8f;

            public MiniIcon(GameTheme theme, float size) : base(size)
            {
                AddToClassList("mini-icon");
                Color wood = new Color32(0xe4, 0xc2, 0x8c, 255), line = new Color32(0xc9, 0xa0, 0x68, 255), wall = new Color32(0x5a, 0x36, 0x1b, 255);
                Color goal = theme.RobotColor(RobotColor.Green);
                Part(this, draw: p =>
                {
                    Box(p, 0f, 0f, 48f, 48f, 3f, new Color32(0x6e, 0x45, 0x24, 255));
                    Box(p, Edge, Edge, 4f * Cell, 4f * Cell, 0.5f, wood);
                    for (int i = 1; i < 4; i++)
                    {
                        Line(p, 0.7f, line, Grid(i, 0f), Grid(i, 4f));
                        Line(p, 0.7f, line, Grid(0f, i), Grid(4f, i));
                    }
                    Vector2 at = Grid(2f, 1f);
                    Box(p, at.x, at.y, Cell, Cell, 0.1f, Color.Lerp(wood, goal, 0.35f));
                    p.fillColor = goal;
                    p.BeginPath();
                    p.MoveTo(On(2.5f, 1.2f));
                    p.LineTo(On(2.83f, 1.78f));
                    p.LineTo(On(2.17f, 1.78f));
                    p.ClosePath();
                    p.Fill();
                    Line(p, 1.9f, wall, Grid(2f, 1f), Grid(3f, 1f), Grid(3f, 2f));
                    Line(p, 1.9f, wall, Grid(0f, 3f), Grid(1f, 3f));
                });
                Put(RobotColor.Red, 0, 0);
                Put(RobotColor.Green, 1, 2);
                Put(RobotColor.Blue, 3, 3);

                void Put(RobotColor robot, int x, int y) =>
                    Robot(this, Edge + (x + 0.5f) * Cell, Edge + (y + 0.5f) * Cell, 4.8f, theme.RobotColor(robot));
            }

            private static Vector2 Grid(float x, float y) => new Vector2(Edge + x * Cell, Edge + y * Cell);

            private Vector2 On(float x, float y) => Grid(x, y) * K;
        }
    }
}
