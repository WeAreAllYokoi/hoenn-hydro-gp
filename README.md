# Hoenn Hydro GP

A boat race across Hoenn's sea for Pokémon Emerald Expansion's MMO servers, from Mossdeep City's south shore to the waterfall at
Ever Grande City. The race itself is Infinite Turbo Boat's, ported to C#, and a game server runs it. The course is built in 3D by
the Emerald voxel mod's builder and dressed with free scenery models. So far it's seen only in the viewer's test drive: players on
a server race, but don't see the race yet.

Players don't prepare anything. The first time they join a server that runs the race, the launcher downloads the mod and has it
build the course on their PC, from their own game, before the game opens. The mod keeps the course and builds it again only for
another build of the game or another version of the mod.

## What it shows

This is a prototype for romhackers to learn from: a mini-game of your own, run by a game server, with a 3D view made from the
player's own game. Start with `src/HoennHydroGp/WaterRaceMod.cs`, which is short. From there:

- **Gather players for a round.** `RaceSignUps.cs` adds RACE to the [Start menu](https://github.com/WeAreAllYokoi/eesdk/blob/main/wiki/Start-menu.md)
  and lets the server call players once enough are waiting.
- **Run one game for everyone.** `SharedRace.cs` runs the whole race and knows nothing of the server or the running game, so it
  can be tested alone. `RaceRound.cs` connects it to the server.
- **Do long work before the game opens.** `CoursePreparation.cs` builds the course while the launcher sets up the server's mods.
- **Read maps and tilesets out of the game.** `src/CourseBuilder/GameData.cs` gets them through the SDK.

It runs on our numbered builds of Emerald Expansion, build 47 now, and not on a hack you build yourself, which
[needs its own SDK](https://github.com/WeAreAllYokoi/pokeemerald-expansion#an-sdk-for-your-own-hack).
ADMG-101 and the packages it builds against aren't public yet, so for now you can read the code but not build or
run it.

### Not there yet

- Players on a server race, but don't see the race. Only the viewer's test drive shows it.
- The battle royale runs only in the viewer, against stand-ins.

The mod is [CC BY-NC-SA 3.0](LICENSE.md), as the game it's ported from is: credit its authors, don't use it commercially, and
share what you build from it under the same licence. The folders in `third_party/` keep their own.

## What's here

- `src/HoennHydroGp/`: the race mod (the Infinite Turbo Boat port, the race a server runs, its sign-ups, and the setup that
  builds the course).
- `src/CourseBuilder/`: the part of the mod that builds the course. C# writes the race's maps and tile pictures from the player's
  game, LÖVE 11.5 runs the voxel mod's builder on them (`love/`), and the result is one mesh file per layer and map, plus where the
  scenery stands.
- `viewer/`: a Godot 4 viewer for the built course, with a test drive of the race. Its walls are the 3D course's, as a
  server's are.
- `tests/HoennHydroGp.Tests/`: tests of the race's rules, which need no game.
- `third_party/`: the voxel mod and the scenery models, each with its own licence, and the licences LÖVE's own file leaves out.

## Building the mod

The mod builds against two packages, `ADMG101.ModApi` and `EmeraldExpansion.Sdk`, from the ADMG-101 organization's GitHub
Packages, which is private until release. Set `ADMG_PACKAGES_USER` to a GitHub user name that can read them and
`ADMG_PACKAGES_TOKEN` to a personal access token (classic) of theirs with the `read:packages` scope. Then

```text
dotnet build src/HoennHydroGp -c Release
```

makes the mod's package, `src/HoennHydroGp/bin/Release/net10.0/package/water-race.zip`. It holds everything the setup needs, so a
player installs nothing else: the builder, the voxel mod, the scenery's models and LÖVE for Windows and for Linux, which the
first build downloads from its GitHub release and checks. Both are for 64-bit Intel and AMD processors, and the Linux one
needs glibc 2.29 or later.

The tests race on open sea, because the course's walls come from the game. `COURSE_WALLS=<output folder>/water.bin` (see below)
races the stand-ins on the real course:

```text
dotnet test tests/HoennHydroGp.Tests
```

## Building the course (development)

The setup also runs without the launcher. With the mod installed and turned on, ADMG-101's host runs it from a launch document,
opening no window:

```text
ADMG101.NativeHost --launch <launch document> --prepare-views
```

It does nothing when the course is already built for the same game and mod version. After changing the builder, delete
`mod_cache/water-race/prepared.json` from the document's user data folder first.

The course is then in `mod_cache/water-race/course` of the document's user data folder: that's the `<output folder>` below.
`src/CourseBuilder/course-maps.json` places each of its maps, in blocks.

## On a game server

Players sign up with RACE in the Start menu, which only a game server's players have, and keep playing until enough are waiting.
While they race, their game stands still where they were.

The server runs the race: the boats, the walls, the items, the clock and the places. A player's PC sends only the buttons held.
One racer's game runs the race inside its own frames, and another takes over if that one leaves, stops or runs slowly. Racers start in
two columns, in the order of the last race's results. After 3, 2, 1 they pass the rings in order; the race ends when everyone
still in it has finished, or after four minutes. Leaving takes a racer out, and one whose connection drops can come back.

A server builds the course each time it starts, as a player's PC does at setup, and keeps only its walls. That adds several
seconds to the start. If it fails, the server's log says why and the Start menu has no RACE.

The server's owner sets these in `settings/water-race.ini`, which the server writes when it first runs with the mod:

| Setting | Default | What it does |
|---|---|---|
| Fewest racers | 2 | A race can start with this many, from 2 to 16. If it is more than Most racers, it counts for both. |
| Most racers | 8 | A race starts at once when this many are waiting, up to 16. |
| Wait for more | 60 | How many seconds a race waits for more, counted from when the fewest are waiting. |
| Time to be free | 10 | How many seconds a race waits for a player who is in a battle or a menu. Then it starts without them, if enough others are ready, and they wait for the next. |

For testing, `RACE_SECONDS=<whole seconds>` in the server's environment makes races shorter than their four minutes, and
`RACE_STAND_INS=<racers>` (up to 16) fills each race up to that many with stand-ins, which drive the players' boats too.

## Test drive

```text
COURSE_RACE=drive godot --path viewer -- <output folder> src/CourseBuilder/course-maps.json <pictures folder> none
```

Arrow keys steer, Z or Up is the engine, X brakes, Space fires a boost, Enter starts again and 1 to 4 change the camera.
On a controller the left stick or the D-pad steers, A is the engine, B brakes, the right trigger fires a boost, Start
starts again and Y changes the camera. Braking while steering is a drift: it turns harder the longer it's held.

Every three rings in a row earn a boost, up to three, shown as yellow arrows over the place; crossing a ring's line
close beside it starts the count again. Three quick taps of the engine, or the boost button, use one boost, or, with all
three held, the turbo. `COURSE_BOOST_TEST=boost`, `turbo` or `button` (a boost with the boost button) makes the test
pilot fire one, for stills.

With `COURSE_PICTURES=<pictures folder>` set (the battle royale's pictures, made as below) the race has items and three
stand-in racers (`COURSE_RIVALS` sets how many). Three Poké Balls and two dives float in the middle of rings picked at
random; each moves to another ring after 20 seconds, and one taken comes back in another after 10. R throws a ball (S on
the keyboard) at the nearest racer ahead in clear view, which homes in, or straight ahead if there's no one. A hit slows
the racer for half a second, and hits close together stack; the third spins them out, then they can't be hit for a
moment. L dives (A on the keyboard): for a second the racer is under, can't be aimed at or hit, and slows a little. The
rules are `src/HoennHydroGp/RaceItems.cs`, on the items the battle royale shares (`Items.cs`), and the hits are in
`BoatRace`. `COURSE_ITEMS_TEST=pickups`, `rivals`, `throw`, `hit` or `dive` makes the test pilot show one, for stills.

The rings are `src/CourseBuilder/rings.json`, drawn with the Watercraft Kit's gates, which the setup puts with the
course. The next five are drawn, the next one green; a ring counts from either side, in order, so a missed one means
going back. To place them along a new line, drive it with `COURSE_RECORD=<file.csv>` set (each restart starts a new
file), then `python viewer/rings_from_line.py <file.csv> <output folder> src/CourseBuilder/course-maps.json
src/CourseBuilder/rings.json [map.png]` (the map needs Pillow). `src/CourseBuilder/line.csv` is the line the rings are
placed from now.

The racer is drawn from `racer.png` in the output folder: the player's character on their water ride, as the mod reads it
from their game. Run the game once with the mod and `WATER_RACE_TEST` set and press L in the overworld, then
`python viewer/racer_from_log.py <host log> <output folder>` writes it from the log. Without it the racer is a block.

## Battle royale test drive

The battle royale is the mod's second mode, on the same course: riders inside a circle that moves and shrinks over about
five minutes, losing health outside it, until one is left. It needs pictures the game will read from the player's ROM:
for the test drive they're made once from a pokeemerald-expansion checkout (Python with Pillow):

```text
python viewer/royale_pictures.py <pokeemerald-expansion> <pictures folder>
ROYALE_PICTURES=<pictures folder> COURSE_RACE=royale godot --path viewer -- <output folder> src/CourseBuilder/course-maps.json <pictures folder> none
```

A round starts with a countdown, the riders waiting in the middle of the circle facing out. Steering, the engine, the
brake and the boosts work as in the race. On a controller, by position: the left face button rams, a charge past top
speed that turns into the nearest rider ahead in clear view, L dives under for a moment (bumps, rams and Electrode pass
over, no one can aim at the rider, and a Poké Ball that reaches them misses), R throws a Poké Ball at a rider in clear
view ahead, which homes in, the top face button throws Electrode, which flies a short way and then floats as a trap, and
the right trigger fires a boost. On the keyboard: C rams, A dives, S throws a Poké Ball, D throws Electrode and Space
boosts. Every controller Windows lists is read. Dives, Poké Balls, Electrode and boosts float on the sea for a short
time, then go, and come back elsewhere inside the circle. Enter or Start starts a new round, and V or Select changes the
camera.

The other riders are stand-ins (`RoyalePilot`). `COURSE_RACE=royale-pilot` lets one drive the player's rider too.
`ROYALE_RIDERS` sets the riders in a round (16), `ROYALE_SEED` the round's random seed, `ROYALE_PACE` runs the circle
that many times faster, `ROYALE_STOCK` starts every rider holding dives, Poké Balls, Electrode and two boosts,
`ROYALE_SHOTS=<folder>` saves a picture of each state the player's rider reaches, then closes the window when the round
ends, and `ROYALE_PADLOG` prints the controllers found and each button pressed. The round's rules are in
`src/HoennHydroGp/Royale.cs`; its health, damage, timings, pickups and circle stages are in
`src/HoennHydroGp/RoyaleParts.cs` (`RoyaleSettings`).

## Credits

The race is **Infinite Turbo Boat** by Stephan van den Heuvel and Casey Banner (Global Game Jam 2015). The 3D course comes from the
Emerald voxel mod by Petya Bouianov. Trees, flowers and grass are from Quaternius's Stylized Nature MegaKit; rocks, bushes,
mushrooms and logs are from Avramania's Nature & Terrain pack; the boats, ships and rings are from Kenney's Watercraft Kit.
The setup runs the voxel mod in LÖVE. Licences are in `LICENSE.md`; LÖVE's own is in the mod's package.
