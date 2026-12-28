# Rocade

A puzzle game about sliding robots, played alone or live against friends.

**[Play it at playrocade.com](https://playrocade.com)** · free, in the browser, on computers and phones, no account needed

![The daily puzzle solved in 7 moves, the fewest possible: the red robot moves so the green one can stop on its target, and the board lights up](docs/solve.gif)

A robot slides until a wall or another robot stops it. Get the right one to its target in as few moves as
you can. Rocade is a Unity game in the browser with its own .NET server, live on AWS.

## What's in it

**Live matches.** Everyone gets the same board. The first solution starts a countdown, and a shorter one takes
the lead. Below, a computer and a phone in the same match:

![A match seen from both sides: Ella leads with 7 moves on a computer, then Leo finds 6 on a phone and wins the round](docs/match.gif)

**Ranks.** Rated puzzles climb from Novice to Grandmaster, and every rank up has its own animation and tune:

![A solve that reaches Master: the badge turns over, gets its crown, and stars fly](docs/rank-up.gif)

**Something new every day.** A daily puzzle and a mini one, the same for everyone, with streaks, leaderboards and
every past day to replay.

<p align="center"><img src="docs/phone.png" width="760" alt="Rocade on a phone: the home page, the mini daily and the puzzle ranks"></p>

<sub>Recorded in the real game with scripted demo players. The game has sound, the recordings don't.</sub>

## The interesting parts

- **A solver that proves the shortest solution**, typically in under a millisecond (99% of 2,000 random boards
  within about 40 ms). A round can end the moment someone finds it, and every board can be replayed perfectly.
- **A server that never trusts the client.** It deals the boards, keeps the clocks and checks every solution.
  Dropped players keep their seat and score.
- **One set of rules, two runtimes.** The rules and the solver are plain C#, compiled into both the server
  and the Unity client, so the two can't disagree.
- **Load tested** with 400 simulated players in 100 matches: round results reached everyone in about 0.3
  seconds, with the server held to two cores of a desktop PC and using 115 MB of memory.
- **600+ automated tests**, run on every push: rules, solver, matches on a fake clock, accounts and client state.
- **Everything drawn and played in code.** The board, robots, effects, sounds and tunes are generated while the
  game runs, with no image or audio files for them.

## How it fits together

```mermaid
flowchart TB
    subgraph Browser
        Client["Unity client<br/>(WebAssembly)"]
    end
    subgraph AWS["AWS EC2, Docker"]
        Caddy["Caddy<br/>(HTTPS, website)"] --> Server["ASP.NET Core<br/>SignalR server"]
        Server --> DB[("PostgreSQL")]
    end
    Client <-->|"WebSocket"| Caddy
    Shared["SharedLogic<br/>(rules, solver, messages)"] -.->|"compiled into"| Client
    Shared -.->|"compiled into"| Server
```

| Folder | What it is |
|---|---|
| `SharedLogic/` | Rules, board generator, solver and message formats, in plain C# |
| `BackendServer/` | ASP.NET Core server: matches, daily puzzles, ratings, accounts, reminders |
| `UnityClient/` | Unity 6 client, built for the browser with WebGL |
| `*.Tests/` | xUnit tests for the rules, the server and the client's state |
| `deploy/`, `.github/` | Docker Compose, Caddy, database backups, tests and deploys with GitHub Actions |

<details>
<summary><b>More detail</b></summary>

- **Solver.** Iterative-deepening A* with an admissible lower bound per cell and a transposition table that
  treats interchangeable robots as one state.
- **Finding hard boards.** Only about 1 in 350 random boards needs 14 or more moves. The search nudges robots and
  keeps changes that don't make the puzzle shorter, which is several times faster than dealing new boards.
- **Ratings.** Players and boards both have one. A board's comes from its shortest length, how many robots it
  needs and how many shortest solutions it has. The client isn't told the length or the rating before the result,
  so neither can be used as a hint.
- **Browser networking.** Unity's browser builds have no sockets or threads, so the client talks to SignalR's
  JavaScript client through a small bridge, and board searches are spread over frames.
- **Accounts are optional.** Guests keep their progress in the browser. Signing in with Google or an email address
  brings it to other devices.
- **Reminders.** Opt-in, by email or web push. The push encryption is written from the RFCs (8291 and 8292).
- **Releases.** Each website build goes into its own folder named by its content, so a browser never mixes
  files from two versions.

</details>

## Running it locally

Needs the .NET 9 SDK, and Unity 6 (6000.6.5f1) for the client.

```
dotnet test RicochetGame.sln
dotnet run --project BackendServer --launch-profile http
```

To play against the local server in a browser, build the client once with `Tools/build-web.sh` (Unity
closed), then run `Tools/dev-session.sh`. It starts the server, serves the build and prints the address to open
(`http://localhost:8080/?server=http://localhost:5022&lobby=DEV`). Open it in two tabs to play against yourself.

In the Unity Editor, open `Assets/Scenes/Scratchpad.unity` and press Play. The Editor uses the cloud server
unless it's started with `-server http://localhost:5022`.

## License

Copyright (c) 2026 Thomas Liu. All rights reserved.

The source is published so people can read it. No license is granted to copy, modify, distribute or
sell this code or the game, in whole or in part. Third-party components keep their own licenses; see
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Inspired by the board game *Ricochet Robots*. This project isn't affiliated with or endorsed by its
designer or publishers, and uses its own board layouts.
