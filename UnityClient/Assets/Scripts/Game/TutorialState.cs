using System.Collections.Generic;
using SharedLogic;

namespace Ricochet.Client.Game
{
    /// <summary>
    /// The first-time tutorial: six short lessons on small 8x8 boards, one idea each, then a done screen.
    /// 1 sliding (free to roam), 2 lining up, 3 on your own with one robot, 4 a blocker (with a planned miss first), 5 on
    /// your own with a robot in the way, 6 a target for any of the four robots. On your own there are no hints until the player seems stuck: a nudge, then "Show me".
    /// Robots a lesson doesn't use stand off the board, where nothing can bump into them and the board doesn't draw them. What to say and which move to suggest come from where the robots
    /// are. Plain C#: AppUI shows it.
    /// </summary>
    public sealed class TutorialState
    {
        public const int LessonCount = 6;

        /// <summary>Where a robot the lesson doesn't use stands: off the board.</summary>
        public static readonly GridPos OffBoard = new GridPos(-100, -100);

        // On your own: a nudge, then the answer is offered, after this long or this many moves without solving it.
        private const float NudgeSeconds = 10f, ShowMeSeconds = 20f;
        private const int NudgeMoves = 2, ShowMeMoves = 3;

        private static readonly int[] Best = { 1, 2, 2, 3, 2, 1 };

        private bool _overshot;

        public bool IsActive { get; private set; }

        /// <summary>1 to <see cref="LessonCount"/>; past that, the done screen.</summary>
        public int Lesson { get; private set; }

        public bool IsDone => IsActive && Lesson > LessonCount;

        /// <summary>The lesson's board (null on the done screen).</summary>
        public RoundSetup Round { get; private set; }

        public int BestMoves => Lesson >= 1 && Lesson <= LessonCount ? Best[Lesson - 1] : 0;

        /// <summary>The move to suggest now (its stop dot pulses), or null.</summary>
        public Move? Hint { get; private set; }

        /// <summary>The robot saying the line: the one to move next, else the target robot.</summary>
        public RobotColor Speaker { get; private set; }

        /// <summary>The robots are off the lesson's path: say so, then take the move back.</summary>
        public bool WentAstray { get; private set; }

        /// <summary>Lesson 4's planned miss is on the board: Undo is the way on.</summary>
        public bool Overshooting { get; private set; }

        public bool Solved { get; private set; }

        /// <summary>A lesson without hints, solved on your own.</summary>
        public bool IsSolo => Lesson == 3 || Lesson >= 5;

        /// <summary>On your own: walking the player through the best solution.</summary>
        public bool ShowingMe { get; private set; }

        public bool CanShowMe { get; private set; }

        /// <summary>On your own and seemingly stuck: a hint in words.</summary>
        public bool Nudging { get; private set; }

        /// <summary>The suggested move is shown as a swipe, not a tap: once is enough to teach it.</summary>
        public bool HintIsSwipe => Lesson == 2 && Moves == 1;

        public int Moves { get; private set; }

        /// <summary>With two robots, the player picks the next one themselves (except for lesson 4's very first move).</summary>
        public bool AsksToPick(RobotColor selected) =>
            (ShowingMe || (Lesson == 4 && (Moves > 0 || _overshot))) && Hint is Move next && next.Robot != selected;

        /// <summary>The robot that hops to be picked, or null.</summary>
        public RobotColor? Beckoning(RobotColor selected) => AsksToPick(selected) ? Hint?.Robot
            : Lesson == 5 && Nudging && Moves == 0 && selected != RobotColor.Yellow ? RobotColor.Yellow
            : Lesson == 6 && Nudging && _wayLength == 1 && selected != Speaker ? Speaker : (RobotColor?)null;

        /// <summary>The robot to select for the player (the hint's, else the lesson's target robot).</summary>
        public RobotColor? RobotToSelect => Hint?.Robot ?? Round?.Target.Robot;

        public void Start() => Begin(1);

        public void NextLesson() => Begin(Lesson + 1);

        public void End()
        {
            IsActive = false;
            Round = null;
        }

        /// <summary>Start the board again with the best solution suggested one move at a time.</summary>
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
            Speaker = RobotColor.Green;
            WentAstray = Overshooting = Solved = CanShowMe = Nudging = false;
            Moves = 0;
            _wayFrom = null;
            if (Round != null)
                Update(Round.Robots, 0, false);
        }

