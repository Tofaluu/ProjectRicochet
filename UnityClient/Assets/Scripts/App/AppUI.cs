using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Ricochet.Client.Board;
using Ricochet.Client.Game;
using Ricochet.Client.Network;
using Ricochet.Client.Scratchpad;
using Ricochet.Client.Theme;
using SharedLogic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ricochet.Client.App
{
    /// <summary>
    /// The game's UI (UI Toolkit, made at runtime so the scene needn't change): a menu on the left, the board stage
    /// (goal, banner, the board itself, its controls) and a side panel whose screen depends on what the player is doing
    /// (home, practice; lobby, match and daily screens to come). Reads <see cref="GameController"/>,
    /// <see cref="DailyController"/> and the board session; the camera fits the board into the stage's board area. The
    /// look is <c>UIToolkit/Resources/Ricochet/App.uss</c> (palette variables at the top).
    /// </summary>
    public partial class AppUI : MonoBehaviour
    {
        private enum Screen { Home, Play, Practice, Lobby, Match, Daily, Archive, Puzzles, Rated }

        // Avatar colours, one per player in join order.
        private static readonly RobotColor[] AvatarColors = { RobotColor.Blue, RobotColor.Red, RobotColor.Green, RobotColor.Yellow };

        // The palette's ground, behind the board (the camera's clear colour).

        private GameController _game;
        private DailyController _daily;
        private VisualElement _root;
        private VisualElement _leavePopover;
        private Label _leaveTitle, _leaveBody;
        private Button _leaveConfirm;
        // Where a nav tab clicked in a lobby was going: asked first (the leave popover), done once the lobby is left.
        private Action _askedToGo, _afterLeave;
        private Label _paletteLabel;
        private readonly List<(Button, Palette)> _swatches = new List<(Button, Palette)>();
        private Label _boardStyleLabel;
        private readonly List<(Button, BoardStyle)> _boardSwatches = new List<(Button, BoardStyle)>();
        private Screen _chosen = Screen.Home;

        private VisualElement _main, _boardArea, _boardOverlay, _goalIcon, _replayBar, _settings, _profilePopover, _profileButton;
        private readonly TutorialState _tutorial = new TutorialState();
        // A device that has never played (checked before the first visit makes a guest id): gets the tutorial.
        private static bool _newPlayer;
        private bool _tutorialChecked;
        // What the card last showed (to re-select the robot, rise in a new line, time the auto-undo).
        private string _tutorialShown;
        private Move? _tutorialHintShown;
        private float _tutorialSolvedAt = -1f, _tutorialAstrayAt = -1f;
        private VisualElement _tutorialCard;
        private readonly List<VisualElement> _tutorialPegs = new List<VisualElement>();
        private readonly List<VisualElement> _tutorialPawns = new List<VisualElement>();
        private Label _tutorialKicker, _tutorialLine;
        private Button _tutorialSkip, _tutorialShowMe, _tutorialNext, _tutorialDaily, _tutorialHome;
        private const string TutorialDoneKey = "Ricochet.TutorialDone";

        private Label _goalLabel, _goalMeasure, _banner, _boardTip, _overlayCaption, _overlayNumber, _overlayHint;
        private Button _navHome, _navDaily, _navPuzzles, _navPlay, _navPractice, _navSettings;
        private Button _undo, _reset, _newBoard, _shortest, _replayPause, _replayBack, _replayForward;
        private readonly Dictionary<Screen, VisualElement> _screens = new Dictionary<Screen, VisualElement>();
        private VisualElement _dailySquares, _dailyRows, _dailyStats, _dailyBoard;
        private Label _dailyHeader, _dailyHeadline, _dailyMoves, _dailyMovesLabel, _dailyTime, _dailyStreak, _dailyDetail, _dailyNotice, _dailyRank, _dailyNext;
        private Button _dailyCopy, _dailyShareImage, _dailyRetry, _dailyTabToday, _dailyTabStreaks;
        private string _shownSquares, _shownRows;
        private int _pastRowsFor;
        private VisualElement _dailyPast, _dailyStrip, _archiveGrid, _archiveDay, _archiveStats;
        private Label _dailyBoardEmpty, _archiveSub, _archiveMonth, _archiveDayTitle, _archiveDayHeadline, _archiveDayDetail;
        private Label _archiveDayMoves, _archiveLaterMoves, _archiveShortest, _archiveNotice;
        private Button _archivePrev, _archiveNext, _archiveWatch, _archiveSolution;
        private string _shownStrip, _shownCalendar, _shownPastRows;
        private VisualElement _archiveBoard, _archiveRows;
        private Label _archiveBoardEmpty;
        private const int LeaderboardRows = 10;
        private bool _allRows, _allPastRows; // a leaderboard opened up past those
        private Button _dailyAll, _archiveAll;
        private bool _streaksTab; // the daily leaderboard shows streaks instead of today's results
        private Screen? _scrolledFor; // the screen the side panel's scroll belongs to
        private Label _homeDailyStreak, _playStatus, _profileAvatar, _profileName;
        // Home's daily card (Home v2): the week's columns are built in code, one per day, Monday first.
        private VisualElement _homeDaily, _homeWeek;
        private Label _homeDailyKicker, _homeDailyCorner, _homeDailyNumber, _homeDailyHeadline, _homeDailySubline;
        private Button _homeDailyPlay, _homeDailyShare;
        private Label _homePlayTitle;
        private readonly VisualElement[] _homeBars = new VisualElement[7], _homePawns = new VisualElement[7];
        private readonly Label[] _homeLetters = new Label[7];
        // What the card last showed while on Home: to raise the bars once per visit, hop the pawn when today gets solved,
        // and pop the streak when it grows.
        private bool _homeRisen;
        private WeekBarKind _homeTodaySeen = WeekBarKind.None;
        private int _homeStreakSeen = -1;
        private float _homeCopiedUntil;
        private bool _linkFailureShown;
        // The browser asks for less motion: UI animations are skipped (USS app--still).
        private bool _still;
        private VisualElement _lobbyPlayers, _lobbySettings, _lobbySettingsView, _lobbyHistory, _historyList, _matchPlayers;
        private VisualElement _lobbyStandings, _lobbyStandingsList, _lobbyCodeCard, _lobbyPlayersCard, _roundCard, _roundProgress, _roundProgressFill, _bestBox;
        private Label _lobbyTitle, _lobbySub, _lobbyCode, _lobbyCopied, _lobbyPlayersTitle, _lobbyAlone, _lobbyFeedback, _lobbyTip;
        private Label _matchTitle, _matchSub, _timerCaption, _timerValue, _timerUnit, _roundDetail, _timerSub, _matchBest, _matchBestSub;
        private Label _matchFeedback, _matchTip;
        private Button _lobbyStart, _lobbyLeave, _matchWatch, _matchDone;
        private readonly List<Action> _settingRefreshers = new List<Action>();
        private string _shownLobbyPlayers, _shownMatchPlayers, _shownHistory, _shownStandings;
        private int _historyIndex = -1; // the history board that's open (-1: none)
        private float _copiedUntil;
        private string _copiedText = "";
        private bool? _resultsOrder; // the lobby's cards are in the results' order (true) or the waiting room's (false)
        private ScrollView _side;
        private float _scrollTarget, _scrollSetTo;
        private bool _scrollGliding;
        private const float WheelStep = 60f, GlideRate = 18f;
        private TextField _nameField, _codeField, _profileNameField;
        private AccountController _account;
        private Label _profileSub, _accountTitle, _accountEmail, _accountBody, _accountMessage;
        private Button _signIn, _signOut, _deleteAccount;
        private VisualElement _accountActions, _accountConfirm;
        private readonly List<(Button Switch, Func<bool> IsOn)> _switches = new List<(Button, Func<bool>)>();
        private readonly List<(Label Value, Button Minus, Button Plus)> _steppers = new List<(Label, Button, Button)>();

        private ScratchpadController Scratchpad => _game.Scratchpad;
        private BoardSession Session => _game.Scratchpad.Session;
        private GameTheme Theme => _game.Scratchpad.View.Theme;

        // ---- Start-up: the scene holds the network and the board; the UI and its controllers are made here ----

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            var network = FindAnyObjectByType<NetworkManager>();
            var scratchpad = FindAnyObjectByType<ScratchpadController>();
            if (network == null || scratchpad == null)
                return;

            _newPlayer = !GuestIdentity.Exists && !PlayerPrefs.HasKey(TipSeenKey) && !PlayerPrefs.HasKey(TutorialDoneKey);
            var app = new GameObject("App");
            var game = app.AddComponent<GameController>();
            game.Init(network, scratchpad);
            app.AddComponent<UsageTracker>().Init(() => NetworkManager.NormalizeServerUrl(game.ServerUrl));
            var daily = app.AddComponent<DailyController>();
            daily.Init(game);
            var rated = app.AddComponent<RatedController>();
            rated.Init(game);
            app.AddComponent<AppUI>().Init(game, daily, rated);
        }

        public void Init(GameController game, DailyController daily, RatedController rated)
        {
            _game = game;
            _daily = daily;
            _rated = rated;
            _account = new AccountController(game, daily);
            _reminder = new ReminderController(game);

            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("Ricochet/RicochetTheme");
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1440, 900);
            settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 0.5f;
            settings.clearColor = false;
            _panelSettings = settings;

            var holder = new GameObject("UI Document");
            holder.SetActive(false);
            holder.transform.SetParent(transform, false);
            var document = holder.AddComponent<UIDocument>();
            document.panelSettings = settings;
            document.visualTreeAsset = Resources.Load<VisualTreeAsset>("Ricochet/App");
            holder.SetActive(true);
            _root = document.rootVisualElement;
            _root.pickingMode = PickingMode.Ignore;

            // Tab picks robots and the arrows move them, so UI Toolkit's own keyboard navigation (focus moving from button to
            // button, then into a text field, where the board stops taking keys) is off; Tab only hops between the name and
            // code fields while typing in one.
            _root.RegisterCallback<NavigationMoveEvent>(OnNavigationMove, TrickleDown.TrickleDown);

            Bind();
            _root.Query<Button>(className: "btn").ForEach(AddShadow);
            InitLayout();
            ApplyPalette();
            Palette.Changed += ApplyPalette;
            ShowBoardStyle();
            BoardStyle.Changed += () =>
            {
                ShowBoardStyle();
                Scratchpad.View?.Restyle();
            };
            Scratchpad.BoardArea = BoardAreaOnScreen;
            ScratchpadController.TypingInOtherUI = () => IsTyping() || Current == Screen.Puzzles; // the practice board is still there, unseen
            ScratchpadController.PointerBlocked = PointerBlocked;
        }

        private void OnNavigationMove(NavigationMoveEvent e)
        {
            _root.focusController.IgnoreEvent(e);
            e.StopPropagation();
            if (e.direction != NavigationMoveEvent.Direction.Next && e.direction != NavigationMoveEvent.Direction.Previous)
                return;
            if (HasFocus(_nameField))
                _codeField.Focus();
            else if (HasFocus(_codeField))
                _nameField.Focus();
        }

        private void Bind()
        {
            _main = _root.Q("main");
            _boardArea = _root.Q("board-area");
            _boardOverlay = _root.Q("board-overlay");
            _goalIcon = _root.Q("goal-icon");
            _goalLabel = _root.Q<Label>("goal-label");
            // A hidden copy of the goal sized to its text, to tell whether the full sentence fits (GoalFits).
            _goalMeasure = new Label { pickingMode = PickingMode.Ignore };
            _goalMeasure.AddToClassList("goal-label");
            _goalMeasure.style.position = Position.Absolute;
            _goalMeasure.style.visibility = Visibility.Hidden;
            _goalLabel.parent.Add(_goalMeasure);
            _banner = _root.Q<Label>("banner");
            _boardTip = _root.Q<Label>("board-tip");
            _tutorialCard = _root.Q("tutorial-card");
            _tutorialKicker = _root.Q<Label>("tutorial-kicker");
            _tutorialLine = _root.Q<Label>("tutorial-line");
            VisualElement pegs = _root.Q("tutorial-pegs"), crew = _root.Q("tutorial-crew");
            for (int i = 0; i < TutorialState.LessonCount; i++)
            {
                var peg = new VisualElement();
                peg.AddToClassList("tutorial-peg");
                pegs.Add(peg);
                _tutorialPegs.Add(peg);
                // The done screen's crew: the four robots pop up one after another.
                VisualElement pawn = Pawn("tutorial-pawn", 40f);
                pawn.AddToClassList("is-hidden");
                crew.Add(pawn);
                _tutorialPawns.Add(pawn);
            }
            _tutorialSkip = Click("tutorial-skip", () => EndTutorial(finished: false));
            _tutorialShowMe = Click("tutorial-showme", ShowMeTutorial);
            _tutorialNext = Click("tutorial-next", NextTutorialLesson);
            _tutorialDaily = Click("tutorial-daily", () => { EndTutorial(finished: true); OpenDaily(); });
            _tutorialHome = Click("tutorial-home", () => { EndTutorial(finished: true); Choose(Screen.Home); });
            Click("practice-tutorial", StartTutorial);
            Click("home-tutorial", StartTutorial);
            _overlayCaption = _root.Q<Label>("overlay-caption");
            _overlayNumber = _root.Q<Label>("overlay-number");
            _overlayHint = _root.Q<Label>("overlay-hint");
            _replayBar = _root.Q("replay-bar");
            _settings = _root.Q("settings");
            _profilePopover = _root.Q("profile-popover");
            _leavePopover = _root.Q("leave-popover");
            _leaveTitle = _root.Q<Label>("leave-title");
            _leaveBody = _root.Q<Label>("leave-body");
            _leaveConfirm = Click("leave-confirm", ConfirmLeave);
            Click("leave-stay", () => ClosePopover(_leavePopover));
            // The side panel scrolls smoothly: wheel and trackpad events move a target the panel glides to (the
            // ScrollView's own wheel handling jumps a fixed step per event, which stutters on a trackpad).
            _side = _root.Q<ScrollView>("side");
            _side.contentContainer.AddToClassList("side-content");
            _side.RegisterCallback<WheelEvent>(OnSideWheel, TrickleDown.TrickleDown);
            Viewport.ListenForWheel();

            _navHome = Click("nav-home", () => Choose(Screen.Home));
            _navDaily = Click("nav-daily", OpenDaily);
            _navPuzzles = Click("nav-puzzles", () => Choose(Screen.Puzzles));
            _navPlay = Click("nav-play", () => Choose(Screen.Play));
            _navPractice = Click("nav-practice", () => Choose(Screen.Practice));
            _navSettings = Click("nav-settings", () => TogglePopover(_settings));
            _profileButton = _root.Q("profile-button");
            _profileButton.RegisterCallback<ClickEvent>(_ => TogglePopover(_profilePopover));
            _profileSub = _root.Q<Label>("profile-sub");
            _accountTitle = _root.Q<Label>("account-title");
            _accountEmail = _root.Q<Label>("account-email");
            _accountBody = _root.Q<Label>("account-body");
            _accountMessage = _root.Q<Label>("account-message");
            _accountActions = _root.Q("account-actions");
            _accountConfirm = _root.Q("account-confirm");
            BindPasswordForm();
            _signIn = Click("account-sign-in", () =>
            {
                ClosePopover(_profilePopover); // Google's dialog takes over
                _account.SignIn();
            });
            _account.SignInFailed += () =>
            {
                if (!_profilePopover.ClassListContains("is-open"))
                    TogglePopover(_profilePopover);
            };
            _signOut = Click("account-sign-out", _account.SignOut);
            _deleteAccount = Click("account-delete", () => _account.ConfirmingDelete = true);
            Click("account-delete-cancel", () => _account.ConfirmingDelete = false);
            Click("account-delete-confirm", _account.DeleteAccount);
            _root.Q<Label>("account-privacy").RegisterCallback<ClickEvent>(_ => Application.OpenURL(PrivacyUrl));

            _undo = Click("control-undo", () => Scratchpad.Perform(ControlAction.Undo));
            _reset = Click("control-reset", () => Scratchpad.Perform(ControlAction.Reset));
            _newBoard = Click("control-new", () => Scratchpad.Perform(ControlAction.NewBoard));
            _shortest = Click("control-shortest", () => Scratchpad.Perform(ControlAction.Shortest));
            _replayPause = Click("replay-pause", () => Scratchpad.Perform(ControlAction.ReplayPause));
            _replayBack = Click("replay-back", () => Scratchpad.Perform(ControlAction.ReplayBack));
            _replayForward = Click("replay-forward", () => Scratchpad.Perform(ControlAction.ReplayForward));

            _screens[Screen.Home] = _root.Q("screen-home");
            _screens[Screen.Play] = _root.Q("screen-play");
            _screens[Screen.Practice] = _root.Q("screen-practice");
            _screens[Screen.Daily] = _root.Q("screen-daily");
            _dailyHeader = _root.Q<Label>("daily-header");
            _dailyHeadline = _root.Q<Label>("daily-headline");
            _dailyStats = _root.Q("daily-stats");
            _dailyMoves = _root.Q<Label>("daily-moves");
            _dailyMovesLabel = _root.Q<Label>("daily-moves-label");
            _dailyTime = _root.Q<Label>("daily-time");
            _dailyStreak = _root.Q<Label>("daily-streak");
            _dailyDetail = _root.Q<Label>("daily-detail");
            _dailySquares = _root.Q("daily-squares");
            _dailyNotice = _root.Q<Label>("daily-notice");
            _dailyBoard = _root.Q("daily-board");
            _dailyRank = _root.Q<Label>("daily-rank");
            _dailyRows = _root.Q("daily-rows");
            _dailyNext = _root.Q<Label>("daily-next");
            _dailyCopy = Click("daily-copy", () => _daily.Share());
            _dailyShareImage = Click("daily-share-image", ShareDailyImage);
            _dailyRetry = Click("daily-retry", _daily.Open);
            Click("daily-back", () => Choose(Screen.Practice));
            _dailyBoardEmpty = _root.Q<Label>("daily-board-empty");
            _dailyTabToday = Click("daily-tab-today", () =>
            {
                _streaksTab = false;
                _allRows = false;
            });
            _dailyAll = Click("daily-all", () => _allRows = !_allRows);
            _dailyTabStreaks = Click("daily-tab-streaks", () =>
            {
                _streaksTab = true;
                _allRows = false;
                _daily.RefreshStreaks();
            });
            _dailyPast = _root.Q("daily-past");
            _dailyStrip = _root.Q("daily-strip");
            Click("daily-see-all", () => _daily.OpenArchive());
            BindArchive();
            BindLobby();

            _homeDailyStreak = _root.Q<Label>("home-daily-streak");
            BindHome();
            _playStatus = _root.Q<Label>("play-status");
            _profileAvatar = _root.Q<Label>("profile-avatar");
            _profileName = _root.Q<Label>("profile-name");
            _homeDailyPlay = Click("home-daily-play", OpenDaily);
            _homeDailyShare = Click("home-daily-share", ShareFromHome);
            Click("home-daily-again", OpenDaily);
            Click("home-play", () => Choose(Screen.Play));
            Click("home-practice", () => Choose(Screen.Practice));
            _homePlayTitle = _root.Q<Label>("home-play-title");
            BindRated();
            Click("play-create", () => _game.CreateLobby(_nameField.value));
            Click("play-join", () => _game.Join(_codeField.value, _nameField.value));

            _nameField = _root.Q<TextField>("play-name");
            _nameField.value = _game.PlayerName;
            _nameField.RegisterValueChangedCallback(e => _game.PlayerName = e.newValue);
            // The same name from the profile popover, on any screen (both boxes stay in step via ShowProfile).
            _profileNameField = _root.Q<TextField>("profile-name-field");
            _profileNameField.value = _game.PlayerName;
            _profileNameField.RegisterValueChangedCallback(e => _game.PlayerName = e.newValue);
            BindNames();
            BindIcons();
            _profileNameField.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                    ClosePopover(_profilePopover);
            });
            _codeField = _root.Q<TextField>("play-code");
            // A click puts the caret where it lands: UI Toolkit selects all the text on focus and on mouse-up by default,
            // which flashed as a highlight.
            foreach (TextField field in new[] { _nameField, _profileNameField, _codeField })
            {
                field.selectAllOnFocus = false;
                field.selectAllOnMouseUp = false;
            }
            // Lobby codes aren't case-sensitive; show them the way the lobby does.
            _codeField.RegisterValueChangedCallback(e =>
            {
                string upper = e.newValue.ToUpperInvariant();
                if (upper != e.newValue)
                    _codeField.SetValueWithoutNotify(upper);
            });
            _codeField.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                    _game.Join(_codeField.value, _nameField.value);
            });

            AddSwitch(_root.Q("practice-puzzle-row"), "Pick the length", () => PlayerSettings.PracticeExact,
                () => Scratchpad.SetPracticeExact(!PlayerSettings.PracticeExact));
            AddStepper(_root.Q("practice-stepper-slot"));

            VisualElement settingsList = _root.Q("settings-list");
            AddSwitch(AddRow(settingsList), "Sound  (M)", () => !PlayerSettings.Muted, () => PlayerSettings.Muted = !PlayerSettings.Muted);
            AddSwitch(AddRow(settingsList), "Move dots", () => PlayerSettings.MovePreview, () => PlayerSettings.MovePreview = !PlayerSettings.MovePreview);
            AddSwitch(AddRow(settingsList), "Big burst", () => PlayerSettings.BigBurst, () => PlayerSettings.BigBurst = !PlayerSettings.BigBurst);
            AddSwitch(AddRow(settingsList), "Dashed selection ring", () => PlayerSettings.DashedSelection,
                () => PlayerSettings.DashedSelection = !PlayerSettings.DashedSelection);

            // The palette picker: a swatch per palette (its ground with its action colour inside).
            _paletteLabel = _root.Q<Label>("palette-label");
            VisualElement paletteList = _root.Q("palette-list");
            foreach (Palette palette in Palette.All)
            {
                var swatch = new Button { tooltip = palette.Name };
                swatch.AddToClassList("swatch");
                swatch.style.backgroundColor = palette.Ground;
                var dot = new VisualElement();
                dot.AddToClassList("swatch-dot");
                dot.style.backgroundColor = palette.Accent;
                swatch.Add(dot);
                swatch.clicked += () =>
                {
                    Palette.Select(palette);
                    swatch.Blur();
                };
                paletteList.Add(swatch);
                _swatches.Add((swatch, palette));
            }

            // The board picker: a swatch per board style (its tiles with its walls' colour inside; two tones: the second tone,
            // edged in the walls' colour).
            _boardStyleLabel = _root.Q<Label>("board-style-label");
            VisualElement boardList = _root.Q("board-style-list");
            foreach (BoardStyle style in BoardStyle.All)
            {
                var swatch = new Button { tooltip = style.Name };
                swatch.AddToClassList("swatch");
                swatch.style.backgroundColor = style.TileA;
                var dot = new VisualElement();
                dot.AddToClassList("swatch-dot");
                bool twoTone = style.TileB != style.TileA;
                dot.style.backgroundColor = twoTone ? style.TileB : style.Wall;
                if (twoTone)
                {
                    dot.style.borderTopWidth = dot.style.borderBottomWidth = dot.style.borderLeftWidth = dot.style.borderRightWidth = 2f;
                    dot.style.borderTopColor = dot.style.borderBottomColor = dot.style.borderLeftColor = dot.style.borderRightColor = style.Wall;
                }
                swatch.Add(dot);
                swatch.clicked += () =>
                {
                    BoardStyle.Select(style);
                    swatch.Blur();
                };
                boardList.Add(swatch);
                _boardSwatches.Add((swatch, style));
            }
        }

        private void ShowBoardStyle()
        {
            foreach ((Button swatch, BoardStyle style) in _boardSwatches)
                swatch.EnableInClassList("is-active", style == BoardStyle.Current);
            _boardStyleLabel.text = $"Board: {BoardStyle.Current.Name}";
        }

        // The UI colours the web pages outside the game use (WebGLTemplates/Ricochet/page.css: the sign-in dialog, the
        // privacy page), saved whenever #app's palette variables resolve (start-up and every palette change).
        private static readonly string[] PageColorNames =
            { "bg", "panel", "panel-2", "panel-hover", "line", "card-border", "ink", "text", "muted", "action", "action-hover", "on-action" };

        private void SavePageColors()
        {
            var colors = new Dictionary<string, Color>();
            foreach (string name in PageColorNames)
                if (_app.customStyle.TryGetValue(new CustomStyleProperty<Color>("--" + name), out Color color))
                    colors[name] = color;
            Palette.Current.RememberForLoadingPage(colors);
        }

        // Re-colours everything for the current palette: the UI's variables (a class on #app), the swatches, the board's frame.
        private void ApplyPalette()
        {
            Palette current = Palette.Current;
            foreach (Palette palette in Palette.All)
                _app.EnableInClassList(palette.UssClass, palette == current);
            foreach ((Button swatch, Palette palette) in _swatches)
                swatch.EnableInClassList("is-active", palette == current);
            _paletteLabel.text = $"Palette: {current.Name}";
            _root.Query<Button>(className: "btn").ForEach(b => b.MarkDirtyRepaint());
            Scratchpad.View?.RefreshFrame();
        }

        private void BindLobby()
        {
            _screens[Screen.Lobby] = _root.Q("screen-lobby");
            _screens[Screen.Match] = _root.Q("screen-match");
            _lobbyTitle = _root.Q<Label>("lobby-title");
            _lobbySub = _root.Q<Label>("lobby-sub");
            _lobbyStandings = _root.Q("lobby-standings");
            _lobbyStandingsList = _root.Q("lobby-standings-list");
            _lobbyCodeCard = _root.Q("lobby-code-card");
            _lobbyCode = _root.Q<Label>("lobby-code");
            _lobbyCopied = _root.Q<Label>("lobby-copied");
            _lobbyPlayersCard = _root.Q("lobby-players-card");
            _lobbyPlayersTitle = _root.Q<Label>("lobby-players-title");
            _lobbyPlayers = _root.Q("lobby-players");
            _lobbyAlone = _root.Q<Label>("lobby-alone");
            _lobbySettings = _root.Q("lobby-settings");
            _lobbySettingsView = _root.Q("lobby-settings-view");
            _lobbyFeedback = _root.Q<Label>("lobby-feedback");
            _lobbyTip = _root.Q<Label>("lobby-tip");
            _lobbyHistory = _root.Q("lobby-history");
            _historyList = _root.Q("history-list");
            _matchTitle = _root.Q<Label>("match-title");
            _matchSub = _root.Q<Label>("match-sub");
            _roundCard = _root.Q("round-card");
            _timerCaption = _root.Q<Label>("timer-caption");
            _timerValue = _root.Q<Label>("timer-value");
            _timerUnit = _root.Q<Label>("timer-unit");
            _roundDetail = _root.Q<Label>("round-detail");
            _timerSub = _root.Q<Label>("timer-sub");
            _roundProgress = _root.Q("round-progress");
            _roundProgressFill = _root.Q("round-progress-fill");
            _bestBox = _root.Q("match-best-box");
            _matchBest = _root.Q<Label>("match-best");
            _matchBestSub = _root.Q<Label>("match-best-sub");
            _matchFeedback = _root.Q<Label>("match-feedback");
            _matchTip = _root.Q<Label>("match-tip");
            _matchPlayers = _root.Q("match-players");

            Click("lobby-copy", () => Copy($"https://ricochet.thomasliu.dev/?lobby={_game.Match.LobbyCode}", "Copied! Send it to your friends."));
            Click("lobby-copy-code", () => Copy(_game.Match.LobbyCode, "Code copied."));
            _lobbyStart = Click("lobby-start", _game.StartMatch);
            _lobbyLeave = Click("lobby-leave", _game.Leave);
            Click("match-leave", _game.Leave);
            _matchWatch = Click("match-watch", _game.WatchBest);
            _matchDone = Click("match-done", _game.ToggleDone);

            // The host's settings, in groups: steppers send the change at once (the server clamps it and echoes it back).
            VisualElement list = _root.Q("lobby-settings-list");
            AddSettingsGroup(list, "Match", first: true);
            AddSettingStepper(list, "Points to win", s => s.PointsToWin, (s, v) => s.PointsToWin = v, 1,
                MatchSettings.MinPointsToWin, MatchSettings.MaxPointsToWin, v => v.ToString());
            AddSettingsGroup(list, "Timers");
            AddSettingStepper(list, "Round timer", s => s.RoundLimitSeconds, (s, v) => s.RoundLimitSeconds = v, 60,
                0, MatchSettings.MaxRoundLimitSeconds, LimitText);
            AddSettingHint(list, "Time to find a first solution.");
            // One countdown: it starts on the first solution and every shorter one starts it again (the extension is kept
            // equal to it).
            AddSettingStepper(list, "Countdown after a solution", s => s.FirstTimerSeconds,
                (s, v) => { s.FirstTimerSeconds = v; s.ExtensionSeconds = v; }, 10,
                MatchSettings.MinTimerSeconds, MatchSettings.MaxTimerSeconds, v => $"{v} s");
            AddSettingHint(list, "Each shorter solution starts it again.");
            AddSettingsGroup(list, "Boards");
            AddSettingStepper(list, "Fewest moves", s => s.MinMoves, (s, v) => s.MinMoves = v, 1,
                MatchSettings.MinMinMoves, MatchSettings.MaxMinMoves, v => v.ToString());
            AddSettingStepper(list, "Most moves", s => s.MaxMoves, (s, v) => s.MaxMoves = v, 1,
                MatchSettings.MinMinMoves, MatchSettings.MaxMinMoves, v => v.ToString());
            AddSettingsGroup(list, "During a round");
            AddSwitch(AddRow(list), "Watch the best so far", () => _game.Match.Settings != null && _game.Match.Settings.ShowBestSolution,
                () => EditSettings(s => s.ShowBestSolution = !s.ShowBestSolution));
            AddSettingHint(list, "Players who are behind can replay the current best solution.");

            // Everyone else sees the same settings, read-only.
            VisualElement view = _root.Q("lobby-settings-view-list");
            AddSettingValue(view, "Points to win", s => s.PointsToWin.ToString());
            AddSettingValue(view, "Round timer", s => LimitText(s.RoundLimitSeconds));
            AddSettingValue(view, "Countdown after a solution", s => $"{s.FirstTimerSeconds} s");
            AddSettingValue(view, "Board moves", s => s.MinMoves == s.MaxMoves ? s.MinMoves.ToString() : $"{s.MinMoves} to {s.MaxMoves}");
            AddSettingValue(view, "Watch the best so far", s => s.ShowBestSolution ? "On" : "Off");
        }

        private static string LimitText(int seconds) => seconds <= 0 ? "No limit" : $"{seconds / 60} min";

        private void Copy(string text, string notice)
        {
            Clipboard.Copy(text);
            _copiedText = notice;
            _copiedUntil = Time.time + 2.5f;
        }

        // A muted line under the setting above it, saying what it does.
        private static void AddSettingHint(VisualElement parent, string text)
        {
            var hint = new Label(text);
            hint.AddToClassList("setting-hint");
            parent.Add(hint);
        }

        private static void AddSettingsGroup(VisualElement parent, string title, bool first = false)
        {
            if (!first)
            {
                var divider = new VisualElement();
                divider.AddToClassList("settings-divider");
                parent.Add(divider);
            }
            var label = new Label(title);
            label.AddToClassList("settings-group");
            parent.Add(label);
        }

        private static Label SettingLabel(string text)
        {
            var label = new Label(text);
            label.AddToClassList("setting-label");
            label.style.flexShrink = 1;
            label.style.flexGrow = 1;
            label.style.flexBasis = 0;
            label.style.whiteSpace = WhiteSpace.Normal;
            return label;
        }

        private void AddSettingStepper(VisualElement parent, string label, Func<MatchSettings, int> get, Action<MatchSettings, int> set,
            int step, int min, int max, Func<int, string> format)
        {
            VisualElement row = AddRow(parent);
            row.Add(SettingLabel(label));
            row.Add(MiniStepper(get, set, step, min, max, format));
        }

        // A - value + stepper for one setting.
        private VisualElement MiniStepper(Func<MatchSettings, int> get, Action<MatchSettings, int> set, int step, int min, int max,
            Func<int, string> format)
        {
            var stepper = new VisualElement();
            stepper.AddToClassList("mini-stepper");
            var minus = new Button { text = "−" };
            var plus = new Button { text = "+" };
            minus.AddToClassList("btn");
            plus.AddToClassList("btn");
            AddShadow(minus);
            AddShadow(plus);
            var value = new Label();
            value.AddToClassList("mini-stepper-value");
            minus.clicked += () => { EditSettings(s => set(s, Step(get(s), -step, min, max))); minus.Blur(); };
            plus.clicked += () => { EditSettings(s => set(s, Step(get(s), step, min, max))); plus.Blur(); };
            stepper.Add(minus);
            stepper.Add(value);
            stepper.Add(plus);
            _settingRefreshers.Add(() =>
            {
                MatchSettings settings = _game.Match.Settings;
                if (settings == null)
                    return;
                int current = get(settings);
                value.text = format(current);
                minus.SetEnabled(current > min);
                plus.SetEnabled(current < max);
            });
            return stepper;
        }

        private void AddSettingValue(VisualElement parent, string label, Func<MatchSettings, string> value)
        {
            VisualElement row = AddRow(parent);
            row.AddToClassList("setting-row--view");
            row.Add(SettingLabel(label));
            var text = new Label();
            text.AddToClassList("setting-value");
            row.Add(text);
            _settingRefreshers.Add(() =>
            {
                MatchSettings settings = _game.Match.Settings;
                if (settings != null)
                    text.text = value(settings);
            });
        }

        // One step up or down within [min, max]; the round limit jumps between "no limit" (0) and its 1-minute minimum.
        private static int Step(int value, int delta, int min, int max)
        {
            int next = value + delta;
            if (min == 0 && delta > 0 && value <= 0)
                next = MatchSettings.MinRoundLimitSeconds;
            else if (min == 0 && delta < 0 && next < MatchSettings.MinRoundLimitSeconds)
                next = 0;
            return Math.Max(min, Math.Min(max, next));
        }

        private void EditSettings(Action<MatchSettings> change)
        {
            MatchSettings settings = _game.Match.Settings;
            if (!_game.Match.IAmHost || settings == null)
                return;
            MatchSettings edited = GameController.Copy(settings);
            change(edited);
            _game.UpdateSettings(edited);
        }

        // A button that does `action`, then gives up focus: a focused button would take Space/Enter/arrow presses meant
        // for the board (moves, replay pause).
        private Button Click(string name, Action action)
        {
            var button = _root.Q<Button>(name);
            button.clicked += () =>
            {
                action();
                button.Blur();
            };
            return button;
        }

        // A press-down shadow under the button in palettes that have one (Toybox night): the button's rounded bottom
        // edge repeated a few pixels lower, drawn as the band between the two (USS has no box-shadow; a child element
        // would change how the button is sized).
        private const float PressShadowDepth = 4f;

        private static void AddShadow(Button button) => button.generateVisualContent += DrawPressShadow;

        private static void DrawPressShadow(MeshGenerationContext context)
        {
            if (!Palette.Current.PressShadow)
                return;
            VisualElement element = context.visualElement;
            float w = element.layout.width, h = element.layout.height, d = PressShadowDepth;
            float r = Mathf.Min(element.resolvedStyle.borderBottomLeftRadius, w / 2f, h / 2f);
            if (w <= 0f || h <= 0f)
                return;
            Painter2D painter = context.painter2D;
            painter.fillColor = Color.black;
            painter.BeginPath();
            painter.MoveTo(new Vector2(0f, h - r));
            painter.Arc(new Vector2(r, h - r), r, Angle.Degrees(180f), Angle.Degrees(90f), ArcDirection.CounterClockwise);
            painter.LineTo(new Vector2(w - r, h));
            painter.Arc(new Vector2(w - r, h - r), r, Angle.Degrees(90f), Angle.Degrees(0f), ArcDirection.CounterClockwise);
            painter.LineTo(new Vector2(w, h - r + d));
            painter.Arc(new Vector2(w - r, h - r + d), r, Angle.Degrees(0f), Angle.Degrees(90f), ArcDirection.Clockwise);
            painter.LineTo(new Vector2(r, h + d));
            painter.Arc(new Vector2(r, h - r + d), r, Angle.Degrees(90f), Angle.Degrees(180f), ArcDirection.Clockwise);
            painter.ClosePath();
            painter.Fill();
        }

        private static VisualElement AddRow(VisualElement parent)
        {
            var row = new VisualElement();
            row.AddToClassList("setting-row");
            parent.Add(row);
            return row;
        }

        private void AddSwitch(VisualElement row, string label, Func<bool> isOn, Action toggle)
        {
            var text = new Label(label);
            text.AddToClassList("setting-label");
            row.Add(text);
            var button = new Button();
            button.AddToClassList("switch");
            var knob = new VisualElement();
            knob.AddToClassList("switch-knob");
            button.Add(knob);
            button.clicked += () =>
            {
                toggle();
                button.Blur();
            };
            row.Add(button);
            _switches.Add((button, isOn));
        }

        private void AddStepper(VisualElement slot)
        {
            var stepper = new VisualElement();
            stepper.AddToClassList("stepper");
            var minus = new Button { text = "−" };
            var plus = new Button { text = "+" };
            foreach (Button b in new[] { minus, plus })
            {
                b.AddToClassList("btn");
                b.AddToClassList("btn--small");
                b.AddToClassList("btn--square");
                AddShadow(b);
            }
            var value = new Label();
            value.AddToClassList("stepper-value");
            minus.clicked += () => { Scratchpad.SetPracticeMoves(PlayerSettings.PracticeMoves - 1); minus.Blur(); };
            plus.clicked += () => { Scratchpad.SetPracticeMoves(PlayerSettings.PracticeMoves + 1); plus.Blur(); };
            stepper.Add(minus);
            stepper.Add(value);
            stepper.Add(plus);
            slot.Add(stepper);
            _steppers.Add((value, minus, plus));
        }

        private void OnSideWheel(WheelEvent e)
        {
            float max = Mathf.Max(0f, _side.contentContainer.layout.height - _side.contentViewport.layout.height);
            if (!_scrollGliding)
                _scrollTarget = _side.scrollOffset.y;
            // Browsers: the distance the page itself would scroll (each event is one step otherwise, so a trackpad swipe's
            // dozens of events went straight to the end).
            float delta = Viewport.TakeWheel(out float css) ? css * Viewport.PixelRatio / PanelScale : e.delta.y * WheelStep;
            _scrollTarget = Mathf.Clamp(_scrollTarget + delta, 0f, max);
            _scrollSetTo = _side.scrollOffset.y;
            _scrollGliding = true;
            e.StopPropagation(); // not the ScrollView's own step-per-event scrolling too
        }

        // Eases the side panel towards the wheel's target; dragging the scrollbar meanwhile takes over.
        private void GlideSide()
        {
            if (!_scrollGliding)
                return;
            float current = _side.scrollOffset.y;
            if (Mathf.Abs(current - _scrollSetTo) > 1f)
            {
                _scrollGliding = false; // the player moved it themselves
                return;
            }
            float next = Mathf.Lerp(current, _scrollTarget, 1f - Mathf.Exp(-GlideRate * Time.unscaledDeltaTime));
            if (Mathf.Abs(next - _scrollTarget) < 0.5f)
            {
                next = _scrollTarget;
                _scrollGliding = false;
            }
            _side.scrollOffset = new Vector2(_side.scrollOffset.x, next);
            _scrollSetTo = _side.scrollOffset.y;
        }

        // ---- Actions ----

        private void Choose(Screen screen)
        {
            if (_game.Match.InLobby)
            {
                // Play with friends is the lobby itself; the other tabs mean leaving it, so ask first.
                if (screen != Screen.Play)
                    AskToLeave(() => Choose(screen));
                return;
            }
            _chosen = screen;
            if (_daily.State.IsActive || _daily.Archive.IsOpen)
                _daily.Close(backToPractice: true);
            _rated.Close(backToPractice: true);
        }

        private void OpenDaily()
        {
            if (_game.Match.InLobby)
            {
                AskToLeave(OpenDaily);
                return;
            }
            _rated.Close(backToPractice: true);
            _daily.Open();
        }

        private void AskToLeave(Action then)
        {
            _askedToGo = then;
            bool match = _game.Match.Stage != MatchStage.BetweenMatches;
            string code = _game.Match.LobbyCode;
            _leaveTitle.text = match ? "Leave the match?" : $"Leave lobby {code}?";
            _leaveBody.text = match ? $"You'll lose your seat and score in lobby {code}." : "You can come back with the code while the lobby is open.";
            _leaveConfirm.text = match ? "Leave match" : "Leave lobby";
            ClosePopover(_settings);
            ClosePopover(_profilePopover);
            _leavePopover.AddToClassList("is-open");
        }

        private void ConfirmLeave()
        {
            ClosePopover(_leavePopover);
            _afterLeave = _askedToGo;
            _game.Leave();
        }

        // After leaving (the lobby state catches up a moment later): go where the tab was going.
        private void GoAfterLeaving()
        {
            if (_afterLeave == null || _game.Match.InLobby)
                return;
            Action go = _afterLeave;
            _afterLeave = null;
            go();
        }

        private Screen Current => _game.Match.InLobby ? (_game.Match.Stage == MatchStage.BetweenMatches ? Screen.Lobby : Screen.Match)
            : _daily.State.IsActive ? Screen.Daily : _daily.Archive.IsOpen ? Screen.Archive
            : _rated.State.IsActive ? Screen.Rated : _chosen;

        // ---- Each frame: show the state ----

        private void Update()
        {
            if (_root == null)
                return;
            PrepareTutorial();
            _app.EnableInClassList("app--tutorial", _tutorial.IsActive);
            ApplyLayout();
            // The palette's ground behind the board (the board view sets its own when it builds a board).
            if (Scratchpad.Camera != null)
                Scratchpad.Camera.backgroundColor = Palette.Current.Ground;

            ClosePopoversOnOutsideClick();
            GoAfterLeaving();
            GlideSide();
            Screen screen = Current;
            if (_scrolledFor != screen)
            {
                // A new screen starts at its top (the panel's scroll would otherwise carry over from the last one).
                _scrolledFor = screen;
                _scrollGliding = false;
                // The new screen fades up into place.
                if (!_still && _screens.TryGetValue(screen, out VisualElement entering))
                {
                    entering.AddToClassList("is-entering");
                    entering.schedule.Execute(() => entering.RemoveFromClassList("is-entering")).ExecuteLater(40);
                }
                _side.scrollOffset = new Vector2(_side.scrollOffset.x, 0f);
                if (!_still)
                    (screen == Screen.Home ? _homeFlame : screen == Screen.Daily ? _dailyFlame : null)?.Flicker();
            }
            ShowBoardVisibility();
            // Picking a length is the Practice side's: Play with friends and the lobby get plain random boards.
            Scratchpad.PlainPractice = screen == Screen.Play || screen == Screen.Lobby || screen == Screen.Match;
            _main.EnableInClassList("main--home", screen == Screen.Home);
            _main.EnableInClassList("main--puzzles", screen == Screen.Puzzles);
            foreach (KeyValuePair<Screen, VisualElement> pair in _screens)
                pair.Value.EnableInClassList("is-visible", pair.Key == screen);
            _navHome.EnableInClassList("is-active", screen == Screen.Home);
            _navDaily.EnableInClassList("is-active", screen == Screen.Daily || screen == Screen.Archive);
            _navPlay.EnableInClassList("is-active", screen == Screen.Play || screen == Screen.Lobby || screen == Screen.Match);
            _navPractice.EnableInClassList("is-active", screen == Screen.Practice);
            _navPuzzles.EnableInClassList("is-active", screen == Screen.Puzzles || screen == Screen.Rated);
            _navSettings.EnableInClassList("is-active", _settings.ClassListContains("is-open"));
            _topbarSettings.EnableInClassList("is-active", _settings.ClassListContains("is-open"));
            _profileButton.EnableInClassList("is-active", _profilePopover.ClassListContains("is-open"));

            ShowProfile();
            ShowHome();
            ShowRating(screen);
            ShowIcons();
            ShowNames(screen);
            ShowReminder(screen);
            if (screen == Screen.Daily)
                ShowDaily();
            else if (screen == Screen.Rated)
                ShowRated();
            else if (screen == Screen.Archive)
                ShowArchive();
            else if (screen == Screen.Lobby)
                ShowLobby();
            else if (screen == Screen.Match)
                ShowMatch();
            foreach ((Button button, Func<bool> isOn) in _switches)
                button.EnableInClassList("is-on", isOn());
            foreach ((Label value, Button minus, Button plus) in _steppers)
            {
                int moves = PlayerSettings.PracticeMoves;
                value.text = $"Solve in {moves}";
                minus.SetEnabled(PlayerSettings.PracticeExact && moves > MatchSettings.MinMinMoves);
                plus.SetEnabled(PlayerSettings.PracticeExact && moves < MatchSettings.MaxMinMoves);
            }

            ShowSheet(screen);
            KeepFieldAboveKeyboard();
            if (Session.Round != null)
                ShowStage();
            ShowTutorial();
        }

        // The settings and profile popovers: one open at a time, closed by a click anywhere else (the board included) or
        // Esc. Read from the Input System: clicks on the board never reach the UI.
        private void TogglePopover(VisualElement popover)
        {
            bool open = !popover.ClassListContains("is-open");
            ClosePopover(_settings);
            ClosePopover(_profilePopover);
            ClosePopover(_leavePopover);
            popover.EnableInClassList("is-open", open);
        }

        // A closed popover gives up the focus too: a hidden text field holding it would keep the board from taking keys.
        private void ClosePopover(VisualElement popover)
        {
            popover.RemoveFromClassList("is-open");
            if (HasFocus(_profileNameField) && popover == _profilePopover)
                _profileNameField.Blur();
            if (popover == _profilePopover && _passwordPanel?.style.display == DisplayStyle.Flex && !_passwordBusy)
                ClosePasswordForm();
        }

        private void ClosePopoversOnOutsideClick()
        {
            bool settings = _settings.ClassListContains("is-open"), profile = _profilePopover.ClassListContains("is-open");
            bool leave = _leavePopover.ClassListContains("is-open");
            if (!settings && !profile && !leave)
                return;
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            {
                ClosePopover(_settings);
                ClosePopover(_profilePopover);
                ClosePopover(_leavePopover);
                return;
            }
            var pointer = UnityEngine.InputSystem.Pointer.current;
            if (pointer == null || !pointer.press.wasPressedThisFrame)
                return;
            Vector2 position = pointer.position.ReadValue();
            float s = PanelScale;
            var onPanel = new Vector2(position.x / s, (UnityEngine.Screen.height - position.y) / s);
            // The button that opened a popover toggles it by itself.
            if (settings && !_settings.worldBound.Contains(onPanel) && !_navSettings.worldBound.Contains(onPanel)
                && !_topbarSettings.worldBound.Contains(onPanel))
                ClosePopover(_settings);
            if (profile && !_profilePopover.worldBound.Contains(onPanel) && !_profileButton.worldBound.Contains(onPanel)
                && !_topbarAvatar.worldBound.Contains(onPanel))
                ClosePopover(_profilePopover);
            // (A nav tab clicked meanwhile asks again on its own.)
            if (leave && !_leavePopover.worldBound.Contains(onPanel))
                ClosePopover(_leavePopover);
        }

        // ---- Lobby (between matches, including the results) ----

        private void ShowLobby()
        {
            MatchState match = _game.Match;
            MatchSettings settings = match.Settings;
            bool finished = match.Phase == MatchPhase.Finished;
            OrderLobbyCards(finished);
            int players = match.Standings.Count;
            if (finished)
            {
                _lobbyTitle.text = match.MatchWinner == match.MyName ? "You win the match!" : $"{match.MatchWinner} wins the match!";
                string line = ResultsLine(match);
                _lobbySub.text = match.IAmHost ? line : Join(line, $"waiting for {match.Host} to start a new match");
            }
            else
            {
                _lobbyTitle.text = "Lobby";
                _lobbySub.text = match.IAmHost ? "Start when everyone's in." : $"Waiting for {match.Host} to start the match.";
            }
            _lobbySub.style.display = _lobbySub.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _lobbyCode.text = match.LobbyCode;
            _lobbyCopied.text = _copiedText;
            _lobbyCopied.style.display = Time.time < _copiedUntil ? DisplayStyle.Flex : DisplayStyle.None;

            // The results show the final standings instead of the players (who's still here is marked there).
            _lobbyStandings.style.display = finished ? DisplayStyle.Flex : DisplayStyle.None;
            if (finished)
                ShowStandings();
            _lobbyPlayersCard.style.display = finished ? DisplayStyle.None : DisplayStyle.Flex;
            _lobbyPlayersTitle.text = $"PLAYERS  ·  {players}";
            _lobbyAlone.style.display = !finished && players < 2 ? DisplayStyle.Flex : DisplayStyle.None;
            ShowPlayers(_lobbyPlayers, ref _shownLobbyPlayers, duringMatch: false);

            _lobbySettings.style.display = match.IAmHost ? DisplayStyle.Flex : DisplayStyle.None;
            _lobbySettingsView.style.display = !match.IAmHost && settings != null ? DisplayStyle.Flex : DisplayStyle.None;
            foreach (Action refresh in _settingRefreshers)
                refresh();
            _lobbyStart.style.display = match.IAmHost ? DisplayStyle.Flex : DisplayStyle.None;
            _lobbyStart.text = finished ? "Play again" : players < 2 ? "Start match" : $"Start match  ·  {players} players";
            ShowFeedback(_lobbyFeedback, match.Feedback);
            _lobbyTip.style.display = DisplayStyle.None;
            ShowHistory(finished);
        }

        // The waiting room leads with the code and the players (Start under them); the results with the standings, Play
        // again and the boards, the code moving down.
        private void OrderLobbyCards(bool finished)
        {
            if (_resultsOrder == finished)
                return;
            _resultsOrder = finished;
            VisualElement screen = _screens[Screen.Lobby];
            VisualElement[] order = finished
                ? new[] { _lobbyTitle, _lobbySub, _lobbyStandings, _lobbyStart, _lobbyHistory, _lobbySettings, _lobbySettingsView,
                    _lobbyCodeCard, _lobbyPlayersCard, _lobbyFeedback, _lobbyTip, _lobbyLeave }
                : new[] { _lobbyTitle, _lobbySub, _lobbyStandings, _lobbyCodeCard, _lobbyPlayersCard, _lobbyStart, _lobbyHistory,
                    _lobbySettings, _lobbySettingsView, _lobbyFeedback, _lobbyTip, _lobbyLeave };
            foreach (VisualElement element in order)
                screen.Add(element); // re-adding moves it to the end
        }

        // "5 to 2 · 7 boards": the top scores and how many boards the match took.
        private static string ResultsLine(MatchState match)
        {
            var scores = new List<string>();
            foreach (FinalPlace place in match.FinalStandings)
            {
                if (scores.Count == 3)
                    break;
                scores.Add(place.Score.ToString());
            }
            int boards = match.History.Count;
            return Join(scores.Count > 1 ? string.Join(" to ", scores) : null, boards == 0 ? null : boards == 1 ? "1 board" : $"{boards} boards");
        }

        // The finished match's final scores (players who left stay, marked), then anyone who joined since.
        private void ShowStandings()
        {
            MatchState match = _game.Match;
            var signature = new System.Text.StringBuilder();
            foreach (FinalPlace place in match.FinalStandings)
                signature.Append(place.Name).Append('/').Append(place.Score).Append('/').Append(place.Left).Append('|');
            foreach (PlayerInfo p in match.Standings)
                signature.Append(p.Name).Append(',');
            if (signature.ToString() == _shownStandings)
                return;
            _shownStandings = signature.ToString();
            _lobbyStandingsList.Clear();

            var names = new List<string>();
            foreach (FinalPlace place in match.FinalStandings)
                names.Add(place.Name);
            var newcomers = new List<string>();
            foreach (PlayerInfo p in match.Standings)
                if (!names.Contains(p.Name))
                    newcomers.Add(p.Name);
            var all = new List<string>(names);
            all.AddRange(newcomers);

            int rank = 0, position = 0, lastScore = -1;
            foreach (FinalPlace place in match.FinalStandings)
            {
                position++;
                if (place.Score != lastScore)
                {
                    rank = position;
                    lastScore = place.Score;
                }
                VisualElement row = PlayerRowStart(place.Name, all, rank.ToString(), rank == 1);
                if (place.Left)
                    row.Add(Tag("left", "tag--left"));
                var score = new Label(place.Score.ToString());
                score.AddToClassList("player-score");
                row.Add(score);
                _lobbyStandingsList.Add(row);
            }
            foreach (string name in newcomers)
            {
                VisualElement row = PlayerRowStart(name, all, "", false);
                row.Add(Tag("new", "tag--host"));
                _lobbyStandingsList.Add(row);
            }
        }

        // A player row's start: an optional rank, the avatar (its colour from the name's place among `names`, so it stays
        // put as the order changes) and the name.
        private VisualElement PlayerRowStart(string name, List<string> names, string rank, bool first)
        {
            var row = new VisualElement();
            row.AddToClassList("player-row");
            row.EnableInClassList("is-me", name == _game.Match.MyName);
            if (rank != null)
            {
                var r = new Label(rank);
                r.AddToClassList("rank");
                r.EnableInClassList("rank--first", first);
                row.Add(r);
            }
            var sorted = new List<string>(names);
            sorted.Sort(StringComparer.Ordinal);
            RobotColor color = AvatarColors[Math.Max(0, sorted.IndexOf(name)) % AvatarColors.Length];
            var avatar = new Label(name.Length > 0 ? name.Substring(0, 1).ToUpperInvariant() : "?");
            avatar.AddToClassList("player-avatar");
            avatar.style.backgroundColor = Theme.RobotColor(color);
            if (color == RobotColor.Yellow)
                avatar.style.color = (Color)new Color32(0x1b, 0x1d, 0x2a, 0xff);
            row.Add(avatar);
            var label = new Label(name == _game.Match.MyName ? $"{name} (you)" : name);
            label.AddToClassList("player-name");
            row.Add(label);
            return row;
        }

        // The finished match's boards, one row each (who won it, the shortest); picking one opens it: its board on screen and
        // everyone's best plus the shortest to replay.
        private void ShowHistory(bool finished)
        {
            IReadOnlyList<HistoryRound> history = _game.Match.History;
            bool show = finished && history.Count > 0;
            _lobbyHistory.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show)
            {
                _historyIndex = -1;
                _shownHistory = null;
                return;
            }
            if (_historyIndex >= history.Count)
                _historyIndex = -1;
            string signature = _historyIndex + "/" + history.Count;
            if (signature == _shownHistory)
                return;
            _shownHistory = signature;
            _historyList.Clear();
            for (int i = 0; i < history.Count; i++)
            {
                HistoryRound round = history[i];
                int index = i;
                var row = new Button();
                row.AddToClassList("btn");
                row.AddToClassList("history-row");
                row.EnableInClassList("is-selected", i == _historyIndex);
                AddShadow(row);
                var text = new Label(HistoryLine(round));
                text.AddToClassList("history-row-text");
                text.pickingMode = PickingMode.Ignore;
                var meta = new Label(round.Shortest != null ? $"shortest {round.Shortest.Count}" : "");
                meta.AddToClassList("history-row-meta");
                meta.pickingMode = PickingMode.Ignore;
                row.Add(text);
                row.Add(meta);
                row.clicked += () =>
                {
                    SelectHistory(index);
                    row.Blur();
                };
                _historyList.Add(row);
                if (i != _historyIndex)
                    continue;
                var detail = new VisualElement();
                detail.AddToClassList("history-detail");
                foreach (HistorySolution solution in round.Solutions)
                {
                    string who = solution.Name == _game.Match.MyName ? "You" : solution.Name;
                    string won = solution.Name == round.WinnerName ? "  (won)" : "";
                    AddSolutionButton(detail, round, $"{who}  ·  {solution.Moves.Count} moves{won}", new ReplaySegment(who, solution.Moves, 0.6f));
                }
                if (round.Shortest != null)
                    AddSolutionButton(detail, round, $"Shortest possible  ·  {round.Shortest.Count} moves",
                        new ReplaySegment("Shortest possible", round.Shortest, 0.6f, isShortest: true));
                _historyList.Add(detail);
            }
        }

        private string HistoryLine(HistoryRound round)
        {
            if (round.WinnerName == null)
                return $"Board {round.MatchRound}  ·  nobody";
            string who = round.WinnerName == _game.Match.MyName ? "you" : round.WinnerName;
            foreach (HistorySolution solution in round.Solutions)
                if (solution.Name == round.WinnerName)
                    return $"Board {round.MatchRound}  ·  {who}, {solution.Moves.Count}";
            return $"Board {round.MatchRound}  ·  {who}";
        }

        private void AddSolutionButton(VisualElement parent, HistoryRound round, string label, ReplaySegment segment)
        {
            var button = new Button { text = label };
            button.AddToClassList("btn");
            button.AddToClassList("solution-btn");
            AddShadow(button);
            if (segment.IsShortest)
                button.AddToClassList("solution-btn--shortest");
            button.clicked += () =>
            {
                if (Session.Round != round.Board)
                    Scratchpad.ShowHistoryBoard(round.Board);
                Scratchpad.ShowSolution(segment);
                button.Blur();
            };
            parent.Add(button);
        }

        // Opens a board of the history (picking the open one again closes it).
        private void SelectHistory(int index)
        {
            IReadOnlyList<HistoryRound> history = _game.Match.History;
            if (index < 0 || index >= history.Count)
                return;
            if (index == _historyIndex)
            {
                _historyIndex = -1;
                return;
            }
            _historyIndex = index;
            Scratchpad.ShowHistoryBoard(history[index].Board);
        }

        // ---- Match ----

        private void ShowMatch()
        {
            MatchState match = _game.Match;
            float now = Time.time;
            MatchStage stage = match.Stage;
            int next = match.MatchRound + 1;
            _matchTitle.text = stage == MatchStage.Countdown || stage == MatchStage.Dealing ? $"Round {next}" : $"Round {match.MatchRound}";
            _matchSub.text = match.Settings != null ? $"First to {match.Settings.PointsToWin}" : "";

            // The round card: its clock (before the first solution: the time to find one; after: the round's countdown and
            // the best so far), then the round's result while the replays play.
            string caption, value = "", unit = "", detail = "", sub = "";
            bool bumped = false, result = false;
            float replayed = -1f;
            int firstTimer = match.Settings != null ? match.Settings.FirstTimerSeconds : 60;
            switch (stage)
            {
                case MatchStage.Dealing:
                    caption = "GET READY";
                    sub = "Dealing the first board...";
                    break;
                case MatchStage.Countdown:
                    float left = match.CountdownLeft(now);
                    caption = "NEXT BOARD";
                    value = left > 0f ? Mathf.CeilToInt(left).ToString() : "";
                    sub = left > 0f ? $"Round {next} starts soon." : "Dealing...";
                    break;
                case MatchStage.RoundOver:
                    result = match.ResultTitle != null;
                    caption = (match.ResultTitle ?? "Round over").ToUpperInvariant();
                    detail = match.ResultDetail ?? "";
                    sub = ReplayText();
                    ReplaySegment replay = Session.CurrentReplay;
                    if (replay != null && replay.Moves.Count > 0)
                        replayed = (float)Session.ReplayStep / replay.Moves.Count;
                    break;
                default:
                    if (match.TimerRunning)
                    {
                        caption = "ROUND ENDS IN";
                        value = Clock(match.TimeLeft(now));
                        bumped = match.TimeJustAdded(now);
                        unit = bumped ? "+ more time" : "";
                    }
                    else
                    {
                        caption = "NO SOLUTION YET";
                        if (match.HasTimeLimit)
                        {
                            value = Clock(match.TimeLimitLeft(now));
                            unit = "left to find one";
                        }
                        sub = $"The first solution starts a {firstTimer} s countdown for everyone.";
                    }
                    break;
            }
            _roundCard.EnableInClassList("card--gold", result);
            _timerCaption.text = caption;
            _timerValue.text = value;
            _timerValue.EnableInClassList("is-bumped", bumped);
            _timerUnit.text = unit;
            _timerUnit.EnableInClassList("is-bumped", bumped);
            _timerValue.parent.style.display = value.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _roundDetail.text = detail;
            _roundDetail.style.display = detail.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _timerSub.text = sub;
            _timerSub.style.display = sub.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _roundProgress.style.display = replayed >= 0f ? DisplayStyle.Flex : DisplayStyle.None;
            if (replayed >= 0f)
                _roundProgressFill.style.width = Length.Percent(100f * Mathf.Clamp01(replayed));

            bool best = stage == MatchStage.Solving && match.TimerRunning && match.BestPlayer != null;
            _bestBox.style.display = best ? DisplayStyle.Flex : DisplayStyle.None;
            if (best)
            {
                bool mine = match.BestPlayer == match.MyName;
                _matchBest.text = $"{(mine ? "You" : match.BestPlayer)}  ·  {match.BestMoves} moves";
                _matchBestSub.text = mine ? "You have the shortest solution." : "Beat this to take the lead.";
            }
            _matchWatch.style.display = match.CanWatchBest ? DisplayStyle.Flex : DisplayStyle.None;
            _matchWatch.SetEnabled(!Session.IsReplaying);

            ShowPlayers(_matchPlayers, ref _shownMatchPlayers, duringMatch: true);
            _matchDone.style.display = match.DoneAction != DoneAction.None ? DisplayStyle.Flex : DisplayStyle.None;
            _matchDone.text = DoneLabel(match);
            ShowFeedback(_matchFeedback, match.Feedback);
            // How rounds work, on the match's first board only.
            _matchTip.text = stage == MatchStage.Solving && match.MatchRound <= 1
                ? "Only a shorter solution beats the best." : "";
            _matchTip.style.display = _matchTip.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private string ReplayText()
        {
            ReplaySegment replay = Session.CurrentReplay;
            if (replay == null)
                return _game.Match.MatchDecided ? "The results are next." : "The next board is on its way.";
            int step = Session.ReplayStep;
            return step == 0 ? $"Replaying {replay.Label}..." : $"Replaying {replay.Label}  ·  move {step} of {replay.Moves.Count}";
        }

        private static string DoneLabel(MatchState match)
        {
            if (match.IAmDone)
                return $"Waiting for others ({match.DoneCount}/{match.VoterCount})  ·  undo";
            switch (match.DoneAction)
            {
                case DoneAction.SkipReplay: return "Skip replay";
                case DoneAction.ImDone: return "I'm done";
                default: return "Skip this board";
            }
        }

        private static string Clock(float seconds)
        {
            int s = Mathf.CeilToInt(seconds);
            return $"{s / 60}:{s % 60:00}";
        }

        private static void ShowFeedback(Label label, string feedback)
        {
            label.text = feedback ?? "";
            label.style.display = string.IsNullOrEmpty(feedback) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        // The players, in standings order, rebuilt only when something about them changes. During a match each shows their
        // points out of the target (with a bar of pips when the target is small); the waiting room shows no scores.
        private void ShowPlayers(VisualElement list, ref string shown, bool duringMatch)
        {
            MatchState match = _game.Match;
            int target = match.Settings != null ? match.Settings.PointsToWin : 0;
            var signature = new System.Text.StringBuilder(duringMatch ? "m" : "l");
            foreach (PlayerInfo p in match.Standings)
                signature.Append('|').Append(p.Name).Append('/').Append(p.Score).Append('/').Append(p.Done).Append('/')
                    .Append(p.Leading).Append('/').Append(p.Connected);
            signature.Append('|').Append(match.Host).Append('|').Append(match.BestMoves).Append('|').Append(target);
            if (signature.ToString() == shown)
                return;
            shown = signature.ToString();
            list.Clear();
            var names = new List<string>();
            foreach (PlayerInfo p in match.Standings)
                names.Add(p.Name);
            foreach (PlayerInfo p in match.Standings)
                list.Add(PlayerRow(p, names, duringMatch, target));
        }

        private VisualElement PlayerRow(PlayerInfo p, List<string> names, bool duringMatch, int target)
        {
            MatchState match = _game.Match;
            VisualElement row = PlayerRowStart(p.Name, names, null, false);
            if (p.Name == match.Host && !duringMatch)
                row.Add(Tag("host", "tag--host"));
            if (!p.Connected)
                row.Add(Tag("reconnecting...", "tag--away"));
            else if (duringMatch && p.Leading)
                row.Add(Tag(match.BestMoves > 0 ? $"leading · {match.BestMoves}" : "leading", "tag--lead"));
            else if (duringMatch && p.Done)
                row.Add(Tag("done", "tag--done"));
            if (!duringMatch)
                return row;

            var box = new VisualElement();
            box.AddToClassList("player-score-box");
            var line = new VisualElement();
            line.AddToClassList("row");
            var score = new Label(p.Score.ToString());
            score.AddToClassList("player-score");
            line.Add(score);
            if (target > 0)
            {
                var of = new Label($"/ {target}");
                of.AddToClassList("player-score-of");
                line.Add(of);
            }
            box.Add(line);
            if (target > 0 && target <= 10)
            {
                var pips = new VisualElement();
                pips.AddToClassList("pips");
                for (int i = 0; i < target; i++)
                {
                    var pip = new VisualElement();
                    pip.AddToClassList("pip");
                    pip.EnableInClassList("is-on", i < p.Score);
                    pips.Add(pip);
                }
                box.Add(pips);
            }
            row.Add(box);
            return row;
        }

        private static Label Tag(string text, string kind)
        {
            var tag = new Label(text);
            tag.AddToClassList("tag");
            tag.AddToClassList(kind);
            return tag;
        }

        // The result moment (ShowDaily): when the count starts after the server confirms a new best, and its pace.
        private const float CountDelay = 0.3f, CountStep = 0.04f;
        private int _momentNumber = -1, _momentBest, _momentStreak;
        private float _momentAt = -100f;

        // The daily puzzle's side: how the player stands (clock or best, streak), their share squares, the leaderboard.
        private void ShowDaily()
        {
            DailyState daily = _daily.State;
            float now = Time.time;
            _dailyHeader.text = daily.Number > 0 ? $"DAILY PUZZLE #{daily.Number}  ·  {daily.Weekday.ToUpperInvariant()}" : "DAILY PUZZLE";
            bool error = daily.Stage == DailyStage.Error, loading = daily.Stage == DailyStage.Loading;
            bool solved = daily.Stage == DailyStage.Playing && daily.HasSolved;

            // What a solve or a share says for a moment takes the place of text already there: the card never changes height for it.
            string miss = solved ? _daily.Miss(daily.Number) : null;
            _dailyHeadline.EnableInClassList("is-miss", miss != null);
            _dailyHeadline.text = miss != null ? miss : daily.Submitting && _daily.SendingSlowly ? "Sending..." : loading ? "Loading today's puzzle..." : error ? "Couldn't load the puzzle"
                : daily.IsPerfect ? "Perfect solve!" : solved ? $"Solved in {daily.BestMoves} moves" : "Today's puzzle";
            _dailyStats.style.display = loading || error ? DisplayStyle.None : DisplayStyle.Flex;
            // A new best (seen by this screen): the result moment - moves count up one per move, then the shortest
            // lands beside them, the streak pops if it grew, and the robots on the board hop.
            if (daily.Stage == DailyStage.Playing && daily.Number > 0)
            {
                long flareAfter = 0;
                if (_momentNumber == daily.Number && !_still)
                {
                    if (solved && daily.BestMoves != _momentBest)
                    {
                        // Compact: the result slides up over the board once the burst is done.
                        _momentAt = now + (Compact ? 1f : 0f);
                        if (Compact)
                            _side.schedule.Execute(() =>
                            {
                                if (Current == Screen.Daily)
                                    _sheetTarget = 1f;
                            }).ExecuteLater(900);
                        Pop(_dailyMoves, "is-pop", (long)((_momentAt - now + CountDelay + CountStep * daily.BestMoves) * 1000), 320);
                    }
                    flareAfter = (long)((_momentAt - now + CountDelay + CountStep * daily.BestMoves + 0.3f) * 1000);
                    if (daily.Streak > _momentStreak)
                        Pop(_dailyStreak, "is-pop", flareAfter, 320);
                }
                _momentNumber = daily.Number;
                _momentBest = solved ? daily.BestMoves : 0;
                _momentStreak = daily.Streak;
                HomeDaily home = _daily.Home;
                bool frozen = home.HasData && home.Number == daily.Number && home.JustSaved;
                _dailyFlame.Show(solved ? FlameState.Lit : frozen ? FlameState.Frozen : FlameState.Waiting, _still, Math.Max(0, flareAfter));
            }
            float counted = (now - _momentAt - CountDelay) / CountStep;
            // The best possible stays hidden until the first solve, which reveals it (the count-up, then "/9").
            _dailyMoves.text = !solved ? "?"
                : counted < 0f ? "–"
                : counted < daily.BestMoves ? $"{(int)counted + 1}"
                : $"{daily.BestMoves}/{daily.ShortestLength}";
            _dailyMovesLabel.text = solved ? "moves" : "best possible";
            // The clock runs until the best possible is found (a shorter solution is timed at the running total), so it only
            // stops on a perfect solve; the best so far is in the line below.
            _dailyTime.text = DailyState.Clock(daily.IsPerfect ? daily.BestSeconds : daily.Elapsed(now));
            _dailyTime.EnableInClassList("stat-value--long", _dailyTime.text.Length > 5); // "12h 30m" doesn't fit at full size
            _dailyStreak.text = daily.Streak.ToString();
            _dailyDetail.text = error ? daily.Error
                : loading ? ""
                : solved && !daily.IsPerfect ? $"{daily.BestMoves} moves in {DailyState.Clock(daily.BestSeconds)}. Beat it before midnight."
                : "";
            _dailyDetail.style.display = _dailyDetail.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Display(_dailyRatedSlot, solved);
            Display(_dailyCopy.parent, solved);
            _dailyShareImage.style.display = solved ? DisplayStyle.Flex : DisplayStyle.None;
            _dailyRetry.style.display = error ? DisplayStyle.Flex : DisplayStyle.None;
            _dailyCopy.text = _daily.Copied(image: false) ?? "Share";
            _dailyShareImage.text = _daily.Copied(image: true) ?? "Share image";
            string notice = _daily.Notice;
            _dailyNotice.text = notice ?? "";
            _dailyNotice.style.display = notice != null ? DisplayStyle.Flex : DisplayStyle.None;

            // The squares and rows only change when the result does: rebuild them then, not every frame.
            FillSquares(_dailySquares, solved ? daily.BestSolution : new Move[0], ref _shownSquares);

            _dailyBoard.style.display = loading || error ? DisplayStyle.None : DisplayStyle.Flex;
            _dailyTabToday.EnableInClassList("is-on", !_streaksTab);
            _dailyTabStreaks.EnableInClassList("is-on", _streaksTab);
            string rows;
            int listed;
            if (_streaksTab)
            {
                StreakLeaderboard streaks = _daily.Archive.Streaks;
                bool any = streaks?.Top != null && streaks.Top.Length > 0;
                _dailyRank.text = "";
                _dailyBoardEmpty.text = streaks == null ? "Loading..." : any ? "" : "No streaks yet.";
                listed = any ? streaks.Top.Length : 0;
                rows = "s" + _allRows + (any ? string.Join("|", Array.ConvertAll(streaks.Top, e => $"{e.Name}/{e.Days}/{e.Current}/{e.Rank}/{e.IsMe}")) + streaks.MyRank + "/" + streaks.MyCurrent : "");
                if (rows != _shownRows)
                {
                    _shownRows = rows;
                    _dailyRows.Clear();
                    if (any)
                    {
                        int shown = _allRows ? listed : Math.Min(listed, LeaderboardRows);
                        for (int i = 0; i < shown; i++)
                            _dailyRows.Add(StreakRow(streaks.Top[i].Rank, streaks.Top[i].IsMe ? "You" : streaks.Top[i].Name, streaks.Top[i].Days, streaks.Top[i].Current, streaks.Top[i].IsMe));
                        if (streaks.MyRank > 0 && Array.FindIndex(streaks.Top, e => e.IsMe) is int mine && (mine < 0 || mine >= shown))
                            _dailyRows.Add(StreakRow(streaks.MyRank, "You", streaks.MyBest, streaks.MyCurrent, true));
                    }
                }
            }
            else
            {
                DailyLeaderboard board = daily.Leaderboard;
                bool hasBoard = solved && board != null && board.Top != null && board.Top.Length > 0;
                _dailyRank.text = "";
                _dailyBoardEmpty.text = solved ? (hasBoard ? "" : "Loading...") : "Solve it to see the board.";
                listed = hasBoard ? board.Top.Length : 0;
                rows = hasBoard ? _allRows + string.Join("|", Array.ConvertAll(board.Top, e => $"{e.Name}/{e.Moves}/{e.Seconds:0}/{e.IsMe}")) + board.MyRank : "";
                if (rows != _shownRows)
                {
                    _shownRows = rows;
                    _dailyRows.Clear();
                    if (hasBoard)
                    {
                        int shown = _allRows ? listed : Math.Min(listed, LeaderboardRows);
                        for (int i = 0; i < shown; i++)
                            _dailyRows.Add(LeaderboardRow(i + 1, board.Top[i].IsMe ? "You" : board.Top[i].Name, board.Top[i].Moves, board.Top[i].Seconds, board.Top[i].IsMe));
                        if (board.MyRank > 0 && Array.FindIndex(board.Top, e => e.IsMe) is int mine && (mine < 0 || mine >= shown))
                            _dailyRows.Add(LeaderboardRow(board.MyRank, "You", daily.BestMoves, daily.BestSeconds, true));
                    }
                }
            }
            ShowAllButton(_dailyAll, listed, _allRows);
            _dailyRank.style.display = _dailyRank.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _dailyBoardEmpty.style.display = _dailyBoardEmpty.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            ShowStrip(loading || error);
            _dailyNext.text = daily.Stage == DailyStage.Playing ? $"Next puzzle in {DailyState.Countdown(daily.UntilNext(now))}" : "";
        }

        private static void ShowAllButton(Button button, int listed, bool all)
        {
            Display(button, listed > LeaderboardRows);
            button.text = all ? $"Show top {LeaderboardRows}" : $"Show all {listed}";
        }

        private static string Days(int days) => days == 1 ? "1 day" : $"{days} days";

        // A player's longest streak, tagged "active" when that one is still going, else "now on N" for a newer one going.
        private VisualElement StreakRow(int place, string name, int days, int current, bool me)
        {
            var row = new VisualElement();
            row.AddToClassList("lb-row");
            row.EnableInClassList("is-me", me);
            var rank = new Label(place.ToString());
            rank.AddToClassList("lb-rank");
            if (place <= 3)
                rank.AddToClassList($"lb-rank--{place}");
            var who = new Label(name);
            who.AddToClassList("lb-name");
            var count = new Label(Days(days));
            count.AddToClassList("lb-streak");
            row.Add(rank);
            row.Add(who);
            if (current > 0)
            {
                var tag = new Label(current >= days ? "active" : $"now on {current}");
                tag.AddToClassList("lb-streak-tag");
                tag.EnableInClassList("is-active", current >= days);
                row.Add(tag);
            }
            row.Add(count);
            return me ? OwnRow(row) : row;
        }

        // ---- Past puzzles ----

        private void BindArchive()
        {
            _screens[Screen.Archive] = _root.Q("screen-archive");
            _archiveSub = _root.Q<Label>("archive-sub");
            _archiveMonth = _root.Q<Label>("archive-month");
            _archiveGrid = _root.Q("archive-grid");
            _archiveDay = _root.Q("archive-day");
            _archiveDayTitle = _root.Q<Label>("archive-day-title");
            _archiveDayHeadline = _root.Q<Label>("archive-day-headline");
            _archiveDayDetail = _root.Q<Label>("archive-day-detail");
            _archiveStats = _root.Q("archive-stats");
            _archiveDayMoves = _root.Q<Label>("archive-day-moves");
            _archiveLaterMoves = _root.Q<Label>("archive-later-moves");
            _archiveShortest = _root.Q<Label>("archive-shortest");
            _archiveNotice = _root.Q<Label>("archive-notice");
            _archiveBoard = _root.Q("archive-board");
            _archiveRows = _root.Q("archive-rows");
            _archiveAll = Click("archive-all", () => _allPastRows = !_allPastRows);
            _archiveBoardEmpty = _root.Q<Label>("archive-board-empty");
            _archivePrev = Click("archive-prev", () => _daily.Archive.ShowMonth(-1));
            _archiveNext = Click("archive-next", () => _daily.Archive.ShowMonth(1));
            _archiveWatch = Click("archive-watch", _daily.WatchMine);
            _archiveSolution = Click("archive-solution", _daily.ShowShortest);
            Click("archive-restart", _daily.RestartPast);
            Click("archive-today", OpenDaily);

            VisualElement legend = _root.Q("archive-legend");
            foreach ((string classes, string text) in new[]
                {
                    ("cal-cell--perfect", "Perfect"), ("cal-cell--solved", "Solved"), ("legend-ring cal-ring--solved", "Solved later"),
                    ("cal-cell--none", "Not solved"),
                })
                legend.Add(LegendItem("legend-swatch " + classes, text));
            legend.Add(LegendItem("legend-swatch cal-seen", "Saw the solution"));
        }

        private static VisualElement LegendItem(string classes, string text)
        {
            var item = new VisualElement();
            item.AddToClassList("legend-item");
            var swatch = new VisualElement();
            foreach (string name in classes.Split(' '))
                swatch.AddToClassList(name);
            var label = new Label(text);
            label.AddToClassList("legend-text");
            item.Add(swatch);
            item.Add(label);
            return item;
        }

        // A day's look: today in gold; else filled with the result on the day, ringed by a later play worth showing.
        private static string MarkClass(DailyDay day, int today)
        {
            if (day.Number == today)
                return "cal-cell--today";
            string classes = "cal-cell--" + DailyArchive.DayResult(day).ToString().ToLowerInvariant();
            DayMark ring = DailyArchive.LaterRing(day);
            return ring == DayMark.None ? classes : classes + " cal-ring cal-ring--" + ring.ToString().ToLowerInvariant();
        }

        private static void AddMark(VisualElement cell, DailyDay day, int today)
        {
            foreach (string name in MarkClass(day, today).Split(' '))
                cell.AddToClassList(name);
        }

        // The daily screen's last seven days: a past day opens it on the calendar.
        private void ShowStrip(bool hidden)
        {
            DailyArchive archive = _daily.Archive;
            IReadOnlyList<DailyDay> days = archive.LastDays(7);
            bool show = !hidden && archive.Today > 1 && days.Count > 1;
            _dailyPast.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            string key = show ? string.Join("|", days.Select(d => $"{d.Number}{MarkClass(d, archive.Today)}")) : "";
            if (key == _shownStrip)
                return;
            _shownStrip = key;
            _dailyStrip.Clear();
            if (!show)
                return;
            foreach (DailyDay day in days)
            {
                DailyArchive.TryParse(day.Date, out DateTime date);
                int number = day.Number;
                var cell = new Button(() =>
                {
                    if (number != archive.Today)
                        _daily.OpenArchive(number);
                });
                cell.AddToClassList("cal-cell");
                cell.AddToClassList("strip-day");
                AddMark(cell, day, archive.Today);
                var dow = new Label(date.ToString("ddd", CultureInfo.InvariantCulture).ToUpperInvariant());
                dow.AddToClassList("strip-dow");
                var num = new Label(date.Day.ToString());
                num.AddToClassList("strip-num");
                cell.Add(dow);
                cell.Add(num);
                AddSeen(cell, day);
                _dailyStrip.Add(cell);
            }
        }

        private static void AddSeen(VisualElement cell, DailyDay day)
        {
            if (!day.SawSolution)
                return;
            var dot = new VisualElement();
            dot.AddToClassList("cal-seen");
            dot.pickingMode = PickingMode.Ignore;
            cell.Add(dot);
        }

        private void ShowArchive()
        {
            DailyArchive archive = _daily.Archive;
            _archiveSub.text = archive.HasCalendar
                ? $"{archive.SolvedCount} of {archive.PastCount} solved, {archive.PerfectCount} perfect."
                : archive.Error ?? "Loading...";
            _archiveMonth.text = archive.ShownYear > 0
                ? new DateTime(archive.ShownYear, archive.ShownMonth, 1).ToString("MMMM yyyy", CultureInfo.InvariantCulture) : "";
            _archivePrev.SetEnabled(archive.CanShowMonth(-1));
            _archiveNext.SetEnabled(archive.CanShowMonth(1));
            ShowCalendar(archive);

            PastPuzzle past = archive.Past;
            int shown = past?.Number ?? archive.Selected;
            DailyDay day = archive.Day(shown);
            _archiveDay.style.display = shown > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            ShowPastLeaderboard(past);
            if (shown == 0)
                return;
            DailyArchive.TryParse(day?.Date ?? "", out DateTime date);
            _archiveDayTitle.text = day != null
                ? $"{date.ToString("dddd, MMM d", CultureInfo.InvariantCulture).ToUpperInvariant()}  ·  #{day.Number}" : $"#{shown}";
            string miss = past != null ? _daily.Miss(past.Number) : null;
            _archiveDayHeadline.EnableInClassList("is-miss", miss != null);
            _archiveDayHeadline.text = miss != null ? miss : past != null && past.Submitting && _daily.SendingSlowly ? "Sending..." : past == null ? (archive.LoadingPast ? "Loading..." : "Couldn't load it")
                : past.IsPerfect ? $"Perfect: {past.BestMoves} moves"
                : past.BestMoves > 0 ? $"Solved in {past.BestMoves} moves"
                : past.Opened || past.SawSolution ? "Not solved yet" : "Not played yet";
            _archiveStats.style.display = past != null ? DisplayStyle.Flex : DisplayStyle.None;
            _archiveWatch.style.display = past != null && past.MySolution.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _archiveSolution.style.display = past != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (past == null)
            {
                _archiveDayDetail.text = archive.LoadingPast ? "" : archive.Error ?? "";
                _archiveNotice.style.display = DisplayStyle.None;
                return;
            }
            _archiveDayMoves.text = past.DayMoves > 0 ? past.DayMoves.ToString() : "-";
            _archiveLaterMoves.text = past.LaterMoves > 0 ? past.LaterMoves.ToString() : "-";
            _archiveShortest.text = past.ShortestLength.ToString();
            string onTheDay = past.DayMoves > 0 ? $"On the day you solved it in {past.DayMoves} moves ({DailyState.Clock(past.DaySeconds)})."
                : past.Opened ? "You opened it on the day but didn't solve it." : "You didn't play it on the day.";
            _archiveDayDetail.text = onTheDay + (past.SawSolution ? " You've seen the solution." : "");
            _archiveSolution.text = past.SawSolution ? "Show the solution again" : "Show the solution";
            string notice = _daily.Notice;
            _archiveNotice.text = notice ?? "";
            _archiveNotice.style.display = notice != null ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // The picked day's own leaderboard: its top 10, and the player's row if they solved it on the day but aren't in them.
        private void ShowPastLeaderboard(PastPuzzle past)
        {
            DailyLeaderboard board = past?.Leaderboard;
            _archiveBoard.style.display = board != null ? DisplayStyle.Flex : DisplayStyle.None;
            bool any = board?.Top != null && board.Top.Length > 0;
            _archiveBoardEmpty.style.display = board != null && !any ? DisplayStyle.Flex : DisplayStyle.None;
            if (board != null && board.Number != _pastRowsFor)
            {
                _pastRowsFor = board.Number;
                _allPastRows = false;
            }
            int listed = any ? board.Top.Length : 0;
            ShowAllButton(_archiveAll, listed, _allPastRows);
            string rows = any ? board.Number + ":" + _allPastRows + string.Join("|", Array.ConvertAll(board.Top, e => $"{e.Name}/{e.Moves}/{e.Seconds:0}/{e.IsMe}")) + board.MyRank : "";
            if (rows == _shownPastRows)
                return;
            _shownPastRows = rows;
            _archiveRows.Clear();
            if (!any)
                return;
            int shown = _allPastRows ? listed : Math.Min(listed, LeaderboardRows);
            for (int i = 0; i < shown; i++)
                _archiveRows.Add(LeaderboardRow(i + 1, board.Top[i].IsMe ? "You" : board.Top[i].Name, board.Top[i].Moves, board.Top[i].Seconds, board.Top[i].IsMe));
            if (board.MyRank > 0 && Array.FindIndex(board.Top, e => e.IsMe) is int mine && (mine < 0 || mine >= shown))
                _archiveRows.Add(LeaderboardRow(board.MyRank, "You", past.DayMoves, past.DaySeconds, true));
        }

        // The shown month, Sunday first: a cell per day, coloured by the player's result; rebuilt only when something changes.
        private void ShowCalendar(DailyArchive archive)
        {
            if (archive.ShownYear == 0)
            {
                _archiveGrid.Clear();
                _shownCalendar = null;
                return;
            }
            var first = new DateTime(archive.ShownYear, archive.ShownMonth, 1);
            int count = DateTime.DaysInMonth(first.Year, first.Month);
            var key = new System.Text.StringBuilder($"{first:yyyy-MM}/{archive.Selected}/{archive.Today}/");
            for (int d = 1; d <= count; d++)
            {
                DailyDay day = archive.DayOn(first.AddDays(d - 1));
                key.Append(day == null ? "-" : MarkClass(day, archive.Today) + (day.SawSolution ? "s" : "")).Append(',');
            }
            if (key.ToString() == _shownCalendar)
                return;
            _shownCalendar = key.ToString();
            _archiveGrid.Clear();

            var head = new VisualElement();
            head.AddToClassList("cal-row");
            foreach (string name in new[] { "S", "M", "T", "W", "T", "F", "S" })
            {
                var label = new Label(name);
                label.AddToClassList("cal-dow");
                head.Add(label);
            }
            _archiveGrid.Add(head);

            int offset = (int)first.DayOfWeek; // Sunday first, as North American calendars are
            int cells = (offset + count + 6) / 7 * 7;
            VisualElement row = null;
            for (int i = 0; i < cells; i++)
            {
                if (i % 7 == 0)
                {
                    row = new VisualElement();
                    row.AddToClassList("cal-row");
                    _archiveGrid.Add(row);
                }
                int dayOfMonth = i - offset + 1;
                DailyDay day = dayOfMonth >= 1 && dayOfMonth <= count ? archive.DayOn(first.AddDays(dayOfMonth - 1)) : null;
                int number = day?.Number ?? 0;
                var cell = new Button(() =>
                {
                    if (number > 0)
                        _daily.SelectPast(number);
                });
                cell.AddToClassList("cal-cell");
                if (dayOfMonth < 1 || dayOfMonth > count)
                {
                    cell.AddToClassList("cal-cell--empty");
                    cell.SetEnabled(false);
                }
                else
                {
                    cell.text = dayOfMonth.ToString();
                    if (day == null)
                    {
                        cell.AddToClassList("cal-cell--off"); // before the first puzzle, or still to come
                        cell.SetEnabled(false);
                    }
                    else
                    {
                        AddMark(cell, day, archive.Today);
                        cell.EnableInClassList("is-selected", number == archive.Selected);
                        AddSeen(cell, day);
                    }
                }
                row.Add(cell);
            }
        }

        private VisualElement LeaderboardRow(int place, string name, int moves, double seconds, bool me)
        {
            var row = new VisualElement();
            row.AddToClassList("lb-row");
            row.EnableInClassList("is-me", me);
            var rank = new Label(place.ToString());
            rank.AddToClassList("lb-rank");
            if (place <= 3)
                rank.AddToClassList($"lb-rank--{place}");
            var who = new Label(name);
            who.AddToClassList("lb-name");
            var count = new Label(moves.ToString());
            count.AddToClassList("lb-moves");
            var time = new Label(DailyState.Clock(seconds));
            time.AddToClassList("lb-time");
            row.Add(rank);
            row.Add(who);
            row.Add(count);
            row.Add(time);
            return me ? OwnRow(row) : row;
        }

        private void ShowProfile()
        {
            string name = _game.PlayerName;
            _profileName.text = name.Length > 0 ? name : "Guest";
            // A name set elsewhere (the other box, ?name= in the link) shows in both boxes, except the one being typed in.
            foreach (TextField field in new[] { _nameField, _profileNameField })
                if (field.value != name && !HasFocus(field))
                    field.SetValueWithoutNotify(name);
            _profileAvatar.text = name.Length > 0 ? name.Substring(0, 1).ToUpperInvariant() : "?";
            _topbarAvatar.text = _profileAvatar.text;
            ShowAccount();
        }

        private const string PrivacyUrl = "https://ricochet.thomasliu.dev/privacy.html";

        // Guests can sign in. Signed-in players can manage their account.
        private void ShowAccount()
        {
            bool signedIn = _account.SignedIn, open = _profilePopover.ClassListContains("is-open");
            if (open)
                _account.Check();
            else if (!_account.Busy)
            {
                _account.ConfirmingDelete = false;
                _account.ClearMessage();
            }
            _profileSub.text = signedIn ? "Signed in" : "Sign in to save your streak";
            _accountTitle.text = signedIn ? "Signed in as" : "Playing as a guest";
            _accountEmail.text = signedIn ? _account.Email : "";
            _accountEmail.style.display = signedIn ? DisplayStyle.Flex : DisplayStyle.None;
            _accountBody.text = signedIn ? "" : "Keep your streak on every device.";
            _accountBody.style.display = signedIn ? DisplayStyle.None : DisplayStyle.Flex;
            _signIn.style.display = !signedIn && GoogleSignIn.Supported ? DisplayStyle.Flex : DisplayStyle.None;
            _signIn.SetEnabled(!_account.Busy && !_passwordBusy);
            _emailSignIn.style.display = signedIn ? DisplayStyle.None : DisplayStyle.Flex;
            _emailSignIn.SetEnabled(!_account.Busy && !_passwordBusy);
            _addPassword.style.display = _account.CanAddPassword && !_account.ConfirmingDelete ? DisplayStyle.Flex : DisplayStyle.None;
            _addPassword.SetEnabled(!_account.Busy && !_passwordBusy);
            _signOut.style.display = signedIn ? DisplayStyle.Flex : DisplayStyle.None;
            _deleteAccount.style.display = signedIn ? DisplayStyle.Flex : DisplayStyle.None;
            _signOut.SetEnabled(!_account.Busy);
            _deleteAccount.SetEnabled(!_account.Busy);
            bool confirming = signedIn && _account.ConfirmingDelete;
            _accountActions.style.display = confirming ? DisplayStyle.None : DisplayStyle.Flex;
            _accountConfirm.EnableInClassList("is-open", confirming);
            string message = _account.Message;
            _accountMessage.text = message ?? "";
            _accountMessage.style.display = string.IsNullOrEmpty(message) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void BindHome()
        {
            _homeDaily = _root.Q("home-daily");
            _homeWeek = _root.Q("home-week");
            _homeDailyKicker = _root.Q<Label>("home-daily-kicker");
            _homeDailyCorner = _root.Q<Label>("home-daily-corner");
            _homeDailyNumber = _root.Q<Label>("home-daily-number");
            _homeDailyHeadline = _root.Q<Label>("home-daily-headline");
            _homeDailySubline = _root.Q<Label>("home-daily-subline");
            for (int i = 0; i < 7; i++)
            {
                var day = new VisualElement();
                day.AddToClassList("home-day");
                _homePawns[i] = Pawn("home-pawn", 28f);
                day.Add(_homePawns[i]);
                _homeBars[i] = new VisualElement();
                _homeBars[i].AddToClassList("home-bar");
                // The bars rise one after another.
                _homeBars[i].style.transitionDelay = new List<TimeValue> { new TimeValue(0.05f * i), new TimeValue(0f), new TimeValue(0f), new TimeValue(0f) };
                day.Add(_homeBars[i]);
                _homeLetters[i] = new Label();
                _homeLetters[i].AddToClassList("home-day-letter");
                day.Add(_homeLetters[i]);
                _homeWeek.Add(day);
            }
            // Play with friends: three of the robots, overlapping.
            VisualElement crew = _root.Q("home-crew");
            RobotColor[] colors = { RobotColor.Red, RobotColor.Blue, RobotColor.Yellow };
            VisualElement solo = Pawn("home-crew-pawn", 26f, new Vector2(1f, 0f), pad: 2f);
            solo.AddToClassList("is-first");
            PaintPawn(solo, Theme.RobotColor(RobotColor.Green));
            _root.Q("home-practice-pawn").Add(solo);
            for (int i = 0; i < colors.Length; i++)
            {
                // Looking right, towards the title.
                VisualElement pawn = Pawn("home-crew-pawn", 26f, new Vector2(1f, 0f), pad: 2f);
                pawn.EnableInClassList("is-first", i == 0);
                PaintPawn(pawn, Theme.RobotColor(colors[i]));
                crew.Add(pawn);
            }
            _root.Query(className: "brand-robots").ForEach(FillLogo);
            _still = Viewport.ReducedMotion;
            _app.EnableInClassList("app--still", _still);
        }

        // The board's wooden pawn in UI elements (BoardView's Wood case, scaled to `size` px across): edge, body, band, head, eyes.
        // look: where the pupils point (-1..1 each way; 0 = straight ahead). pad: a ring of the root's own background around it.
        // The logo: the four robots, looking at each other.
        private void FillLogo(VisualElement logo)
        {
            RobotColor[] colors = { RobotColor.Red, RobotColor.Blue, RobotColor.Green, RobotColor.Yellow };
            VisualElement row = null;
            for (int i = 0; i < colors.Length; i++)
            {
                if (i % 2 == 0)
                {
                    // Rows of its own: wrapping breaks when the window's scale rounds the widths up.
                    row = new VisualElement();
                    row.AddToClassList("brand-robots-row");
                    logo.Add(row);
                }
                VisualElement pawn = Pawn("brand-pawn", 18f, new Vector2(i % 2 == 0 ? 1f : -1f, 0f));
                PaintPawn(pawn, Theme.RobotColor(colors[i]));
                row.Add(pawn);
            }
        }

        private static VisualElement Pawn(string className, float size, Vector2 look = default, float pad = 0f)
        {
            var pawn = new VisualElement { pickingMode = PickingMode.Ignore };
            pawn.AddToClassList(className);
            float edge = size * 0.05f;
            pawn.style.width = size + 2 * pad;
            pawn.style.height = size + edge + 2 * pad;
            pawn.style.borderTopLeftRadius = pawn.style.borderTopRightRadius = pawn.style.borderBottomLeftRadius = pawn.style.borderBottomRightRadius = size / 2 + pad;
            Layer("pawn-edge", size, pad + edge);
            Layer("pawn-body", size, pad);
            float lift = size * 0.033f;
            Layer("pawn-band", size * 0.78f, pad + size * 0.11f - lift);
            Layer("pawn-head", size * 0.667f, pad + size * 0.1665f - lift);
            float eyeW = size * 0.222f, eyeH = size * 0.261f, pupilW = size * 0.111f, pupilH = size * 0.133f;
            for (int e = 0; e < 2; e++)
            {
                var eye = new VisualElement { pickingMode = PickingMode.Ignore };
                eye.AddToClassList("pawn-eye");
                eye.style.position = Position.Absolute;
                eye.style.width = eyeW;
                eye.style.height = eyeH;
                eye.style.left = pad + size / 2 + (e == 0 ? -1 : 1) * size * 0.128f - eyeW / 2;
                eye.style.top = pad + size / 2 - size * 0.056f - eyeH / 2;
                eye.style.borderTopLeftRadius = eye.style.borderTopRightRadius = eye.style.borderBottomLeftRadius = eye.style.borderBottomRightRadius = eyeW / 2;
                var pupil = new VisualElement { pickingMode = PickingMode.Ignore };
                pupil.AddToClassList("pawn-pupil");
                pupil.style.position = Position.Absolute;
                pupil.style.width = pupilW;
                pupil.style.height = pupilH;
                pupil.style.left = (eyeW - pupilW) / 2 + look.x * size * 0.05f;
                pupil.style.top = (eyeH - pupilH) / 2 - look.y * size * 0.055f;
                pupil.style.borderTopLeftRadius = pupil.style.borderTopRightRadius = pupil.style.borderBottomLeftRadius = pupil.style.borderBottomRightRadius = pupilW / 2;
                eye.Add(pupil);
                pawn.Add(eye);
            }
            return pawn;

            void Layer(string name, float d, float top)
            {
                var layer = new VisualElement { pickingMode = PickingMode.Ignore };
                layer.AddToClassList(name);
                layer.style.position = Position.Absolute;
                layer.style.width = layer.style.height = d;
                layer.style.left = pad + (size - d) / 2;
                layer.style.top = top;
                layer.style.borderTopLeftRadius = layer.style.borderTopRightRadius = layer.style.borderBottomLeftRadius = layer.style.borderBottomRightRadius = d / 2;
                pawn.Add(layer);
            }
        }

        private static void PaintPawn(VisualElement pawn, Color fill)
        {
            pawn.Q(className: "pawn-edge").style.backgroundColor = Color.Lerp(fill, Color.black, 0.35f);
            pawn.Q(className: "pawn-body").style.backgroundColor = fill;
            pawn.Q(className: "pawn-band").style.backgroundColor = Color.Lerp(fill, Color.black, 0.2f);
            pawn.Q(className: "pawn-head").style.backgroundColor = Color.Lerp(fill, Color.white, 0.18f);
        }

        // Share sends the result when today's puzzle is loaded (browsers only share or copy straight from a click);
        // otherwise the daily screen, which has its own Share button.
        private void ShareFromHome()
        {
            if (_daily.State.Number == _daily.Home.Number && _daily.State.HasSolved)
            {
                if (_daily.Share() != ShareRoute.Sheet)
                    _homeCopiedUntil = Time.time + 1.5f;
            }
            else
                OpenDaily();
        }

        private static readonly string[] BarKinds =
            { "none", "missed", "solved", "perfect", "today", "today-solved", "today-perfect", "future", "frozen" };

        private void ShowHome()
        {
            // A lobby link that didn't work: the join screen says why and takes the code by hand.
            if (_game.LaunchedIntoLobby && !_linkFailureShown && _game.Status.StartsWith("Join failed"))
            {
                _linkFailureShown = true;
                _chosen = Screen.Play;
            }
            _playStatus.text = _game.Status.StartsWith("Join failed") || _game.Status.StartsWith("Enter") ? _game.Status : "";
            HomeDaily home = _daily.Home;
            home.OnToday(_daily.State);
            bool onHome = Current == Screen.Home && !_tutorial.IsActive;
            if (onHome)
                _daily.RefreshHome();
            bool data = home.HasData;
            _homeDaily.EnableInClassList("is-plain", !data);
            _homeDaily.EnableInClassList("is-solved", data && home.Solved);
            _homeDaily.EnableInClassList("is-perfect", data && home.Perfect);
            _homeDailyKicker.text = home.Kicker;
            string corner = home.Corner;
            _homeDailyCorner.EnableInClassList("is-empty", corner.Length == 0);
            if (corner.Length > 0)
                _homeDailyCorner.text = corner;
            _homeDailyNumber.text = data ? home.Number.ToString() : "";
            _homeDailyHeadline.text = data ? home.Headline : "Daily puzzle";
            _homeDailySubline.text = data ? home.Subline : "";
            _homeDailySubline.style.display = _homeDailySubline.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _homeDailyPlay.text = data ? $"Play No. {home.Number}" : "Play today’s puzzle";
            _homeDailyShare.text = Time.time < _homeCopiedUntil ? "Copied!" : "Share";

            // The streak line under the button; it pops when it grows, and the flame lights up once today is solved.
            int streak = data ? home.Streak : _daily.KnownStreak;
            _homeDailyStreak.text = $"{streak}-day streak";
            Display(_homeDailyStreak.parent, streak > 0);
            string freeze = data ? home.FreezeLine : "";
            _homeDailyFreeze.text = freeze.Length > 0 ? "·  " + freeze : "";
            ShowSavedStreak(home);
            if (onHome && data)
            {
                if (_homeStreakSeen >= 0 && streak > _homeStreakSeen && !_still)
                    Pop(_homeDailyStreak, "is-pop", 900, 320);
                _homeStreakSeen = streak;
                _homeFlame.Show(home.Solved ? FlameState.Lit : home.JustSaved ? FlameState.Frozen : FlameState.Waiting, _still, 900);
            }

            if (!data)
                return;
            WeekBar[] week = home.Week();
            Color pawnColor = Theme.RobotColor(_daily.State.Number == home.Number && _daily.State.Round?.Target.Robot is RobotColor target
                ? target : RobotColor.Red);
            for (int i = 0; i < 7; i++)
            {
                WeekBar bar = week[i];
                _homeBars[i].style.height = 8f + bar.Moves * 4.6f;
                for (int k = 0; k < BarKinds.Length; k++)
                    _homeBars[i].EnableInClassList("home-bar--" + BarKinds[k], (int)bar.Kind == k);
                _homeLetters[i].text = bar.Letter;
                _homeLetters[i].EnableInClassList("is-today", bar.IsToday);
                _homePawns[i].style.display = bar.IsToday ? DisplayStyle.Flex : DisplayStyle.None;
                PaintPawn(_homePawns[i], pawnColor);
            }

            if (!onHome)
            {
                _homeRisen = false; // rise again on the next visit
                return;
            }
            int today = Array.FindIndex(week, b => b.IsToday);
            if (!_homeRisen)
            {
                _homeRisen = true;
                if (!_still)
                {
                    _homeWeek.AddToClassList("is-hidden");
                    _homeWeek.schedule.Execute(() => _homeWeek.RemoveFromClassList("is-hidden")).ExecuteLater(60);
                }
            }
            // Solved since Home last showed it: today's bar fills (its colours ease in) and the pawn hops, after the rise.
            WeekBarKind todayKind = today >= 0 ? week[today].Kind : WeekBarKind.None;
            if (_homeTodaySeen == WeekBarKind.Today && todayKind != WeekBarKind.Today && today >= 0 && !_still)
                Pop(_homePawns[today], "is-hop", 520, 170);
            _homeTodaySeen = todayKind;
        }

        private void ShareDailyImage()
        {
            var colors = new string[4];
            for (int i = 0; i < 4; i++)
                colors[i] = "#" + ColorUtility.ToHtmlStringRGB(Theme.RobotColor((RobotColor)i));
            _daily.ShareAsImage(colors);
        }

        // Adds a class after a delay and takes it off again: a one-off pop or hop (the USS transition does the motion).
        private static void Pop(VisualElement element, string className, long afterMs, long holdMs)
        {
            element.schedule.Execute(() =>
            {
                element.AddToClassList(className);
                element.schedule.Execute(() => element.RemoveFromClassList(className)).ExecuteLater(holdMs);
            }).ExecuteLater(afterMs);
        }

        private void ShowStage()
        {
            GameTheme theme = Theme;
            Target target = Session.Round.Target;
            Color targetColor = theme.TargetColor(target);
            _goalIcon.style.backgroundImage = new StyleBackground(target.Robot.HasValue
                ? ShapeSprites.TargetSymbol(target.Robot) : ShapeSprites.AnyTargetSymbol(theme.RobotColors));
            _goalIcon.style.unityBackgroundImageTintColor = target.Robot.HasValue ? targetColor : Color.white;
            string robot = target.Robot.HasValue ? $"the {target.Robot.Value} robot" : "any robot";
            int best = Scratchpad.PracticeShortest;
            string color = ColorUtility.ToHtmlStringRGB(Readable(targetColor));
            // Always one line, so the board never shrinks: the short form ("Red robot to its target in 6") when the
            // sentence doesn't fit beside the banner (a narrow stage, a replay's longer banner), else an ellipsis.
            string full = $"Get <b><color=#{color}>{robot}</color></b> to its target" + (best > 0 ? $" in {best} move{(best == 1 ? "" : "s")}" : "");
            string brief = $"<b><color=#{color}>{(target.Robot.HasValue ? $"{target.Robot.Value} robot" : "Any robot")}</color></b> to its target" + (best > 0 ? $" in {best}" : "");
            _goalLabel.text = Compact || Current == Screen.Home || !GoalFits(full) ? brief : full;

            Color frame = theme.FrameColor(Session.Mode, target);
            _banner.text = BannerText(Session);
            _banner.style.backgroundColor = frame;
            _banner.style.color = theme.TextOn(frame);

            // A controllable replay puts its buttons in this row in place of Undo and Shortest (both greyed during it,
            // and the same as Reset / Again once it ends); the keys still work.
            bool practice = Session.IsPractice;
            bool replay = Session.CanControlReplay;
            _undo.style.display = !replay ? DisplayStyle.Flex : DisplayStyle.None;
            _newBoard.style.display = practice && !_tutorial.IsActive ? DisplayStyle.Flex : DisplayStyle.None;
            _shortest.style.display = practice && !replay && !_tutorial.IsActive ? DisplayStyle.Flex : DisplayStyle.None;
            _undo.SetEnabled(Scratchpad.CanPerform(ControlAction.Undo));
            _reset.SetEnabled(Scratchpad.CanPerform(ControlAction.Reset));
            _newBoard.SetEnabled(Scratchpad.CanPerform(ControlAction.NewBoard));
            _shortest.SetEnabled(Scratchpad.CanPerform(ControlAction.Shortest));

            _replayBar.style.display = replay ? DisplayStyle.Flex : DisplayStyle.None;
            if (replay)
                _replayPause.text = !Session.ReplayPaused && !Session.ReplayFinished ? "Pause" : Session.ReplayFinished ? "Again" : "Play";

            if (BoardHidden || SheetCoversBoard)
            {
                _boardTip.RemoveFromClassList("is-visible");
                _boardOverlay.RemoveFromClassList("is-visible");
                return;
            }
            ShowTip();
            ShowOverlay();
        }

        // The countdown before a board, or "Finding a 6-move board...", over the board itself.
        private void ShowOverlay()
        {
            string search = Scratchpad.SearchStatus;
            bool counting = Session.IsCountingDown;
            bool visible = counting || search != null;
            _boardOverlay.EnableInClassList("is-visible", visible);
            if (!visible)
                return;
            Rect board = BoardOnPanel();
            _boardOverlay.style.left = board.x;
            _boardOverlay.style.top = board.y;
            _boardOverlay.style.width = board.width;
            _boardOverlay.style.height = board.height;
            if (counting)
            {
                float left = Session.CountdownLeft(Time.time);
                _overlayCaption.text = left > 0f ? Session.CountdownCaption : "";
                _overlayNumber.text = left > 0f ? Mathf.CeilToInt(left).ToString() : "";
                _overlayHint.text = "";
            }
            else
            {
                _overlayCaption.text = search;
                _overlayNumber.text = "";
                _overlayHint.text = Compact ? "Tap New to stop" : Touch ? "Tap New board to stop" : "N or Esc to stop";
            }
        }

        private const string TipSeenKey = "Ricochet.SeenMoveTip";

        private const float TipFrameOverlap = 0.024f;

        // How to move, on the board's bottom frame (clear of the squares), until the player's first move ever (then never again here).
        private void ShowTip()
        {
            bool seen = PlayerPrefs.GetInt(TipSeenKey, 0) == 1;
            if (!seen && Session.Moves.Count > 0 && !Session.IsReplaying)
            {
                PlayerPrefs.SetInt(TipSeenKey, 1);
                seen = true;
            }
            bool show = !seen && !_tutorial.IsActive && Session.AcceptsInput && !Session.IsCountingDown && Scratchpad.SearchStatus == null;
            _boardTip.EnableInClassList("is-visible", show);
            if (!show)
                return;
            Rect board = BoardOnPanel();
            _boardTip.style.left = board.x + board.width * 0.08f;
            _boardTip.style.width = board.width * 0.84f;
            _boardTip.style.top = board.yMax - board.width * TipFrameOverlap;
        }

        // ---- The full-board tutorial (TutorialState) ----

        private void StartTutorial()
        {
            if (_game.Match.InLobby || _tutorial.IsActive)
                return;
            PlayerPrefs.SetInt(TutorialDoneKey, 1);
            PlayerPrefs.SetInt(TipSeenKey, 1); // the card says how to move
            PlayerPrefs.Save();
            _tutorial.Start();
            UsageTracker.Track("tutorial_start");
            ShowTutorialLesson();
            _chosen = Screen.Home;
        }

        // Skip, or one of the done screen's buttons: a normal practice board behind whatever comes next.
        private void EndTutorial(bool finished)
        {
            UsageTracker.Track(finished ? "tutorial_finish" : "tutorial_skip");
            _tutorial.End();
            _tutorialCard.RemoveFromClassList("is-visible");
            Scratchpad.ShowHint(null);
            Scratchpad.PlayOffline();
            _chosen = Screen.Home;
            _scrolledFor = null;
        }

        private void NextTutorialLesson()
        {
            UsageTracker.Track("tutorial_lesson_" + _tutorial.Lesson);
            _tutorial.NextLesson();
            ShowTutorialLesson();
        }

        private void ShowTutorialLesson()
        {
            _tutorialShown = null;
            _tutorialHintShown = null;
            _tutorialSolvedAt = _tutorialAstrayAt = -1f;
            Scratchpad.ShowHint(null);
            if (_tutorial.Round != null)
                Scratchpad.ShowTutorial(_tutorial.Round, _tutorial.BestMoves);
            // The done screen's crew pops up again each time it opens.
            foreach (VisualElement pawn in _tutorialPawns)
                pawn.AddToClassList("is-hidden");
        }

        // Lesson 4: back to the start, with the best solution suggested one move at a time.
        private void ShowMeTutorial()
        {
            _tutorial.ShowMe();
            Scratchpad.ResetToStart();
        }

        private void PrepareTutorial()
        {
            if (!_tutorialChecked)
            {
                // The first frame (the game controller has read the address by now): a new player who didn't come
                // from a lobby link starts here.
                _tutorialChecked = true;
                if (_newPlayer && !_game.LaunchedIntoLobby && !_game.SkipTutorial)
                    StartTutorial();
            }
            if (_tutorial.IsActive && !_tutorial.IsDone && Session.Round != _tutorial.Round)
            {
                _tutorial.End(); // another board took over (the daily, a lobby): the tutorial is over
                Scratchpad.ShowHint(null);
            }
        }

        private void ShowTutorial()
        {
            bool show = _tutorial.IsActive && _layout != Layout.Rotate;
            _tutorialCard.EnableInClassList("is-visible", show);
            _app.EnableInClassList("app--tutorial-done", _tutorial.IsDone);
            _tutorialCard.EnableInClassList("is-done", _tutorial.IsDone);
            _undo.EnableInClassList("btn--primary", show && _tutorial.Overshooting);
            if (!show)
                return;

            bool done = _tutorial.IsDone;
            if (!done)
            {
                _tutorial.Update(Session.Robots, Session.Moves.Count, Session.IsSolved);
                if (_tutorial.Solved && _tutorialSolvedAt < 0f)
                    _tutorialSolvedAt = Time.time;
                else if (!_tutorial.Solved)
                    _tutorialSolvedAt = -1f;

                // A move off the lesson's path: say so, then take it back.
                if (_tutorial.WentAstray && _tutorialAstrayAt < 0f)
                    _tutorialAstrayAt = Time.time;
                else if (!_tutorial.WentAstray)
                    _tutorialAstrayAt = -1f;
                else if (Time.time - _tutorialAstrayAt > 0.8f && Session.AcceptsInput && !Session.IsSolved)
                    Scratchpad.Perform(ControlAction.Undo);

                if (!Equals(_tutorial.Hint, _tutorialHintShown))
                {
                    _tutorialHintShown = _tutorial.Hint;
                    if (_tutorial.RobotToSelect is RobotColor robot && Session.AcceptsInput)
                        Scratchpad.SelectRobot(robot);
                }
                // The hint waits for the slide to finish, so the dot shows where the robot will stop from where it stands.
                Scratchpad.ShowHint(Session.AcceptsInput ? _tutorial.Hint : null);
            }

            // The solved line waits for the burst; until then the lesson's last line stays up.
            bool celebrating = _tutorial.Solved && Time.time - _tutorialSolvedAt <= 1.2f;
            string line = done ? "Fewest moves wins." : celebrating ? _tutorialLine.text : _tutorial.Line(Touch || Compact);
            if (line != _tutorialShown)
            {
                _tutorialShown = line;
                _tutorialLine.text = line;
                // Rise in: start hidden for a frame, then let the transition bring it up.
                _tutorialLine.AddToClassList("is-fresh");
                _tutorialLine.schedule.Execute(() => _tutorialLine.RemoveFromClassList("is-fresh")).ExecuteLater(16);
            }
            _tutorialLine.EnableInClassList("is-warning", !done && (_tutorial.WentAstray || _tutorial.Overshooting));
            _tutorialKicker.text = _tutorial.Kicker.ToUpperInvariant();
            _tutorialKicker.style.display = done ? DisplayStyle.None : DisplayStyle.Flex;

            for (int i = 0; i < _tutorialPegs.Count; i++)
            {
                Color color = Theme.RobotColor((RobotColor)i);
                bool reached = done || i < _tutorial.Lesson;
                Color off = new Color(0.925f, 0.871f, 0.757f, 0.18f);
                _tutorialPegs[i].style.backgroundColor = reached ? color : off;
                _tutorialPegs[i].EnableInClassList("is-current", !done && i == _tutorial.Lesson - 1);
                PaintPawn(_tutorialPawns[i], color);
                if (done && _tutorialPawns[i].ClassListContains("is-hidden"))
                {
                    VisualElement pawn = _tutorialPawns[i];
                    pawn.schedule.Execute(() => pawn.RemoveFromClassList("is-hidden")).ExecuteLater(120 + 90 * i);
                }
            }

            bool solved = !done && _tutorial.Solved && !celebrating;
            _tutorialSkip.style.display = done ? DisplayStyle.None : DisplayStyle.Flex;
            _tutorialShowMe.style.display = !done && !celebrating && _tutorial.CanShowMe ? DisplayStyle.Flex : DisplayStyle.None;
            _tutorialNext.style.display = solved ? DisplayStyle.Flex : DisplayStyle.None;
            _tutorialNext.text = _tutorial.Lesson == TutorialState.LessonCount ? "Done" : "Next";
            _tutorialDaily.style.display = done ? DisplayStyle.Flex : DisplayStyle.None;
            _tutorialHome.style.display = done ? DisplayStyle.Flex : DisplayStyle.None;

            // Enter goes on, like the green button.
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (solved && keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
                NextTutorialLesson();
        }

        // Whether the goal text fits on one line in the room beside the icon (the goal's width doesn't depend on its text).
        // Measured by the hidden copy, so it lags a frame behind a new text.
        private bool GoalFits(string text)
        {
            _goalMeasure.text = text;
            float room = _goalLabel.parent.layout.width - _goalIcon.layout.width - _goalLabel.resolvedStyle.marginLeft;
            float width = _goalMeasure.layout.width;
            if (float.IsNaN(room) || float.IsNaN(width) || room <= 0f)
                return true;
            return width <= room;
        }

        private string BannerText(BoardSession session)
        {
            int moves = session.Moves.Count;
            switch (session.Mode)
            {
                case BoardMode.PlayerReplay:
                case BoardMode.ShortestReplay:
                    ReplaySegment replay = session.CurrentReplay;
                    string who = replay.IsShortest ? "Shortest possible" : "Replay: " + replay.Label;
                    if (session.ReplayFinished)
                        return $"{who}  ·  {replay.Moves.Count} moves";
                    string paused = session.ReplayPaused ? "  ·  paused" : "";
                    return session.ReplayStep == 0
                        ? $"{who}  ·  {replay.Moves.Count} moves{paused}"
                        : $"{who}  ·  move {session.ReplayStep} of {replay.Moves.Count}{paused}";
                case BoardMode.RoundOver:
                    return session.Title ?? "Round over";
                default:
                    string board = session.Title ?? (session.Mode == BoardMode.Practice ? Current == Screen.Home ? "Warm-up" : "Practice board" : "Your board");
                    if (!session.IsSolved)
                        return $"{board}  ·  {moves} {(moves == 1 ? "move" : "moves")}";
                    // A practice board of a known length says how the solve compares.
                    int best = Scratchpad.PracticeShortest;
                    string verdict = best <= 0 ? "!" : moves <= best ? ": optimal!" : $"  ·  best is {best}";
                    return $"{board}  ·  solved in {moves}{verdict}";
            }
        }

        // A robot colour as text: lightened on dark grounds, darkened on light ones (yellow on cream is unreadable otherwise).
        private static Color Readable(Color color) => Palette.Current.IsLight ? Color.Lerp(color, Color.black, 0.4f) : Color.Lerp(color, Color.white, 0.25f);

        // ---- Geometry: the panel (UI units, y down) vs the screen (pixels, y up) ----

        private float PanelScale => _root.layout.width > 0f ? UnityEngine.Screen.width / _root.layout.width : 1f;

        // The stage's board area in screen pixels, for the camera to fit the board into.
        private Rect BoardAreaOnScreen()
        {
            Rect area = _boardArea.worldBound;
            float s = PanelScale;
            if (area.width <= 1f || area.height <= 1f)
                return new Rect(0f, 0f, UnityEngine.Screen.width, UnityEngine.Screen.height);
            return new Rect(area.x * s, UnityEngine.Screen.height - area.yMax * s, area.width * s, area.height * s);
        }

        // Where the board (with its frame) is drawn, in panel units.
        private Rect BoardOnPanel()
        {
            Camera camera = Scratchpad.Camera;
            GridState grid = Session.Round.Grid;
            float pad = BoardView.FrameThickness + 0.06f;
            Vector3 min = camera.WorldToScreenPoint(new Vector3(-pad, -pad));
            Vector3 max = camera.WorldToScreenPoint(new Vector3(grid.Width + pad, grid.Height + pad));
            float s = PanelScale;
            return Rect.MinMaxRect(min.x / s, (UnityEngine.Screen.height - max.y) / s, max.x / s, (UnityEngine.Screen.height - min.y) / s);
        }

        private bool HasFocus(TextField field)
        {
            var focused = _root?.panel?.focusController?.focusedElement as VisualElement;
            return focused != null && (focused == field || focused.GetFirstAncestorOfType<TextField>() == field);
        }

        // Typing in a text field: the board ignores the keys.
        private bool IsTyping()
        {
            if (_passwordMode != null)
                return true;
            Focusable focused = _root?.panel?.focusController?.focusedElement;
            return focused is TextField || (focused is VisualElement element && element.GetFirstAncestorOfType<TextField>() != null);
        }
    }
}
