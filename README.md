# Space Invaders+

A remake of the 1978 arcade game in Unity (C#) with a second, Pac-Man-style mode in which an invader chases you through a procedurally generated maze. It also has player accounts, a points-based title store and a persistent leaderboard backed by a PHP and MySQL server.

Built in 2024 as my AQA A-Level Computer Science Non-Exam Assessment.

| Maze mode: the red squares are the invader's planned route to the player | Maze generation, carved live with depth-first search |
| --- | --- |
| ![Maze mode gameplay](docs/screenshots/maze-mode.gif) | ![Maze being generated](docs/screenshots/maze-generation.gif) |

| Invader mode | Title store | Global stats |
| --- | --- | --- |
| ![Invader mode](docs/screenshots/invader-mode.png) | ![Store](docs/screenshots/store.png) | ![Global stats](docs/screenshots/global-stats.png) |

## Features

**Invader mode** (the classic game)
- A 5 × 11 grid of invaders that speeds up as more of them are destroyed, worth 10, 20 or 30 points depending on type.
- Invaders fire from the column the player is under rather than at random, and their shots get faster as the wave thins out.
- A mystery ship crosses the screen every 30 seconds, worth 300 points.
- Bunkers take pixel-level damage from both sides' shots.

**Maze mode** (new)
- A new 9 × 9 maze is generated every game, and the player and invader spawn on random cells.
- The invader recalculates the shortest path to the player each time it reaches a new cell (and at least every 2 seconds), and gets faster as it collects pellets.
- The player has a 4-second head start, collects pellets for 10 points each, and can shoot in any of the four directions.
- Shooting the invader respawns it on a random cell. The round ends when you collect all 81 pellets or lose your single life.

**Accounts and progression**
- Registration and login, with salted, hashed passwords stored in MySQL.
- Points from both modes are saved to your account as you play.
- A store where points buy ranked titles (Staff, Officer, Lieutenant, Captain, Commander), with checks against buying a title twice or without enough points. Owning all five beats the game and unlocks a congratulations screen.
- A top-5 leaderboard, global stats (player count, highest and lowest scores) and a player stats page, all persisting across sessions.
- A home screen, pause menu, instructions, settings, and a welcome screen that greets you by your highest title.

## Tech stack

| Layer | Technology |
| --- | --- |
| Game client | Unity 2021.3 (C#) |
| Server | PHP scripts on Apache, run locally with XAMPP |
| Database | MySQL (3 tables: `users`, `titles` and the link table `userstitles`) |
| Client–server communication | HTTP POST/GET via `UnityWebRequest`, with JSON responses parsed by `JsonUtility` |

## How it works

### Maze generation: randomised depth-first search
`MazeGenerator.cs` starts with a full grid of walled cells and carves a maze using an explicit stack, an approach known as the "recursive backtracker":

1. Push a random starting cell onto the stack.
2. Look at the cell on top of the stack. If it has unvisited neighbours, pick one at random, remove the wall between them and push it.
3. If it has no unvisited neighbours, pop it and backtrack.
4. Repeat until every cell has been visited.

This produces a "perfect" maze, where there is exactly one route between any two cells. That makes it impossible to escape a chasing enemy, so the generator then knocks out 5 random interior walls to create loops. The generation runs as a coroutine, so the maze is carved on screen at the start of each game, as in the GIF above.

### Pathfinding
`Pathfinding.cs` runs a priority-queue shortest-path search from the player's cell outwards. For each cell it records the next step towards the player, then follows those steps from the invader's cell to build the route. Walls are checked between each pair of neighbours, so the invader can never cut through the maze.

The code names this method `AStar`, but its priority is the path cost so far with no distance heuristic. That makes it Dijkstra's algorithm, which on a 9 × 9 grid with equal move costs still returns the shortest path. Adding a Manhattan-distance heuristic would turn it into true A* and reduce the number of cells it explores.

### Client–server model
The Unity client never connects to the database directly. Each action (login, buying a title, updating points, fetching the leaderboard) is a request to a small PHP endpoint, which queries MySQL and returns JSON. Endpoints that take user input use prepared statements with bound parameters to protect against SQL injection (with one exception, listed under known limitations). Buying a title runs as a sequence of checks: does the user already own it, do they have enough points, then deduct the points and record the title.

### Design decisions
- **A separate server layer instead of a local save file.** A local file can't be shared between players, so a leaderboard and global stats would be impossible. A server also keeps database credentials out of the game client.
- **A link table for titles.** `userstitles` links users and titles many-to-many. One user can own several titles and one title can be owned by many users, without duplicating data.
- **Inheritance for maze projectiles.** `MazeProjectileU`, `MazeProjectileD`, `MazeProjectileL` and `MazeProjectileR` each extend `MazeProjectile` and set only their own direction, speed and spawn point. Collision handling is shared in the base class.
- **Singleton managers.** `GameManager`, `MazeManager` and `ScenesManager` expose a single static instance, so any script can report events such as an invader being killed without needing a reference wired up in the editor.

## What I learned

- **Building the maze was the hardest part.** Implementing depth-first search was hard enough, but turning it into real game objects was another challenge. My first approach treated each cell as a single object, which didn't work. Giving every cell four separate walls is what let the algorithm work, and I came to realise how important it was to keep track of each cell's neighbours.
- **This project was full of firsts.** It was my first time using Unity, PHP and a database. Seeing points and titles carry over between game sessions, saved in MySQL and passed to the game as JSON, was really satisfying.
- **I kept the look true to the original.** I tried to match the arcade game as closely as possible, which meant tracking down sprites that matched the originals.
- **One idea didn't make it in.** I originally planned a third mode in which two players each control a ship and try to shoot each other down.
- **Looking back, I'd use Git properly.** I wasn't familiar with it at the time. It would have made the project much easier to maintain and track, and the original Unity project was lost with my old laptop. The scripts in this repository survive only because they were printed in my write-up.
- **I'd also rework the pathfinding.** Adding a distance heuristic would make it true A*, and a binary heap would make the priority queue more efficient.

## Repository layout

```
Assets/
├── Scripts/            # The game's C# scripts
│   ├── Account/        # Registration, login, logout, password hashing, server calls (Web.cs)
│   ├── InvaderMode/    # Classic mode: invader grid, mystery ship, bunkers, player
│   ├── MazeMode/       # Maze generation, pathfinding, priority queue, maze player and invader
│   ├── Store/          # Title store
│   ├── Leaderboard/
│   ├── Stats/          # Global and player statistics
│   └── UI/             # Menus, pause screen, scene loading
├── Editor/             # SpaceInvadersProjectBuilder.cs: generates every scene and prefab
├── Sprites/  Fonts/  Audio/
Packages/  ProjectSettings/   # Unity 2021.3.14f1 project files
Server/                 # PHP endpoints called by the client
Database/schema.sql     # Table definitions and the store's titles
docs/design/            # Class diagram, ER diagram, flowcharts and screen designs (open at app.diagrams.net)
docs/screenshots/
prototype-2023/         # The first Unity prototype: movement and shooting only
prototype-dfs-console/  # The first maze prototype: depth-first search in a C# console app
```

## Running it

The repository root is a Unity project. The scenes, prefabs and animations are not stored as files: they are generated inside Unity by an editor script, because the original ones were lost (see "How the project was rebuilt" below).

**Game**

1. Install Unity **2021.3.14f1** from Unity Hub (any 2021.3 LTS release should work) and open this folder as a project.
2. When the project has loaded, accept the "Build now" prompt, or choose **Space Invaders > Rebuild Scenes and Prefabs** from the menu bar. This creates `Assets/Scenes`, `Assets/Prefabs` and `Assets/Animations` and adds all 17 scenes to the build settings.
3. Open `Assets/Scenes/StartScreen.unity` and press Play. The game was designed for a 16:9 view.

**Server and database** (needed for registering, logging in, points, the store and the stats screens)

1. Install [XAMPP](https://www.apachefriends.org/) and start **Apache** and **MySQL** from its control panel.
2. Open phpMyAdmin at `http://localhost/phpmyadmin`, go to the **SQL** tab and run `Database/schema.sql`. This creates the `spaceinvaders` database, its tables and the five store titles.
3. Copy the contents of `Server/` into a folder named `SpaceInvaders` inside XAMPP's `htdocs` folder. The client expects the scripts at `http://localhost/SpaceInvaders/`.
4. The PHP scripts connect with XAMPP's default local account (`root` with no password). If your MySQL setup differs, change `DB_USERNAME` and `DB_PASSWORD` at the top of each script.

Controls: arrow keys (or A and D in invader mode) to move, space bar to shoot, P to pause. In maze mode, hold an arrow key and press space to shoot in that direction.

## How the project was rebuilt

The original Unity project was lost, so everything here was reconstructed from the NEA write-up, its design documents and the testing video:

- **Scripts, PHP and SQL** are the code printed in the write-up.
- **Scenes, prefabs, UI and animations** are created by `Assets/Editor/SpaceInvadersProjectBuilder.cs`. Screen layouts, font sizes and object positions were measured from the screenshots and the testing video. Values that cannot be seen on screen (for example the ship's speed in maze mode) are estimates.
- **Sprites**: the maze ship, power pellet and trophy are the original files. The invader-mode sprites (invaders, mystery ship, player ship, bunkers and projectiles) come from the [Zigurous Space Invaders tutorial project](https://github.com/zigurous/unity-space-invaders-tutorial), which the invader mode was built from. That project is published without a licence, and its sprites are redrawn from the 1978 arcade game.
- **Fonts**: the menus use Upheaval, as the original did. The HUD digits originally used Bit5x3, which is not bundled (see `Assets/Fonts/README.txt`).
- **Sounds**: the two original sound files are in `Assets/Audio`. None of the printed scripts play them, so they are not attached to anything.

Code that was missing from, or had to differ from, the write-up:

| File | Change |
| --- | --- |
| `InvaderMode/GameOver.cs`, `Score.cs`, `Lives.cs` | New. `GameManager` looks these marker components up, but they were not printed. |
| `Account/PersistentObject.cs` | New. Keeps the `Main` object (and so the logged-in user held by `Web`) alive between scenes. |
| `UI/SceneLoader.cs` | Added `TransitionToOptionsScreen`, which `WelcomeScreen` calls and the class diagram lists. |
| `UI/UIStartMenu.cs`, `UI/ScenesManager.cs` | Added the Instructions button and an `InstructionsScreen` scene name; the class diagram lists them but the printed code did not include them. |
| `InvaderMode/GameManager.cs` | `scoreText` is public, because `Invader.cs` reads it. |
| `InvaderMode/Invader.cs`, `MazeMode/MazeGenerator.cs` | Removed an unused `using UnityEditor.Timeline.Actions;`, which stops the game from building. |
| `MazeMode/MazeGenerator.cs`, `MazeMode/MazeManager.cs` | The ship and the invader are placed exactly on their maze cell. The printed code also moved them down by one unit, which depended on how the lost scene was laid out. |
| `Server/RegisterFP4.php`, `LoginFP5.php`, `fetchsaltfromdatabase.php` | New. `Web.cs` calls these, but they were not printed (the code printed as `RegisterF.php` is a second copy of `checkAllTitlesOwnedF.php`). |
| `Server/CheckUsernameExistsF.php`, `getPlayerCountF.php` | Copies of `CheckUsernameExists.php` and `getPlayerCount.php` under the names `Web.cs` and `PlayerCountDisplay.cs` call. |

The unfinished two-player mode (`MultiplayerScreen` in `ScenesManager`) has no scene.

## Known limitations

- **Password hashing** uses a simple custom string hash (in `PasswordManager.cs`) with a per-user salt, written to show how hashing works. A real deployment should use a slow, standard algorithm such as bcrypt via PHP's `password_hash`.
- **The priority queue** is a list scanned in full on every dequeue, which is O(n). A binary heap would make it O(log n). That's fine for 81 cells but wouldn't scale to large mazes.
- `getTitlesF.php` inserts the user ID straight into its query instead of using a prepared statement like the other endpoints that take input, which leaves it open to SQL injection.
