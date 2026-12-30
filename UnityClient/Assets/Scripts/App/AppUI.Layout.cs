using Ricochet.Client.Board;
using Ricochet.Client.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ricochet.Client.App
{
    // The layout for the screen's shape, picked every frame from its size in CSS pixels (Viewport):
    //  - Desktop: landscape screens (desktops, laptops, tablets held sideways) - the UXML's own layout, scaled with the
    //    screen exactly as before.
    //  - Compact: upright screens (phones, tablets held upright) and narrow windows - top bar, the board with its controls,
    //    the screen's panel below it, the nav as a bottom tab bar (.app--compact in App.uss), sized in CSS pixels so text
    //    and buttons are finger-sized. Compact Home hides the board so the cards get the room.
    //  - Rotate: a phone held sideways is too short for either, so it asks to be turned upright.
    // In the compact layout the side panel is a sheet over the board: a handle with a one-line summary sits under the
    // board, and tapping or dragging it slides the panel up over the board (or back down). Menu screens (Play, Lobby)
    // open with it up, play screens (Practice, Daily, Match) with it down; Home has no board, just the panel.
    public partial class AppUI
    {
        private enum Layout { Desktop, Compact, Rotate }

        private const float CompactBelowWidth = 760f;   // CSS px: narrower landscape windows use the compact layout too
        private const float RotateBelowHeight = 500f;   // CSS px: landscape this short (a phone) asks to be turned
        private const float CompactDesignWidth = 430f;  // CSS px: wider compact screens (tablets) scale up a little...
        private const float CompactMaxZoom = 1.25f;     // ...up to this
        private const float SheetHeadHeight = 48f;      // the sheet's handle + summary row
        private const float SheetTuck = 12f;            // the panel reaches this far under the head, or the board shows at its round corners
        private const float SheetEase = 14f;            // how fast the sheet slides (per second, exponential)
        private const float ShortBelowHeight = 960f;   // panel units
        private const float MediumBelowWidth = 1400f;   // panel units: a narrower desktop layout (tablets held sideways)

        private Layout _layout = Layout.Desktop;
        private PanelSettings _panelSettings;
        private VisualElement _app, _nav, _practiceKeys;
        private Button _topbarSettings;
        private Label _topbarAvatar;
        private int _cameraMask = ~0;
        private bool _boardCulled;
        private bool _medium, _shortLabels;
        private ScrollerVisibility _desktopScroller;

        private VisualElement _stage, _stageHead, _boardControls, _sheetHead;
        private Label _sheetSummary, _sheetToggle;
        private int _burstFrame = -2;
        private float _burstAskedAt, _burstDone;

        /// <summary>
        /// Asked every frame after a solve: whether the burst has painted the board's frame, so the result can slide up over it.
        /// The moment is remembered, as the board may go back to its start before it.
        /// </summary>
        private bool BurstDone()
        {
            if (Time.frameCount > _burstFrame + 1)
                (_burstAskedAt, _burstDone) = (Time.time, 0f);
            _burstFrame = Time.frameCount;
            _burstDone = Mathf.Max(_burstDone, Scratchpad.View.FramePainted);
            return Time.time >= (_burstDone > 0f ? _burstDone : _burstAskedAt + 1f); // no burst (yet): the robot may still be sliding in
        }

        private float _sheetT = 1f, _sheetTarget = 1f, _sheetRange = 1f; // 0 = down (board shown), 1 = up (panel shown)
        private Screen? _sheetScreen;
        private bool _wasReplaying;
        private SheetDrag _sheetDrag;

        private bool Compact => _layout == Layout.Compact;

        // The compact sheet is (partly) up over the board: the board's tip and countdown layer stay hidden.
        private bool SheetCoversBoard => Compact && _sheetT > 0.05f;

        // A touch screen (phone, tablet): taps instead of clicks, no keyboard hints. Read once per frame in ApplyLayout.
        private bool Touch { get; set; }

        // The board isn't on screen: compact Home, or the rotate notice.
        // The daily screen hides the board until today's puzzle is on it (no flash of the practice board while it loads).
        private bool BoardHidden => _layout == Layout.Rotate || _tutorial.IsDone || Showing == Screen.Puzzles || (Compact && Showing == Screen.Home && !_tutorial.IsActive)
            || (Showing == Screen.Daily && !_daily.ShowingBoard) || (Showing == Screen.Archive && !_daily.ShowingPastBoard)
            || (Showing == Screen.Rated && !_rated.ShowingBoard) || (Showing == Screen.Mini && !_mini.ShowingBoard);

        private void InitLayout()
        {
            _app = _root.Q("app");
            _app.RegisterCallback<CustomStyleResolvedEvent>(_ => SavePageColors());
            _practiceKeys = _root.Q("practice-keys");
            _nav = _root.Q("nav");
            _topbarSettings = Click("topbar-settings", () => TogglePopover(_settings));
            _topbarAvatar = _root.Q<Label>("topbar-avatar");
            _topbarAvatar.RegisterCallback<ClickEvent>(_ => TogglePopover(_profilePopover));
            _desktopScroller = _side.verticalScrollerVisibility;

            _stage = _root.Q("stage");
            _stageHead = _stage.Q(className: "stage-head");
            _boardControls = _root.Q("board-controls");
            _sheetHead = _root.Q("sheet-head");
            foreach (VisualElement element in new[] { _stage, _stageHead, _boardControls, _boardArea })
                element.RegisterCallback<GeometryChangedEvent>(_ => SettleBoard());
            _sheetSummary = _root.Q<Label>("sheet-summary");
            _sheetToggle = _root.Q<Label>("sheet-toggle");
            _sheetHead.RegisterCallback<PointerDownEvent>(OnSheetDown);
            _sheetHead.RegisterCallback<PointerMoveEvent>(OnSheetMove);
            _sheetHead.RegisterCallback<PointerUpEvent>(OnSheetUp);
            _sheetHead.RegisterCallback<PointerCaptureOutEvent>(_ => _sheetDrag = null);
            ApplyLayoutTexts();
        }

        private void ApplyLayout()
        {
            float ratio = Viewport.PixelRatio;
            Touch = Viewport.TouchPrimary;
            float width = UnityEngine.Screen.width / ratio, height = UnityEngine.Screen.height / ratio;
            Layout layout = width >= height
                ? (height < RotateBelowHeight && width < 1000f ? Layout.Rotate : width < CompactBelowWidth ? Layout.Compact : Layout.Desktop)
                : Layout.Compact;
            // How to play's key list is for keyboards.
            _practiceKeys.style.display = Touch || layout == Layout.Compact ? DisplayStyle.None : DisplayStyle.Flex;

            if (layout == Layout.Desktop)
            {
                if (_panelSettings.scaleMode != PanelScaleMode.ScaleWithScreenSize)
                    _panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                // The compact layout's scale multiplies this mode's too: drop it (a minimized window can briefly report a
                // phone-sized screen, and the restored desktop UI came back zoomed in).
                if (_panelSettings.scale != 1f)
                    _panelSettings.scale = 1f;
            }
            else
            {
                float scale = ratio * Mathf.Clamp(width / CompactDesignWidth, 1f, CompactMaxZoom);
                if (_panelSettings.scaleMode != PanelScaleMode.ConstantPixelSize)
                    _panelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
                if (Mathf.Abs(_panelSettings.scale - scale) > 0.001f)
                    _panelSettings.scale = scale;
            }

            if (layout != _layout)
            {
                _layout = layout;
                _app.EnableInClassList("app--compact", layout == Layout.Compact);
                _app.EnableInClassList("app--rotate", layout == Layout.Rotate);
                // The nav is the sidebar (first) on desktop and the bottom tab bar (after the main area) when compact.
                _nav.RemoveFromHierarchy();
                if (layout == Layout.Compact)
                    _app.Insert(_app.IndexOf(_main) + 1, _nav);
                else
                    _app.Insert(0, _nav);
                // One column: the leaderboard comes before the ranks.
                _root.Q(layout == Layout.Compact ? "puzzles-right" : "puzzles-left").Add(_root.Q("puzzles-ranks-card"));
                PlaceTrend();
                ApplyLayoutTexts();
                // Touch screens scroll the panel by dragging: no scrollbar beside the cards.
                _side.verticalScrollerVisibility = layout == Layout.Compact ? ScrollerVisibility.Hidden : _desktopScroller;
            }

            // Medium (desktop layout, under MediumBelowWidth panel units wide: tablets held sideways, small windows):
            // a narrower sidebar, side panel and margins, so the board keeps its room. 1280x720 and up stay as they are.
            bool medium = _layout == Layout.Desktop && _root.layout.width > 0f && _root.layout.width < MediumBelowWidth;
            if (medium != _medium)
            {
                _medium = medium;
                _app.EnableInClassList("app--medium", medium);
                PlaceTrend();
            }
            // Wide, short windows (a laptop browser): Home closes up so it fits without a scrollbar.
            _app.EnableInClassList("app--short", _layout == Layout.Desktop && _root.layout.height < ShortBelowHeight);
            // Buttons lose their keyboard hints where there's no room or no keyboard.
            if ((Compact || _medium || Touch) != _shortLabels)
                ApplyLayoutTexts();

            if (!Compact)
            {
                // Back to the desktop layout: the sheet's sizes and positions go, and its head hides again (App.uss).
                SizeDesktopBoard();
                _sheetHead.style.display = StyleKeyword.Null;
                _side.style.paddingTop = StyleKeyword.Null;
                foreach (VisualElement element in new[] { _side, _sheetHead })
                {
                    element.style.left = StyleKeyword.Null;
                    element.style.right = StyleKeyword.Null;
                    element.style.top = StyleKeyword.Null;
                    element.style.bottom = StyleKeyword.Null;
                    element.style.visibility = StyleKeyword.Null;
                }
                _sheetScreen = null;
            }
        }

        // Home's stage is taller than the board is wide: a square area keeps the goal and the buttons beside the board.
        private void SizeDesktopBoard()
        {
            float square = Mathf.Floor(Mathf.Min(_stage.layout.width,
                _main.contentRect.height - _stageHead.layout.height - _boardControls.layout.height - 32f));
            bool fits = Showing == Screen.Home && !_tutorial.IsActive && square > 0f;
            _boardArea.style.height = fits ? square : StyleKeyword.Null;
            _boardArea.style.flexGrow = fits ? 0f : StyleKeyword.Null;
        }

        // The UI is laid out after the frame's updates: without this the board would follow a frame late, and show in the
        // last screen's place for that frame.
        private void SettleBoard()
        {
            if (_shownFrame == Time.frameCount)
            {
                if (Compact)
                    ShowSheet(Showing);
                else
                    SizeDesktopBoard();
            }
            Scratchpad.FrameCamera();
        }

        private void ApplyLayoutTexts()
        {
            bool compact = Compact;
            _shortLabels = compact || _medium || Touch;
            bool tap = compact || Touch;
            _navDaily.text = compact ? "Daily" : "Daily puzzle";
            _navMini.text = compact ? "Mini" : "Mini daily";
            _navPlay.text = compact ? "Friends" : "Play with friends";
            _homePlayTitle.text = _shortLabels ? "Friends" : "Play with friends";
            _soundLabel.text = _shortLabels ? "Sound" : "Sound  (M)";
            _undo.text = _shortLabels ? "Undo" : "Undo  (Z)";
            _reset.text = _shortLabels ? "Reset" : "Reset  (R)";
            _newBoard.text = compact ? "New" : _shortLabels ? "New board" : "New board  (N)";
            _shortest.text = _shortLabels ? "Shortest" : "Shortest  (H)";
            _boardTip.text = tap
                ? "Tap a robot, then swipe anywhere."
                : "Click a robot, then a dot. Arrow keys work too.";
        }

        // Compact Home and the rotate notice hide the board: the camera stops drawing it (just the background).
        private void ShowBoardVisibility()
        {
            // The goal line and controls wait with the board on the daily screen.
            _stage.style.visibility = (Showing == Screen.Daily && !_daily.ShowingBoard) || (Showing == Screen.Archive && !_daily.ShowingPastBoard)
                || (Showing == Screen.Rated && !_rated.ShowingBoard) || (Showing == Screen.Mini && !_mini.ShowingBoard)
                ? Visibility.Hidden : Visibility.Visible;
            Camera camera = Scratchpad.Camera;
            if (camera == null || BoardHidden == _boardCulled)
                return;
            _boardCulled = BoardHidden;
            if (_boardCulled)
            {
                _cameraMask = camera.cullingMask;
                camera.cullingMask = 0;
            }
            else
                camera.cullingMask = _cameraMask;
        }

        // ---- On-screen keyboards ----

        // Phones: the keyboard covers the bottom of the page (the canvas keeps its size), which can hide the text field being
        // typed in (the lobby code sits low in the panel). While one has the focus, the panel scrolls it above the keyboard,
        // with room added under the panel's content to scroll that far.
        private void KeepFieldAboveKeyboard()
        {
            TextField field = HasFocus(_codeField) ? _codeField : HasFocus(_nameField) ? _nameField
                : HasFocus(_dailyNameAsk.Field) ? _dailyNameAsk.Field : HasFocus(_miniNameAsk.Field) ? _miniNameAsk.Field : HasFocus(_puzzlesNameAsk.Field) ? _puzzlesNameAsk.Field : null;
            float covered = 0f, visibleTop = 0f, visibleBottom = 0f;
            if (Compact && field != null && Viewport.VisibleArea(out float topCss, out float heightCss))
            {
                float perCss = Viewport.PixelRatio / PanelScale; // panel units per CSS pixel
                visibleTop = topCss * perCss;
                visibleBottom = (topCss + heightCss) * perCss;
                covered = Mathf.Max(0f, _root.layout.height - visibleBottom);
            }
            if (covered < 40f)
            {
                _side.contentContainer.style.paddingBottom = StyleKeyword.Null;
                return;
            }
            _side.contentContainer.style.paddingBottom = covered;
            if (_scrollGliding)
                return;
            const float margin = 20f;
            Rect box = field.worldBound;
            float delta = box.yMax > visibleBottom - margin ? box.yMax - (visibleBottom - margin)
                : box.yMin < visibleTop + margin ? box.yMin - (visibleTop + margin) : 0f;
            if (Mathf.Abs(delta) < 2f)
                return;
            float max = Mathf.Max(0f, _side.contentContainer.layout.height - _side.contentViewport.layout.height);
            _scrollTarget = Mathf.Clamp(_side.scrollOffset.y + delta, 0f, max);
            _scrollSetTo = _side.scrollOffset.y;
            _scrollGliding = true;
        }

        // ---- The compact sheet ----

        private static bool SheetUpByDefault(Screen screen) =>
            screen == Screen.Home || screen == Screen.Puzzles || screen == Screen.Play || screen == Screen.Lobby || screen == Screen.Archive;

        // Each frame in the compact layout, after the screens have updated their labels: sizes the board so the sheet's
        // summary fits under it, and slides the sheet to where it's headed.
        private void ShowSheet(Screen screen)
        {
            if (!Compact)
                return;
            if (_tutorial.IsActive)
            {
                _sheetHead.style.display = DisplayStyle.None;
                _sheetScreen = null;
                _side.style.visibility = StyleKeyword.Null;
                _sheetT = _sheetTarget = 0f;
                float room = _main.contentRect.height - _tutorialCard.layout.height - 8f
                    - _stageHead.layout.height - _boardControls.layout.height - 12f;
                float side = Mathf.Floor(Mathf.Min(_stage.layout.width, room));
                if (side > 0f)
                    _boardArea.style.height = side;
                return;
            }
            bool home = screen == Screen.Home || screen == Screen.Puzzles; // no board, just the panel
            if (_sheetScreen != screen)
            {
                // From a screen that is all panel, the sheet is where it belongs at once: sliding there, it would cover the board.
                bool first = _sheetScreen is null or Screen.Home or Screen.Puzzles;
                _sheetScreen = screen;
                _sheetTarget = SheetUpByDefault(screen) ? 1f : 0f;
                if (first)
                    _sheetT = _sheetTarget;
            }
            // Picking a history solution in the lobby plays it on the board: bring the board into view.
            bool replaying = Session.IsReplaying;
            if ((screen == Screen.Lobby || screen == Screen.Archive) && replaying && !_wasReplaying)
                _sheetTarget = 0f;
            _wasReplaying = replaying;
            if (home)
                _sheetTarget = _sheetT = 1f;

            // The board: as wide as the stage, but short enough that the sheet's head still fits below it.
            float padTop = _main.resolvedStyle.paddingTop, padLeft = _main.resolvedStyle.paddingLeft, padRight = _main.resolvedStyle.paddingRight;
            float mainHeight = _main.layout.height;
            if (!home && mainHeight > 0f)
            {
                float room = mainHeight - padTop - _stageHead.layout.height - _boardControls.layout.height - 12f - 8f - SheetHeadHeight;
                float side = Mathf.Floor(Mathf.Min(_stage.layout.width, room));
                if (side > 0f)
                    _boardArea.style.height = side;
            }

            if (_sheetDrag == null)
            {
                _sheetT = Mathf.Lerp(_sheetT, _sheetTarget, 1f - Mathf.Exp(-SheetEase * Time.unscaledDeltaTime));
                if (Mathf.Abs(_sheetT - _sheetTarget) < 0.002f)
                    _sheetT = _sheetTarget;
            }
            float down = home ? padTop : _stage.layout.yMax + 8f, up = padTop;
            _sheetRange = Mathf.Max(1f, down - up);
            float top = Mathf.Lerp(down, up, _sheetT);

            _sheetHead.style.display = home ? DisplayStyle.None : DisplayStyle.Flex;
            _sheetHead.style.left = padLeft;
            _sheetHead.style.right = padRight;
            _sheetHead.style.top = top;
            _side.style.left = padLeft;
            _side.style.right = padRight;
            _side.style.top = home ? padTop : top + SheetHeadHeight - SheetTuck;
            _side.style.paddingTop = home ? 0f : SheetTuck;
            _side.style.bottom = 0f;

            _sheetSummary.text = SheetSummary(screen);
            _sheetToggle.text = _sheetTarget > 0.5f ? "Show board" : "More";
        }

        private string SheetSummary(Screen screen)
        {
            switch (screen)
            {
                case Screen.Practice:
                    return BoardCounter() ?? "Practice";
                case Screen.Rated:
                    RatedState rated = _rated.State;
                    if (rated.Stage == RatedStage.Playing && _speedInView)
                        return RatedState.LevelLine(rated.Status);
                    return rated.Result != null ? BoardCounter() ?? "Puzzle"
                        : Join("Puzzle", rated.Stage == RatedStage.Playing ? BoardCounter() : null);
                case Screen.Daily:
                    DailyState daily = _daily.State;
                    if (daily.Number <= 0 || daily.Stage != DailyStage.Playing)
                        return "Daily puzzle";
                    string so = daily.IsPerfect ? $"best {daily.BestMoves}/{daily.ShortestLength}" : DailyState.Clock(daily.Elapsed(Time.time));
                    return Join($"Daily #{daily.Number}", so, BoardCounter());
                case Screen.Mini:
                    DailyState mini = _mini.State;
                    if (mini.Stage != DailyStage.Playing)
                        return "Mini daily";
                    return Join("Mini", mini.IsPerfect ? $"best {mini.BestMoves}/{mini.ShortestLength}" : DailyState.Clock(mini.Elapsed(Time.time)), BoardCounter());
                case Screen.Archive:
                    PastPuzzle past = _daily.Shown.Past;
                    return past == null ? _archiveTitle.text : Join($"{_daily.Shown.Kind} #{past.Number} · {past.Date:MMM d}", BoardCounter());
                case Screen.Match:
                    MatchState match = _game.Match;
                    float now = Time.time;
                    string counter = BoardCounter();
                    switch (match.Stage)
                    {
                        case MatchStage.Countdown:
                            float left = match.CountdownLeft(now);
                            return Join(_matchTitle.text, left > 0f ? $"starts in {Mathf.CeilToInt(left)}" : "dealing");
                        case MatchStage.Dealing:
                            return Join(_matchTitle.text, "dealing");
                        case MatchStage.RoundOver:
                            return Join(_matchTitle.text, counter ?? "round over");
                    }
                    string when = match.TimerRunning ? $"{Clock(match.TimeLeft(now))} left"
                        : match.HasTimeLimit ? $"{Clock(match.TimeLimitLeft(now))} to find one"
                        : "no solution yet";
                    return Join(when, counter);
                case Screen.Lobby:
                    return Join($"Lobby {_game.Match.LobbyCode}", BoardCounter());
                case Screen.Play:
                    return Join("Play with friends", BoardCounter());
                default:
                    return "";
            }
        }

        private static string Join(params string[] parts) => string.Join(" · ", System.Array.FindAll(parts, p => !string.IsNullOrEmpty(p)));

        // The board's move counter for the sheet's summary (the compact layout has no banner): moves so far, the solve's
        // verdict, or a replay's progress. Null when there's nothing to count.
        private string BoardCounter()
        {
            BoardSession session = Session;
            if (session.Round == null)
                return null;
            int moves = session.Moves.Count;
            switch (session.Mode)
            {
                case BoardMode.PlayerReplay:
                case BoardMode.ShortestReplay:
                    int total = session.CurrentReplay.Moves.Count;
                    int step = session.ReplayFinished ? total : session.ReplayStep;
                    return step == 0 ? $"{total} {(total == 1 ? "move" : "moves")}" : $"move {step} of {total}";
                case BoardMode.RoundOver:
                    return null;
                default:
                    if (!session.IsSolved)
                        return $"{moves} {(moves == 1 ? "move" : "moves")}";
                    int best = Scratchpad.PracticeShortest;
                    return best <= 0 ? $"Solved in {moves}!" : moves <= best ? $"Solved in {moves}, the shortest!" : $"Solved in {moves} · best is {best}";
            }
        }

        // The sheet's head: a tap flips it, a flick or a drag moves it.
        private void OnSheetDown(PointerDownEvent e)
        {
            _sheetDrag = new SheetDrag(e.position.y, Time.unscaledTime, _sheetT, _sheetTarget > 0.5f, _sheetRange);
            _sheetHead.CapturePointer(e.pointerId);
        }

        private void OnSheetMove(PointerMoveEvent e)
        {
            if (_sheetDrag != null)
                _sheetT = _sheetDrag.Move(e.position.y, Time.unscaledTime);
        }

        private void OnSheetUp(PointerUpEvent e)
        {
            if (_sheetDrag == null)
                return;
            _sheetTarget = _sheetDrag.EndsUp(e.position.y, Time.unscaledTime) ? 1f : 0f;
            _sheetDrag = null;
            _sheetHead.ReleasePointer(e.pointerId);
        }

        // A press on the UI (a button, a card, a popover over the board) or on a hidden board doesn't reach the board.
        private bool PointerBlocked(Vector2 screenPosition)
        {
            if (BoardHidden || _holding)
                return true;
            if (_root.panel == null)
                return false;
            float s = PanelScale;
            var onPanel = new Vector2(screenPosition.x / s, (UnityEngine.Screen.height - screenPosition.y) / s);
            VisualElement picked = _root.panel.Pick(onPanel);
            return picked != null && _app.Contains(picked);
        }
    }
}