        /// <summary>Works out what to say from the board; true if anything shown changed.</summary>
        /// <param name="seconds">How long the player has been on this lesson.</param>
        public bool Update(RobotPositions robots, int moves, bool solved, float seconds = 0f)
        {
            if (Round == null)
                return false;
            Move? hintBefore = Hint;
            bool astrayBefore = WentAstray, overBefore = Overshooting, solvedBefore = Solved, showBefore = CanShowMe, nudgeBefore = Nudging;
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
                        Hint = NextMove(robots);
                        break;
                    case 2:
                        if (moves == 0) Hint = new Move(RobotColor.Green, Direction.Down);
                        else if (moves == 1 && At(RobotColor.Green, 1, 2)) Hint = new Move(RobotColor.Green, Direction.Right);
                        else WentAstray = true;
                        break;
                    case 4:
                        if (moves == 0) Hint = _overshot ? new Move(RobotColor.Red, Direction.Up) : new Move(RobotColor.Green, Direction.Right);
                        else if (At(RobotColor.Green, 7, 6) && At(RobotColor.Red, 6, 2)) Overshooting = _overshot = true;
                        else if (At(RobotColor.Red, 6, 6) && At(RobotColor.Green, 0, 6)) Hint = new Move(RobotColor.Green, Direction.Right);
                        else if (At(RobotColor.Red, 6, 6) && At(RobotColor.Green, 5, 6)) Hint = new Move(RobotColor.Green, Direction.Down);
                        else WentAstray = true;
                        break;
                    default:
                        if (ShowingMe)
                            Hint = NextMove(robots);
                        break;
                }
            }
            bool alone = IsSolo && !ShowingMe;
            Nudging = alone && !solved && (seconds > NudgeSeconds || moves >= NudgeMoves);
            CanShowMe = alone && (solved ? moves > BestMoves : seconds > ShowMeSeconds || moves >= ShowMeMoves);
            if (alone && !solved)
                NextMove(robots); // for what the robots say
            // A wrong move's "oops" stays with whoever was talking.
            if (!WentAstray)
                Speaker = Hint?.Robot ?? (Lesson == 6 ? AnyRobotSpeaker(robots)
                    : Nudging && Lesson == 5 && _wayLength > 1 ? RobotColor.Yellow : RobotColor.Green);

            return !Equals(Hint, hintBefore) || WentAstray != astrayBefore || Overshooting != overBefore || Solved != solvedBefore
                || CanShowMe != showBefore || Nudging != nudgeBefore || Moves != movesBefore;
        }

        // Any robot may solve lesson 6: the one that did speaks, or the one that could when the player seems stuck.
        private RobotColor AnyRobotSpeaker(RobotPositions robots)
        {
            if (Solved)
                for (int r = 0; r < Robot.Count; r++)
                    if (robots[(RobotColor)r] == Round.Target.Position)
                        return (RobotColor)r;
            return Nudging && _wayLength == 1 && _wayFirst is Move way ? way.Robot : RobotColor.Red;
        }

        private RobotPositions? _wayFrom;
        private Move? _wayFirst;
        private int _wayLength;

        // The first move of a shortest way on from here (the lessons are small enough to just try everything). The solver
        // can't take robots that stand off the board.
        private Move? NextMove(RobotPositions from)
        {
            if (_wayFrom is RobotPositions known && known.Equals(from))
                return _wayFirst;
            _wayFrom = from;
            _wayFirst = null;
            _wayLength = 0;
            var seen = new HashSet<RobotPositions> { from };
            var frontier = new List<(RobotPositions Robots, Move? First)> { (from, null) };
            for (int length = 1; frontier.Count > 0; length++)
            {
                var next = new List<(RobotPositions, Move?)>();
                foreach ((RobotPositions robots, Move? first) in frontier)
                    for (int r = 0; r < Robot.Count; r++)
                        for (int d = 0; d < 4; d++)
                        {
                            var move = new Move((RobotColor)r, (Direction)d);
                            if (!Round.Grid.IsInBounds(robots[move.Robot]) || !GameRules.TryMove(Round.Grid, robots, move, out RobotPositions after))
                                continue;
                            if ((Round.Target.Robot ?? move.Robot) == move.Robot && after[move.Robot] == Round.Target.Position)
                            {
                                _wayLength = length;
                                return _wayFirst = first ?? move;
                            }
                            if (seen.Add(after))
                                next.Add((after, first ?? move));
                        }
                frontier = next;
            }
            return null;
        }

        /// <summary>What the <see cref="Speaker"/> says, worded for a touch screen or a mouse.</summary>
        public string Line(bool touch, RobotColor? selected = null)
        {
            if (selected is RobotColor current && AsksToPick(current))
            {
                // The first time spells out the key, like lesson 1 does for D.
                string tapMe = touch ? "Tap\u00A0me" : Lesson == 4 && Hint.Value.Robot == RobotColor.Red ? "Click me, or press\u00A0Tab" : "Click\u00A0me\u00A0(Tab)";
                return (Hint.Value.Robot == RobotColor.Green ? "My turn! " : "I can help! ") + tapMe;
            }
            if (WentAstray)
                return "Oops, let’s try that again";
            if (Overshooting)
                return touch ? "Whoosh! Too far. Tap\u00A0Undo" : "Whoosh! Too far. Click\u00A0Undo";
            string key = touch || Hint == null ? "" : "\u00A0(" + Key(Hint.Value.Direction) + ")";
            switch (Lesson)
            {
                case 1:
                    if (Solved) return "Wheee! No\u00A0brakes!";
                    if (Moves > 0) return "I slide until something stops me! " + (_wayLength == 1 ? "Now\u00A0the\u00A0triangle" : "Follow\u00A0the\u00A0dot");
                    return touch ? "I only stop at walls! Tap the triangle to slide me there" : "I only stop at walls! Click the triangle to slide me there, or press\u00A0D";
                case 2:
                    return Solved ? "Lined up and in!" : Moves == 0 ? "Not lined up yet! Send me down" + key : touch ? "Now swipe me right" : "Now right" + key;
                case 4:
                    if (Solved) return "Robots make good walls too!";
                    if (Moves == 0) return (_overshot ? "Now send me up" : "Slide me right") + key;
                    return (Hint is Move m && m.Direction == Direction.Down ? "Now down" : "Thanks, Red! Now right") + key;
                case 3:
                case 5:
                case 6:
                    string best = BestMoves == 1 ? "1\u00A0move" : BestMoves + "\u00A0moves";
                    if (Solved) return Moves <= BestMoves ? best + "! Can’t\u00A0beat\u00A0that" : $"Solved in {Moves}! Best\u00A0is\u00A0" + best;
                    if (Hint is Move hint) return "Send me " + hint.Direction.ToString().ToLowerInvariant() + key;
                    if (Lesson == 6)
                        return !Nudging ? "Rainbow means any of us! Who can get there in 1\u00A0move?"
                            : _wayLength == 1 ? "Psst, I can get there!" : "Tricky! Try\u00A0Reset";
                    if (Lesson == 5 && _wayLength == 1) return "All clear! Now me";
                    if (!Nudging) return Lesson == 3 ? "Your turn! It takes 2\u00A0moves" : "Your turn! Yellow’s in my\u00A0way";
                    if (Lesson == 3) return "Psst, line me up under the triangle first";
                    return Moves == 0 ? "Psst, move me out of the way" : "Tricky! Try Reset, then move me first";
                default:
                    return "Fewest moves wins!";
            }
        }

        private static string Key(Direction direction)
        {
            switch (direction)
            {
                case Direction.Up: return "W";
                case Direction.Left: return "A";
                case Direction.Down: return "S";
                default: return "D";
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
                    grid.AddWall(new GridPos(0, 3), Direction.Down); // there is a way back into the target's row from everywhere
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
                    target = new GridPos(4, 4);
                    grid.AddWall(target, Direction.Up);
                    grid.AddWall(target, Direction.Left);
                    grid.AddWall(new GridPos(3, 0), Direction.Right); // green going left stops under the target
                    robots = new RobotPositions(off, off, new GridPos(7, 0), off);
                    break;
                case 4:
                    target = new GridPos(5, 4);
                    grid.AddWall(target, Direction.Left);
                    grid.AddWall(target, Direction.Down);
                    grid.AddWall(new GridPos(6, 6), Direction.Up); // red going up stops beside the square above the target
                    robots = new RobotPositions(new GridPos(6, 2), off, new GridPos(0, 6), off);
                    break;
                case 6:
                    // Green and yellow each end a square short, behind the target's walls; only blue has a way in.
                    target = new GridPos(2, 5);
                    grid.AddWall(target, Direction.Left);
                    grid.AddWall(target, Direction.Up);
                    robots = new RobotPositions(new GridPos(4, 1), new GridPos(6, 5), new GridPos(0, 5), new GridPos(2, 7));
                    break;
                default:
                    // Lesson 1 again, with yellow in the way: move it up or down, then green goes in.
                    target = new GridPos(6, 3);
                    grid.AddWall(target, Direction.Right);
                    grid.AddWall(target, Direction.Up);
                    grid.AddWall(new GridPos(0, 3), Direction.Down);
                    robots = new RobotPositions(off, off, new GridPos(1, 3), new GridPos(4, 3));
                    break;
            }
            grid.AddTarget(new Target(target, lesson == 6 ? (RobotColor?)null : RobotColor.Green));
            return new RoundSetup(grid, robots, 0);
        }
    }
}
