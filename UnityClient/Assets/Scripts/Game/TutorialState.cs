using SharedLogic;

namespace Ricochet.Client.Game
{
    /// <summary>
    /// The first-time tutorial: four short lessons on small 8x8 boards, one idea each, then a done screen.
    /// 1 sliding (one move), 2 lining up (two moves), 3 a blocker (with a planned miss first), 4 on your own (a two-robot
    /// board with no hints; "Show me" after a while). Robots a lesson doesn't use stand off the board, where nothing can
    /// bump into them and the board doesn't draw them. What to say and which move to suggest come from where the robots
    /// are. Plain C#: AppUI shows it.
    /// </summary>
    public sealed class TutorialState
    {
        public const int LessonCount = 4;

        /// <summary>Where a robot the lesson doesn't use stands: off the board.</summary>
        public static readonly GridPos OffBoard = new GridPos(-100, -100);

        // Lesson 4 offers the answer after this many moves without solving it.
        private const int ShowMeAfter = 5;

        private static readonly string[] Titles = { "Sliding", "Lining up", "Blockers", "On your own" };
        private static readonly int[] Best = { 1, 2, 3, 3 };

        private bool _overshot;

        public bool IsActive { get; private set; }

        /// <summary>1 to <see cref="LessonCount"/>; past that, the done screen.</summary>
        public int Lesson { get; private set; }

        public bool IsDone => IsActive && Lesson > LessonCount;

        /// <summary>The lesson's board (null on the done screen).</summary>
        public RoundSetup Round { get; private set; }

        public int BestMoves => Lesson >= 1 && Lesson <= LessonCount ? Best[Lesson - 1] : 0;
        public string LessonTitle => Lesson >= 1 && Lesson <= LessonCount ? Titles[Lesson - 1] : "";

        /// <summary>The move to suggest now (its stop dot pulses), or null.</summary>
        public Move? Hint { get; private set; }

        /// <summary>The robots are off the lesson's path: say so, then take the move back.</summary>
        public bool WentAstray { get; private set; }

        /// <summary>Lesson 3's planned miss is on the board: Undo is the way on.</summary>
        public bool Overshooting { get; private set; }

        public bool Solved { get; private set; }

        /// <summary>Lesson 4: walking the player through the best solution.</summary>
        public bool ShowingMe { get; private set; }

        public bool CanShowMe { get; private set; }

        public int Moves { get; private set; }

        /// <summary>Lesson 3 uses two robots: from its second move on, the player picks the next one themselves.</summary>
        public bool AsksToPick(RobotColor selected) =>
            Lesson == 3 && (Moves > 0 || _overshot) && Hint is Move next && next.Robot != selected;

        /// <summary>The robot to select for the player (the hint's, else the lesson's target robot).</summary>
        public RobotColor? RobotToSelect => Hint?.Robot ?? Round?.Target.Robot;

        public void Start() => Begin(1);

        public void NextLesson() => Begin(Lesson + 1);

        public void End()
        {
            IsActive = false;
            Round = null;
        }

        /// <summary>Lesson 4: start the board again with the best solution suggested one move at a time.</summary>
        public void ShowMe()
        {
            ShowingMe = true;
        }

        private void Begin(int lesson)
        {
            IsActive = true;
            Lesson = lesson;
            Round = lesson <= LessonCount ? Board(lesson) : null;
            _overshot = false;
            ShowingMe = false;
            Hint = null;
            WentAstray = Overshooting = Solved = CanShowMe = false;
            Moves = 0;
            if (Round != null)
                Update(Round.Robots, 0, false);
        }

        /// <summary>Works out what to say from the board; true if anything shown changed.</summary>
        public bool Update(RobotPositions robots, int moves, bool solved)
        {
            if (Round == null)
                return false;
            Move? hintBefore = Hint;
            bool astrayBefore = WentAstray, overBefore = Overshooting, solvedBefore = Solved, showBefore = CanShowMe;
            int movesBefore = Moves;

            Moves = moves;
            Solved = solved;
            Hint = null;
            WentAstray = Overshooting = false;
            bool At(RobotColor robot, int x, int y) => robots[robot] == new GridPos(x, y);

            if (!solved)
            {
                switch (Lesson)
                {
                    case 1:
                        if (moves == 0) Hint = new Move(RobotColor.Green, Direction.Right);
                        else WentAstray = true;
                        break;
                    case 2:
                        if (moves == 0) Hint = new Move(RobotColor.Green, Direction.Down);
                        else if (moves == 1 && At(RobotColor.Green, 1, 2)) Hint = new Move(RobotColor.Green, Direction.Right);
                        else WentAstray = true;
                        break;
                    case 3:
                        if (moves == 0) Hint = _overshot ? new Move(RobotColor.Red, Direction.Up) : new Move(RobotColor.Green, Direction.Right);
                        else if (At(RobotColor.Green, 7, 6) && At(RobotColor.Red, 6, 2)) Overshooting = _overshot = true;
                        else if (At(RobotColor.Red, 6, 6) && At(RobotColor.Green, 0, 6)) Hint = new Move(RobotColor.Green, Direction.Right);
                        else if (At(RobotColor.Red, 6, 6) && At(RobotColor.Green, 5, 6)) Hint = new Move(RobotColor.Green, Direction.Down);
                        else WentAstray = true;
                        break;
                    default:
                        if (ShowingMe)
                        {
                            if (moves == 0) Hint = new Move(RobotColor.Yellow, Direction.Left);
                            else if (moves == 1 && At(RobotColor.Yellow, 0, 0)) Hint = new Move(RobotColor.Green, Direction.Down);
                            else if (moves == 2 && At(RobotColor.Green, 0, 1)) Hint = new Move(RobotColor.Green, Direction.Right);
                        }
                        break;
                }
            }
            CanShowMe = Lesson == LessonCount && !ShowingMe && (solved ? moves > BestMoves : moves >= ShowMeAfter);

            return !Equals(Hint, hintBefore) || WentAstray != astrayBefore || Overshooting != overBefore || Solved != solvedBefore
                || CanShowMe != showBefore || Moves != movesBefore;
        }

