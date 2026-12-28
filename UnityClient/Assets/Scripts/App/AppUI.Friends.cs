using System;
using System.Collections.Generic;
using Ricochet.Client.Board;
using Ricochet.Client.Game;
using Ricochet.Client.Network;
using SharedLogic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ricochet.Client.App
{
    // Play with friends: the join screen, the lobby (waiting room and results) and the match.
    public partial class AppUI
    {
        private const int CodeTiles = 4, SeatsPerRow = 4;
        // Past this many players the race's lanes don't fit beside the board: a list with points instead.
        private const int MostLanes = 4;
        private const float LowSeconds = 10f;

        private static readonly RobotColor[] SeatColors = { RobotColor.Yellow, RobotColor.Red, RobotColor.Blue, RobotColor.Green };

        private VisualElement _codeTiles, _lobbyCode, _lobbyPlayers, _lobbySettings, _lobbySettingsView, _lobbyHistory, _historyList;
        private VisualElement _lobbyStandings, _podium, _lobbyStandingsList, _lobbyCodeCard, _lobbyPlayersCard;
        private VisualElement _matchPlayers, _roundCard, _roundLive, _roundLeader, _roundResult, _roundWinner, _roundProgress, _roundProgressFill;
        private Label _lobbyTitle, _lobbySub, _lobbyPlayersCount, _lobbyAlone, _lobbyFeedback;
        private Label _matchTitle, _matchSub, _roundCaption, _roundHeadline, _timerValue, _roundTitle, _roundDetail, _timerSub, _matchFeedback;
        private Button _lobbyStart, _lobbyLeave, _lobbyCopy, _lobbyCopyCode, _matchWatch, _matchDone;
        private string _removing; // the player the host is about to remove
        private string _shownCode, _shownEntry, _shownSeats, _shownRace, _shownHistory, _shownStandings, _shownLeader, _shownWinner;
        private int _historyIndex = -1; // the history board that's open (-1: none)
        private float _copiedUntil;
        private Button _copiedButton;
        private bool _settingsOpen;
        private bool? _resultsOrder; // the lobby's cards are in the results' order (true) or the waiting room's (false)
        private readonly Dictionary<string, Lane> _lanes = new Dictionary<string, Lane>();

        private sealed class Lane
        {
            public VisualElement Tags, Track, Robot;
            public Label Score;
        }

        private void BindFriends()
        {
            _codeTiles = _root.Q("play-code-tiles");
            VisualElement crew = _root.Q("play-crew");
            for (int i = 0; i < SeatColors.Length; i++)
            {
                VisualElement pawn = Pawn("play-crew-pawn", 54f, new Vector2(i < 2 ? 1f : -1f, 0f));
                PaintPawn(pawn, Theme.RobotColor(SeatColors[i]));
                crew.Add(pawn);
            }
            VisualElement mine = Pawn("play-crew-pawn", 46f);
            PaintPawn(mine, Theme.RobotColor(SeatColors[0]));
            _root.Q("play-pawn").Add(mine);

            _lobbyTitle = _root.Q<Label>("lobby-title");
            _lobbySub = _root.Q<Label>("lobby-sub");
            _lobbyStandings = _root.Q("lobby-standings");
            _podium = _root.Q("lobby-podium");
            _lobbyStandingsList = _root.Q("lobby-standings-list");
            _lobbyCodeCard = _root.Q("lobby-code-card");
            _lobbyCode = _root.Q("lobby-code");
            _lobbyPlayersCard = _root.Q("lobby-players-card");
            _lobbyPlayersCount = _root.Q<Label>("lobby-players-count");
            _lobbyPlayers = _root.Q("lobby-players");
            _lobbyAlone = _root.Q<Label>("lobby-alone");
            _lobbySettings = _root.Q("lobby-settings");
            _lobbySettingsView = _root.Q("lobby-settings-view");
            _lobbyFeedback = _root.Q<Label>("lobby-feedback");
            _lobbyHistory = _root.Q("lobby-history");
            _historyList = _root.Q("history-list");
            BindSettingsCard("lobby-settings", "Change", "Close");
            BindSettingsCard("lobby-settings-view", "Show all", "Close");

            _matchTitle = _root.Q<Label>("match-title");
            _matchSub = _root.Q<Label>("match-sub");
            _roundCard = _root.Q("round-card");
            _roundLive = _root.Q("round-live");
            _roundLeader = _root.Q("round-leader");
            _roundCaption = _root.Q<Label>("round-caption");
            _roundHeadline = _root.Q<Label>("round-headline");
            _timerValue = _root.Q<Label>("timer-value");
            _roundResult = _root.Q("round-result");
            _roundWinner = _root.Q("round-winner");
            _roundTitle = _root.Q<Label>("round-title");
            _roundDetail = _root.Q<Label>("round-detail");
            _timerSub = _root.Q<Label>("timer-sub");
            _roundProgress = _root.Q("round-progress");
            _roundProgressFill = _root.Q("round-progress-fill");
            _matchFeedback = _root.Q<Label>("match-feedback");
            _matchPlayers = _root.Q("match-players");

            _lobbyCopy = Click("lobby-copy", () => Copy(_lobbyCopy, $"https://ricochet.thomasliu.dev/?lobby={_game.Match.LobbyCode}"));
            _lobbyCopyCode = Click("lobby-copy-code", () => Copy(_lobbyCopyCode, _game.Match.LobbyCode));
        }

        private void Copy(Button button, string text)
        {
            Clipboard.Copy(text);
            _copiedButton = button;
            _copiedUntil = Time.time + 2f;
        }

        // ---- The robots ----

        private Color SeatColor(string name) => Theme.RobotColor(SeatColors[_game.Match.Seat(name) % SeatColors.Length]);

        // The colours change with the board's style: part of every "is it still what's shown" check here.
        private string ColorKey => ColorUtility.ToHtmlStringRGB(Theme.RobotColor(RobotColor.Red)) + "|";

        private VisualElement PlayerPawn(string name, float size, float look = 0f, bool happy = false)
        {
            VisualElement pawn = Pawn("friend-pawn", size, new Vector2(look, 0f));
            PaintPawn(pawn, SeatColor(name));
            if (happy)
                Smile(pawn, size);
            return pawn;
        }

        // Closed, happy eyes in place of the open ones.
        private static void Smile(VisualElement pawn, float size)
        {
            pawn.Query(className: "pawn-eye").ForEach(eye => eye.style.display = DisplayStyle.None);
            var face = new VisualElement { pickingMode = PickingMode.Ignore };
            face.style.position = Position.Absolute;
            face.style.left = face.style.top = 0f;
            face.style.width = face.style.height = size;
            face.generateVisualContent += context =>
            {
                Painter2D painter = context.painter2D;
                painter.strokeColor = new Color32(0x29, 0x17, 0x08, 255);
                painter.lineWidth = size * 0.045f;
                painter.lineCap = LineCap.Round;
                Curve(0.31f, 0.48f, 0.46f, -0.12f);
                Curve(0.54f, 0.48f, 0.69f, -0.12f);

                void Curve(float x0, float y, float x1, float bend)
                {
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(x0, y) * size);
                    painter.QuadraticCurveTo(new Vector2((x0 + x1) / 2f, y + bend) * size, new Vector2(x1, y) * size);
                    painter.Stroke();
                }
            };
            pawn.Add(face);
        }

        private void Hop(VisualElement pawn, int times)
        {
            if (_still)
                return;
            for (int i = 0; i < times; i++)
                Pop(pawn, "is-hop", 350 + i * 480, 190);
        }

        private static void DrawLaneStar(MeshGenerationContext context)
        {
            Painter2D painter = context.painter2D;
            Vector2 centre = context.visualElement.contentRect.center;
            painter.BeginPath();
            for (int p = 0; p < 10; p++)
            {
                float turn = Mathf.PI * p / 5f, reach = p % 2 == 0 ? 14f : 6.4f;
                var point = centre + new Vector2(Mathf.Sin(turn), -Mathf.Cos(turn)) * reach;
                if (p == 0)
                    painter.MoveTo(point);
                else
                    painter.LineTo(point);
            }
            painter.ClosePath();
            painter.strokeColor = new Color32(0x40, 0x21, 0x0d, 255);
            painter.lineWidth = 4f;
            painter.lineJoin = LineJoin.Round;
            painter.Stroke();
            painter.fillColor = new Color32(0xff, 0xc2, 0x33, 255);
            painter.Fill();
        }

        // ---- Codes ----

        private static void FillCode(VisualElement tiles, string code, int atLeast, bool typing)
        {
            tiles.Clear();
            int count = Math.Max(atLeast, code.Length);
            for (int i = 0; i < count; i++)
            {
                var tile = new Label(i < code.Length ? code.Substring(i, 1) : "") { pickingMode = PickingMode.Ignore };
                tile.AddToClassList("code-tile");
                tile.EnableInClassList("is-empty", i >= code.Length);
                tile.EnableInClassList("is-next", typing && i == code.Length);
                if (count > 5)
                    tile.style.fontSize = 22f;
                tiles.Add(tile);
            }
        }

        private void ShowCodeEntry()
        {
            string code = _codeField.value ?? "";
            bool typing = HasFocus(_codeField);
            string shown = code + (typing ? "_" : "");
            if (shown == _shownEntry)
                return;
            _shownEntry = shown;
            FillCode(_codeTiles, code, CodeTiles, typing);
        }

        // ---- Lobby (between matches, including the results) ----

        private void ShowLobby()
        {
            MatchState match = _game.Match;
            bool finished = match.Phase == MatchPhase.Finished;
            OrderLobbyCards(finished);
            int players = match.Standings.Count;
            if (finished)
            {
                _lobbyTitle.text = match.MatchWinner == match.MyName ? "You win!" : $"{match.MatchWinner} wins!";
                _lobbySub.text = match.IAmHost ? "" : $"Waiting for {match.Host} to start a new match.";
            }
            else
            {
                _lobbyTitle.text = "Lobby";
                _lobbySub.text = match.IAmHost ? "" : $"Waiting for {match.Host} to start the match.";
            }
            Display(_lobbySub, _lobbySub.text.Length > 0);
            if (_shownCode != match.LobbyCode)
            {
                _shownCode = match.LobbyCode;
                FillCode(_lobbyCode, match.LobbyCode ?? "", 0, false);
            }
            Button copied = Time.time < _copiedUntil ? _copiedButton : null;
            _lobbyCopy.text = copied == _lobbyCopy ? "Copied!" : "Copy invite link";
            _lobbyCopyCode.text = copied == _lobbyCopyCode ? "Copied!" : "Copy code";

            // The results show the podium instead of the players (who's still here is marked there).
            Display(_lobbyStandings, finished);
            Display(_lobbyStandingsList, finished);
            if (finished)
                ShowStandings();
            else
                _shownStandings = null;
            Display(_lobbyPlayersCard, !finished || (match.IAmHost && players > 1)); // the host can remove someone here
            _lobbyPlayersCount.text = players.ToString();
            Display(_lobbyAlone, !finished && players < 2);
            ShowSeats();

            Display(_lobbySettings, match.IAmHost);
            Display(_lobbySettingsView, !match.IAmHost && match.Settings != null);
            foreach (Action refresh in _settingRefreshers)
                refresh();
            Display(_lobbyStart, match.IAmHost);
            _lobbyStart.text = finished ? "Play again" : "Start match";
            ShowFeedback(_lobbyFeedback, match.Feedback);
            ShowHistory(finished);
        }

        // The settings in a line; the button opens them all.
        private void BindSettingsCard(string card, string open, string close)
        {
            Label goal = _root.Q<Label>(card + "-goal"), line = _root.Q<Label>(card + "-line");
            VisualElement list = _root.Q(card + "-list");
            Button toggle = Click(card + "-toggle", () =>
            {
                _settingsOpen = !_settingsOpen;
                if (_settingsOpen) // they open below the fold on laptops; wait for their layout
                    list.schedule.Execute(() => GlideTo(_root.Q(card))).ExecuteLater(60);
            });
            _settingRefreshers.Add(() =>
            {
                MatchSettings s = _game.Match.Settings;
                if (s == null)
                    return;
                goal.text = s.Mini ? $"Mini boards  ·  first to {s.PointsToWin}" : $"First to {s.PointsToWin}";
                line.text = (s.RoundLimitSeconds > 0 ? $"{s.RoundLimitSeconds / 60} min a board" : "No time limit") + "  ·  "
                    + (s.MinMoves == s.MaxMoves ? $"{s.MinMoves} moves" : $"{s.MinMoves} to {s.MaxMoves} moves");
                Display(list, _settingsOpen);
                toggle.text = _settingsOpen ? close : open;
            });
        }

        // The waiting room leads with the code and the players (Start under them); the results with the podium, Play
        // again and the boards, the code moving down.
        private void OrderLobbyCards(bool finished)
        {
            if (_resultsOrder == finished)
                return;
            _resultsOrder = finished;
            _settingsOpen = false;
            VisualElement screen = _screens[Screen.Lobby];
            VisualElement[] order = finished
                ? new[] { _lobbyTitle.parent, _lobbySub, _lobbyStandings, _lobbyStandingsList, _lobbyStart, _lobbyHistory, _lobbySettings, _lobbySettingsView,
                    _lobbyCodeCard, _lobbyPlayersCard, _lobbyFeedback }
                : new[] { _lobbyTitle.parent, _lobbySub, _lobbyStandings, _lobbyStandingsList, _lobbyCodeCard, _lobbyPlayersCard, _lobbyStart, _lobbyHistory,
                    _lobbySettings, _lobbySettingsView, _lobbyFeedback };
            foreach (VisualElement element in order)
                screen.Add(element); // re-adding moves it to the end
        }

        private void ShowSeats()
        {
            MatchState match = _game.Match;
            var signature = new System.Text.StringBuilder(ColorKey);
            foreach (PlayerInfo p in match.Players)
                signature.Append(p.Name).Append('/').Append(p.Connected).Append('/').Append(match.Seat(p.Name)).Append('|');
            signature.Append(match.Host).Append('|').Append(match.MyName).Append('|').Append(_removing);
            if (signature.ToString() == _shownSeats)
                return;
            _shownSeats = signature.ToString();
            _lobbyPlayers.Clear();
            int count = match.Players.Count, places = Math.Max(1, Mathf.CeilToInt(count / (float)SeatsPerRow)) * SeatsPerRow;
            VisualElement row = null;
            for (int i = 0; i < places; i++)
            {
                if (i % SeatsPerRow == 0)
                {
                    row = new VisualElement();
                    row.AddToClassList("seat-row");
                    _lobbyPlayers.Add(row);
                }
                var seat = new VisualElement();
                seat.AddToClassList("seat");
                row.Add(seat);
                string name = "", note = "";
                if (i < count)
                {
                    PlayerInfo p = match.Players[i];
                    bool me = p.Name == match.MyName;
                    name = p.Name;
                    note = !p.Connected ? "away" : p.Name == match.Host ? "host" : me ? "you" : "";
                    seat.EnableInClassList("is-me", me);
                    seat.EnableInClassList("is-away", !p.Connected);
                    seat.Add(PlayerPawn(p.Name, 48f));
                }
                else if (places == SeatsPerRow)
                {
                    seat.AddToClassList("is-empty");
                    var ring = new VisualElement();
                    ring.AddToClassList("seat-empty");
                    seat.Add(ring);
                    name = "Empty";
                }
                else
                    seat.AddToClassList("is-spare"); // keeps the last row's seats the same width
                var label = new Label(name);
                label.AddToClassList("seat-name");
                seat.Add(label);
                if (match.IAmHost && i < count && name != match.MyName)
                {
                    seat.Add(RemoveButton(name));
                    continue;
                }
                var tag = new Label(note);
                tag.AddToClassList("seat-note");
                seat.Add(tag);
            }
        }

        // Asks once more before removing: the next seat over is a slip away on a phone.
        private Button RemoveButton(string player)
        {
            bool sure = _removing == player;
            Button button = null;
            button = new Button(() =>
            {
                button.Blur();
                if (sure)
                {
                    _removing = null;
                    _game.Remove(player);
                    return;
                }
                _removing = player;
                _lobbyPlayers.schedule.Execute(() =>
                {
                    if (_removing == player)
                        _removing = null;
                }).ExecuteLater(4000);
            }) { text = sure ? "Sure?" : "Remove" };
            button.AddToClassList("btn");
            button.AddToClassList("link-quiet");
            button.AddToClassList("seat-remove");
            button.EnableInClassList("is-sure", sure);
            return button;
        }

        // The finished match: a podium for the first three, then everyone else (players who left stay, marked) and anyone
        // who joined since.
        private void ShowStandings()
        {
            MatchState match = _game.Match;
            var signature = new System.Text.StringBuilder(ColorKey);
            foreach (FinalPlace place in match.FinalStandings)
                signature.Append(place.Name).Append('/').Append(place.Score).Append('/').Append(place.Left).Append('|');
            foreach (PlayerInfo p in match.Standings)
                signature.Append(p.Name).Append(',');
            if (signature.ToString() == _shownStandings)
                return;
            bool fresh = _shownStandings == null;
            _shownStandings = signature.ToString();
            _podium.Clear();
            _lobbyStandingsList.Clear();

            IReadOnlyList<FinalPlace> places = match.FinalStandings;
            // Second, first, third, as on a podium.
            foreach (int i in new[] { 1, 0, 2 })
                if (i < places.Count)
                    _podium.Add(PodiumPlace(places[i], Rank(i), fresh));
            for (int i = 3; i < places.Count; i++)
            {
                VisualElement row = PlayerRow(places[i].Name);
                if (places[i].Left)
                    row.Add(Tag("left", "tag--left"));
                var score = new Label(places[i].Score.ToString());
                score.AddToClassList("player-score");
                row.Add(score);
                _lobbyStandingsList.Add(row);
            }
            foreach (PlayerInfo p in match.Standings)
            {
                bool played = false;
                foreach (FinalPlace place in places)
                    played |= place.Name == p.Name;
                if (played)
                    continue;
                VisualElement row = PlayerRow(p.Name);
                row.Add(Tag("new", "tag--host"));
                _lobbyStandingsList.Add(row);
            }

            // Equal scores share a rank.
            int Rank(int index)
            {
                int rank = 1;
                foreach (FinalPlace place in places)
                    if (place.Score > places[index].Score)
                        rank++;
                return rank;
            }
        }

        private VisualElement PodiumPlace(FinalPlace place, int rank, bool fresh)
        {
            var column = new VisualElement();
            column.AddToClassList("podium-place");
            VisualElement pawn = PlayerPawn(place.Name, rank == 1 ? 76f : 54f, happy: rank == 1);
            if (rank == 1 && fresh)
                Hop(pawn, 3);
            column.Add(pawn);
            var name = new Label(place.Name == _game.Match.MyName ? "You" : place.Left ? $"{place.Name} (left)" : place.Name);
            name.AddToClassList("podium-name");
            column.Add(name);
            var step = new Label(place.Score.ToString());
            step.AddToClassList("podium-step");
            step.AddToClassList("podium-step--" + rank);
            column.Add(step);
            return column;
        }

        private VisualElement PlayerRow(string name)
        {
            var row = new VisualElement();
            row.AddToClassList("player-row");
            bool me = name == _game.Match.MyName;
            row.EnableInClassList("is-me", me);
            row.Add(PlayerPawn(name, 34f));
            var label = new Label(me ? $"{name} (you)" : name);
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
            string signature = ColorKey + _historyIndex + "/" + history.Count;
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
                if (round.WinnerName != null)
                    row.Add(PlayerPawn(round.WinnerName, 28f));
                string winner = round.WinnerName == null ? "nobody" : round.WinnerName == _game.Match.MyName ? "you" : round.WinnerName;
                var text = new Label($"Board {round.MatchRound}  ·  {winner}");
                text.AddToClassList("history-row-text");
                text.pickingMode = PickingMode.Ignore;
                var meta = new Label(MovesText(round));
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
                    AddSolutionButton(detail, round, $"{who}  ·  {solution.Moves.Count} moves{won}", new ReplaySegment(who, solution.Moves, 0.6f,
                        isPerfect: round.Shortest != null && solution.Moves.Count <= round.Shortest.Count));
                }
                if (round.Shortest != null)
                    AddSolutionButton(detail, round, $"Shortest possible  ·  {round.Shortest.Count} moves",
                        new ReplaySegment("Shortest possible", round.Shortest, 0.6f, isShortest: true));
                _historyList.Add(detail);
            }
        }

        // The winning solution's length, and the shortest's when that's better.
        private static string MovesText(HistoryRound round)
        {
            int won = 0;
            foreach (HistorySolution solution in round.Solutions)
                if (solution.Name == round.WinnerName)
                    won = solution.Moves.Count;
            int shortest = round.Shortest != null ? round.Shortest.Count : 0;
            return won == 0 ? shortest > 0 ? $"shortest {shortest}" : ""
                : shortest > 0 && shortest < won ? $"{won} moves  ·  shortest {shortest}" : $"{won} moves";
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
            MatchSettings settings = match.Settings;
            bool dealing = stage == MatchStage.Countdown || stage == MatchStage.Dealing;
            _matchTitle.text = $"Round {(dealing ? match.MatchRound + 1 : match.MatchRound)}";
            _matchSub.text = settings != null ? $"First to {settings.PointsToWin}" : "";

            // The round card: who leads and the clock, with a bar running down; then the round's result while it replays.
            string leader = null, caption = "", headline = "", clock = "", sub = "";
            bool bumped = false, low = false;
            float bar = -1f;
            int countdown = settings != null ? settings.FirstTimerSeconds : 60;
            string firstLine = $"The first solution starts a {countdown} s countdown.";
            if (dealing)
            {
                float left = match.CountdownLeft(now);
                caption = "Next board";
                headline = "Get ready";
                clock = left > 0f ? Mathf.CeilToInt(left).ToString() : "";
                sub = firstLine;
                bar = settings != null && settings.RoundLimitSeconds > 0 ? 1f : 0f;
            }
            else if (stage == MatchStage.RoundOver)
            {
                sub = ReplayText();
                ReplaySegment replay = Session.CurrentReplay;
                bar = replay != null && replay.Moves.Count > 0 ? (float)Session.ReplayStep / replay.Moves.Count : 0f;
            }
            else if (match.TimerRunning)
            {
                float left = match.TimeLeft(now);
                clock = Clock(left);
                bumped = match.TimeJustAdded(now);
                low = left <= LowSeconds;
                bar = left / Math.Max(1, countdown);
                leader = match.BestPlayer;
                bool mine = leader == match.MyName;
                caption = leader == null ? "Round ends in" : mine ? "You lead with" : $"{leader} leads with";
                headline = leader == null ? "" : match.BestMoves == 1 ? "1 move" : $"{match.BestMoves} moves";
                sub = bumped ? "The clock starts again." : mine ? "Yours is the shortest so far."
                    : match.BestMoves > 2 ? $"Find {match.BestMoves - 1} or fewer to take the lead." : "";
            }
            else
            {
                headline = "No solution yet";
                sub = firstLine;
                if (match.HasTimeLimit)
                {
                    float left = match.TimeLimitLeft(now);
                    clock = Clock(left);
                    low = left <= LowSeconds;
                    if (settings != null && settings.RoundLimitSeconds > 0)
                        bar = left / settings.RoundLimitSeconds;
                }
            }

            bool over = stage == MatchStage.RoundOver;
            _roundCard.EnableInClassList("card--gold", over || leader != null);
            Display(_roundLive, !over);
            Display(_roundResult, over);
            ShowLeader(leader);
            _roundCaption.text = caption;
            Display(_roundCaption, caption.Length > 0);
            _roundHeadline.text = headline;
            _timerValue.text = clock.Length > 0 ? clock : "\u00A0"; // keeps its line, so the card keeps its height
            _timerValue.EnableInClassList("is-bumped", bumped);
            _timerValue.EnableInClassList("is-low", low && !bumped);
            if (over)
            {
                ShowRoundWinner(match);
                _roundTitle.text = match.ResultTitle ?? "Round over";
                _roundDetail.text = match.ResultDetail ?? "";
            }
            else
                _shownWinner = null;
            _timerSub.text = sub;
            _roundProgressFill.style.width = Length.Percent(100f * Mathf.Clamp01(bar));
            Display(_matchWatch, match.CanWatchBest);
            _matchWatch.SetEnabled(!Session.IsReplaying);

            ShowRace();
            _matchDone.style.visibility = match.DoneAction != DoneAction.None ? Visibility.Visible : Visibility.Hidden;
            _matchDone.text = DoneLabel(match);
            ShowFeedback(_matchFeedback, match.Feedback);
        }

        private void ShowLeader(string leader)
        {
            string shown = leader == null ? "" : ColorKey + leader;
            if (shown == _shownLeader)
                return;
            _shownLeader = shown;
            _roundLeader.Clear();
            if (leader != null)
                _roundLeader.Add(PlayerPawn(leader, 48f));
        }

        // The round's winner, hopping once it's decided. Nobody, when no one solved it or they left.
        private void ShowRoundWinner(MatchState match)
        {
            string winner = null;
            foreach (PlayerInfo p in match.Players)
                if (p.Name == match.BestPlayer)
                    winner = p.Name;
            string shown = ColorKey + match.Round + "|" + winner;
            if (shown == _shownWinner)
                return;
            _shownWinner = shown;
            _roundWinner.Clear();
            if (winner == null)
                return;
            VisualElement pawn = PlayerPawn(winner, 60f, happy: true);
            Hop(pawn, 2);
            _roundWinner.Add(pawn);
        }

        private string ReplayText()
        {
            ReplaySegment replay = Session.CurrentReplay;
            if (replay == null)
                return _game.Match.MatchDecided ? "The results are next." : "The next board is on its way.";
            int step = Session.ReplayStep;
            string name = replay.IsShortest ? "the " + replay.Name : replay.Name;
            return step == 0 ? $"Replaying {name}..." : $"Replaying {name}  ·  move {step} of {replay.Moves.Count}";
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

        // Everyone's points: a race of robots towards the star, or a list when there are too many for lanes.
        private void ShowRace()
        {
            MatchState match = _game.Match;
            int target = match.Settings != null ? Math.Max(1, match.Settings.PointsToWin) : 1;
            bool race = match.Players.Count <= MostLanes;
            var signature = new System.Text.StringBuilder(ColorKey);
            signature.Append(race).Append(!race && match.Stage == MatchStage.Countdown).Append('|').Append(target).Append('|').Append(match.MyName);
            // The lanes stay up while the points change, so the robots can roll; the list is rebuilt.
            foreach (PlayerInfo p in race ? match.Players : match.Standings)
            {
                signature.Append('|').Append(p.Name);
                if (!race)
                    signature.Append('/').Append(p.Score).Append('/').Append(p.Done).Append('/').Append(p.Leading).Append('/').Append(p.Connected)
                        .Append('/').Append(match.BestMoves);
            }
            if (signature.ToString() != _shownRace)
            {
                _shownRace = signature.ToString();
                _matchPlayers.Clear();
                _lanes.Clear();
                foreach (PlayerInfo p in race ? match.Players : match.Standings)
                    _matchPlayers.Add(race ? AddLane(p.Name, target) : PointsRow(p, target));
            }
            if (!race)
                return;
            foreach (PlayerInfo p in match.Players)
            {
                Lane lane = _lanes[p.Name];
                string state = StateText(p, out string kind);
                if (lane.Tags.childCount == 0 ? state != null : ((Label)lane.Tags[0]).text != state)
                {
                    lane.Tags.Clear();
                    if (state != null)
                        lane.Tags.Add(Tag(state, kind));
                }
                lane.Score.text = p.Score.ToString();
                lane.Track.EnableInClassList("is-away", !p.Connected);
                lane.Robot.style.left = Length.Percent(100f * Mathf.Clamp01((float)p.Score / target));
            }
        }

        private string StateText(PlayerInfo p, out string kind)
        {
            // Between boards the last round's lead and votes are over.
            bool playing = _game.Match.Stage == MatchStage.Solving || _game.Match.Stage == MatchStage.RoundOver;
            kind = !p.Connected ? "tag--away" : p.Leading ? "tag--lead" : "tag--done";
            int moves = _game.Match.BestMoves;
            return !p.Connected ? "reconnecting..." : !playing ? null : p.Leading ? moves == 1 ? "1 move" : moves > 0 ? $"{moves} moves" : "leading" : p.Done ? "done" : null;
        }

        private VisualElement AddLane(string name, int target)
        {
            var lane = new Lane { Tags = new VisualElement(), Track = new VisualElement(), Robot = PlayerPawn(name, 36f, look: 1f), Score = new Label() };
            var box = new VisualElement();
            var head = new VisualElement();
            head.AddToClassList("lane-head");
            var label = new Label(name == _game.Match.MyName ? $"{name} (you)" : name);
            label.AddToClassList("player-name");
            lane.Score.AddToClassList("lane-score");
            head.Add(label);
            head.Add(lane.Tags);
            head.Add(lane.Score);
            box.Add(head);

            lane.Track.AddToClassList("lane");
            var run = new VisualElement();
            run.AddToClassList("lane-run");
            lane.Track.Add(run);
            for (int i = 1; i < target && target <= 10; i++)
            {
                var tick = new VisualElement();
                tick.AddToClassList("lane-tick");
                tick.style.left = Length.Percent(100f * i / target);
                run.Add(tick);
            }
            var star = new VisualElement();
            star.AddToClassList("lane-star");
            star.generateVisualContent += DrawLaneStar;
            run.Add(star);
            run.Add(lane.Robot);
            box.Add(lane.Track);
            _lanes[name] = lane;
            return box;
        }

        private VisualElement PointsRow(PlayerInfo p, int target)
        {
            VisualElement row = PlayerRow(p.Name);
            string state = StateText(p, out string kind);
            if (state != null)
                row.Add(Tag(state, kind));
            if (target > 5)
            {
                var score = new Label(p.Score.ToString());
                score.AddToClassList("player-score");
                row.Add(score);
                return row;
            }
            var points = new VisualElement();
            points.AddToClassList("points");
            for (int i = 0; i < target; i++)
            {
                var point = new VisualElement();
                point.AddToClassList("point");
                if (i < p.Score)
                    point.style.backgroundColor = SeatColor(p.Name);
                points.Add(point);
            }
            row.Add(points);
            return row;
        }
    }
}