        /// <summary>"Lesson 3 of 4 · Blockers".</summary>
        public string Kicker => IsDone ? "" : $"Lesson {Lesson} of {LessonCount} · {LessonTitle}";

        /// <summary>The one line for the player, worded for a touch screen or a mouse.</summary>
        public string Line(bool touch, RobotColor? selected = null)
        {
            if (selected is RobotColor current && AsksToPick(current))
                return $"Now {(touch ? "tap" : "click")} {Hint.Value.Robot.ToString().ToLowerInvariant()}.";
            if (WentAstray)
                return "Not that way.";
            if (Overshooting)
                return touch ? "Nothing stopped it. Tap\u00A0Undo." : "Nothing stopped it. Click\u00A0Undo.";
            switch (Lesson)
            {
                case 1:
                    return Solved ? "It slides until something stops it." : (touch ? "Tap the dot to slide green." : "Click the dot to slide green.");
                case 2:
                    return Solved ? "Line it up, then slide in." : Moves == 0 ? "Move green down." : "Now right.";
                case 3:
                    if (Solved) return "Red was the wall.";
                    if (Moves == 0) return _overshot ? "Move red up first." : "Slide green right.";
                    return Hint is Move m && m.Direction == Direction.Down ? "Now down." : "Now green right.";
                case 4:
                    if (Solved) return Moves <= BestMoves ? "Three moves. That’s the best." : $"Solved in {Moves}. Best is {BestMoves} moves.";
                    if (Hint is Move hint)
                        return hint.Robot == RobotColor.Yellow ? "Yellow left first." : hint.Direction == Direction.Down ? "Now green down." : "Now right.";
                    return $"Your turn. Best is {BestMoves} moves.";
                default:
                    return "Fewest moves wins.";
            }
        }

        /// <summary>
        /// A lesson's board, (0,0) bottom-left. Each target sits in its usual L of two walls; other walls are edge stubs.
        /// </summary>
        public static RoundSetup Board(int lesson)
        {
            var grid = new GridState(8, 8);
            GridPos off = OffBoard;
            RobotPositions robots; // red, blue, green, yellow
            GridPos target;
            switch (lesson)
            {
                case 1:
                    target = new GridPos(6, 3);
                    grid.AddWall(target, Direction.Right);
                    grid.AddWall(target, Direction.Up);
                    robots = new RobotPositions(off, off, new GridPos(1, 3), off);
                    break;
                case 2:
                    target = new GridPos(5, 2);
                    grid.AddWall(target, Direction.Right);
                    grid.AddWall(target, Direction.Down);
                    grid.AddWall(new GridPos(1, 2), Direction.Down); // green going down stops in the target's row
                    robots = new RobotPositions(off, off, new GridPos(1, 6), off);
                    break;
                case 3:
                    target = new GridPos(5, 4);
                    grid.AddWall(target, Direction.Left);
                    grid.AddWall(target, Direction.Down);
                    grid.AddWall(new GridPos(6, 6), Direction.Up); // red going up stops beside the square above the target
                    robots = new RobotPositions(new GridPos(6, 2), off, new GridPos(0, 6), off);
                    break;
                default:
                    // Best: yellow left, green down (yellow is the floor), green right. Green alone needs 6.
                    target = new GridPos(4, 1);
                    grid.AddWall(target, Direction.Up);
                    grid.AddWall(target, Direction.Right);
                    grid.AddWall(new GridPos(7, 3), Direction.Down);
                    grid.AddWall(new GridPos(7, 1), Direction.Down);
                    robots = new RobotPositions(off, off, new GridPos(0, 2), new GridPos(3, 0));
                    break;
            }
            grid.AddTarget(new Target(target, RobotColor.Green));
            return new RoundSetup(grid, robots, 0);
        }
    }
}
