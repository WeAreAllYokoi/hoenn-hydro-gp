# Hoenn Hydro GP

A boat race across Hoenn's sea for Pokémon Emerald Expansion's MMO servers, from south of Mossdeep City to the waterfall at
Ever Grande City. The race itself is Infinite Turbo Boat's, ported to C#, and a game server runs it. The course is built in 3D by
the Emerald voxel mod's builder and dressed with free scenery models, and the game window draws it with every racer's own character.

Players don't prepare anything. The first time they join a server that runs the race, the launcher downloads the mod and has it
build the course on their PC, from their own game, before the game opens. The mod keeps the course and builds it again only for
another build of the game or another version of the mod.

## What it shows

This is a prototype for romhackers to learn from: a mini-game of your own, run by a game server, with a 3D view made from the
player's own game. Start with `src/HoennHydroGp/WaterRaceMod.cs`, which is short. From there:

- **Gather players for a round.** `RaceMode.cs` adds RACE to the Start menu as a [mini-game](https://github.com/WeAreAllYokoi/eesdk/blob/main/wiki/Mini-games.md)
  of the SDK, which signs players up, calls them once enough are waiting and holds their games still while they race.
- **Run one game for everyone.** `SharedRace.cs` runs the whole race and knows nothing of the server or the running game, so it
  can be tested alone. `RaceGame.cs` connects it to the server.
- **Do long work before the game opens.** `CoursePreparation.cs` builds the course while the launcher sets up the server's mods.
- **Draw the mini-game in 3D.** `View/RaceScene.cs` is what a player's game window draws, and `RaceWire.cs` is what the server tells
  it. `BoatPrediction.cs` moves the player's own boat before the server answers.
- **Bring a guide with your mod.** ADMG-101 shows the pages in a mod's `wiki` folder in the game's menu, so `wiki/Home.md` reaches
  players along with the race.
- **Run a second mini-game beside the first.** The battle royale (`RoyaleMode.cs`, `RoyaleGame.cs`, `View/RoyaleScene.cs`) shares the race's
  course, boats, items, loading and sign-up.
- **Read maps and tilesets out of the game.** `src/CourseBuilder/GameData.cs` gets them through the SDK.

It's made for our numbered builds of Emerald Expansion, from build 48 on. It also loads on a hack built from Emerald
Expansion if the hack's ROM [describes its own
build](https://github.com/ADMG-101/romhacking-guide/blob/main/src/hacks/get-your-hack-ready.md#3-describe-the-build)
and the hack still has what the mod uses.

The mod is [CC BY-NC-SA 3.0](LICENSE.md), as the game it's ported from is: credit its authors, don't use it commercially, and
share what you build from it under the same licence. The folders in `third_party/` keep their own.

## What's here

- `src/HoennHydroGp/`: the race mod (the Infinite Turbo Boat port, the race and the battle royale a server runs, the view a
  player's game window draws (`View/`), and the setup that builds the course).
- `src/CourseBuilder/`: the part of the mod that builds the course. C# writes the race's maps and tile pictures from the player's
  game, LÖVE 11.5 runs the voxel mod's builder on them (`love/`), and the result is one mesh file per layer and map, plus where the
  scenery stands.
- `viewer/`: a Godot 4 viewer for the built course, and test drives of the race and the battle royale.
- `tests/HoennHydroGp.Tests/`: tests of the race's rules, which need no game.
- `third_party/`: the voxel mod and the scenery models, each with its own licence, and the licences LÖVE's own file leaves out.

## Building the mod

The mod builds against three packages, `ADMG101.ModApi`, `ADMG101.ModApi.Godot` and `EmeraldExpansion.Sdk`, from the ADMG-101
organization's GitHub Packages, and against `GodotSharp` from nuget.org. Set `ADMG_PACKAGES_USER` to a GitHub user name that can read them and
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

Players sign up with RACE or ROYALE in the Start menu, which only a game server's players have, and keep playing until enough are waiting.
While they play, their game stands still where they were, and says the round is about to begin until it has loaded.

The server runs the race: the boats, the walls, the items, the clock and the places. A player's PC sends only the buttons held.
One racer's game runs the race inside its own frames, and another takes over if that one leaves, stops or runs slowly. A
player's own boat moves on their PC at once, by the same rules, and is set right by the server's answers. Racers start in two
columns, in the order of the last race's results. After 3, 2, 1 they pass the rings in order; the race ends when everyone still
in it has finished, or after four minutes. Leaving takes a racer out, and one whose connection drops can come back.

The battle royale runs the same way. The riders wait in the middle of the circle, and the last one left wins. One who is out watches another
rider, or leaves and keeps their place; one who leaves while still in gets none.

A server builds the course each time it starts, as a player's PC does at setup, and keeps only its walls. That adds several
seconds to the start. If it fails, the server's log says why and the Start menu has neither RACE nor ROYALE.

The server's owner sets these in `settings/water-race.ini`, which the server writes when it first runs with the mod:

| Setting | Default | What it does |
|---|---|---|
| Races | On | Whether players can sign up for races. |
| Fewest racers | 2 | A race can start with this many, from 2 to 16. If it is more than Most racers, it counts for both. |
| Most racers | 8 | A race starts at once when this many are waiting, up to 16. |
| Wait for more | 60 | How many seconds a race waits for more, counted from when the fewest are waiting. |
| Time to be free | 10 | How many seconds a race waits for a player who is in a battle or a menu. Then it starts without them, if enough others are ready, and they wait for the next. |

The battle royale, ROYALE in the Start menu, is off until the owner turns it on in the same file. It uses Wait for more and Time to be
free too, and these:

| Setting | Default | What it does |
|---|---|---|
| Battle royale | Off | Whether players can sign up for battle royales. |
| Fewest riders | 16 | A battle royale can start with this many, from 2 to 50. If it is more than Most riders, it counts for both. |
| Most riders | 50 | A battle royale starts at once when this many are waiting, up to 50. |
| Points for each place | 10, 8, 6, 5, 4, 3, 2, 1 | The winner's first, up to 65,534 each. Places after the last get none, and with nothing here nobody does. |
| Tie battles | On | Whether two riders who tie for 1st can settle it with a Pokémon battle. |
| Time to answer | 15 | How many seconds the two have to choose the battle, from 5 to 60. |
| Ramps | On | Whether the sea has ramps. |
| Battle royale's length | 5 | How many minutes the circle takes to close, from 1 to 15. |
| Damage outside the circle | 100 | In percent of the usual, from 10 to 500. The usual starts at 2 health a second and ends at 25. |
| Health | 100 | What a rider starts with, from 1 to 1,000. |
| Health for an elimination | 25 | What a rider gets back for putting another out, up to 1,000, but never more than they started with. |
| Ram's damage | 15 | The health a ram takes, up to 1,000. |
| Ram's wait | 1.5 | How many seconds from one ram to the next, up to 30. |
| Poké Ball's damage | 10 | The health a thrown Poké Ball takes, up to 1,000. |
| Electrode's damage | 5 | The health a thrown Electrode takes, up to 1,000. |
| Dives held | 2 | The most dives a rider can hold, up to 5. |
| Dives, Poké Balls, Electrode and Boosts on the sea | 10, 16, 3 and 8 | How many of each can float there at once, besides thrown ones: up to 18, 24, 6 and 14. |

The server keeps each player's points and adds every round's to them. Riders who tie share the points of the places they cover, rounded
down. If two tie for 1st, both are asked whether to settle it with a battle, and one yes is enough: the winner comes 1st and the loser
2nd. The tie stands if nobody says yes in time, if one of them leaves before that, if the battle can't start or has no winner, or if one of
them has no Pokémon that can battle.

For testing, `RACE_SECONDS=<whole seconds>` in the server's environment makes races shorter than their four minutes, and
`RACE_STAND_INS=<racers>` (up to 16) fills each race up to that many with stand-ins, which drive the players' boats too.

## Test drive

```text
COURSE_RACE=drive godot --path viewer -- <output folder> src/CourseBuilder/course-maps.json <pictures folder> none
```

runs the race a server runs and the view a player sees, against seven stand-ins, with no server. `COURSE_RACE=pilot` lets a
stand-in drive. Arrow keys steer, X accelerates, C brakes, E fires a boost, S throws, A dives, V changes the camera and Enter
starts again. On a controller: the left stick or the D-pad, A, X, the right trigger, the right and left shoulder buttons, Y and
Menu, by the names on an Xbox one.

The longer the engine runs, the faster the boat gets and the wider it turns. The brake with the engine on is a drift: the boat
turns far sharper at no loss of speed, and holding one to a side for a while charges a boost, which fires as the brake is let
go.

Every three rings in a row earn a boost, up to three, shown as yellow arrows over the place; crossing a ring's line close beside it
starts the count again. The boost button uses one, or, with all three held, the turbo.

Poké Balls and dives float three across in certain rings, always the same ones, and in more rings the more racers there are. One
taken comes back in its place after four seconds, as either. A racer takes one each time through. A racer three rings or more
behind the first gets two for one. A throw goes to the nearest racer ahead in clear view, and homes in, or straight ahead if
there's no one. A hit slows the racer for half a second, and hits close together stack; the third spins them out, then they
can't be hit for a moment. A dive puts the racer under for a second: they can't be aimed at or hit, and slow a little. The rules
are `src/HoennHydroGp/RaceItems.cs`, on the items the battle royale shares (`Items.cs`), and the hits are in `BoatRace`.

`viewer/RaceDrive.cs` lists the settings: the number of stand-ins, a delay as over the internet, a race that starts at a later ring,
and pictures at set times.

The rings are `src/CourseBuilder/rings.json`, drawn with the Watercraft Kit's gates, which the setup puts with the course. Up
to the next five are drawn, fewer where the course turns back, and the next one is green; a ring counts from either side, in order, so a missed one means going back. A race
starts at the fifth. To place them along a new line, drive it with `COURSE_RECORD=<file.csv>` set, then `python
viewer/rings_from_line.py <file.csv> <output folder> src/CourseBuilder/course-maps.json src/CourseBuilder/rings.json [map.png]`
(the map needs Pillow). `src/CourseBuilder/line.csv` is the line the rings are placed from now.

Both test drives draw every racer as `racer.bin` in the output folder: a player's character, on what they surf on and diving. To
write it, run the game with the mod and `WATER_RACE_TEST` set and press L in the overworld.

## Battle royale test drive

The battle royale is the mod's second mode, on the same course: riders inside a circle that drifts from one part of
the sea to another and shrinks over five minutes, losing health outside it, until one is left. Ramps jump the land between:
a landing gives a boost, and a ramp sinks for five seconds from when it's taken, so that nobody follows. The places of the ramps are in
`src/CourseBuilder/ramps.json`. On a server, Electrode's pictures come from the players' own game. For the test drive they're made once from a
pokeemerald-expansion checkout (Python with Pillow):

```text
python viewer/royale_pictures.py <pokeemerald-expansion> <pictures folder>
ROYALE_PICTURES=<pictures folder> COURSE_RACE=royale godot --path viewer -- <output folder> src/CourseBuilder/course-maps.json <pictures folder> none
```

This runs the round a server runs and the view a player sees, with no server. A round starts with a countdown, the riders waiting in the middle of the circle facing out. Steering, the engine, the
brake and the boosts work as in the race. On a controller, by position: the bottom face button is the engine, the left one
brakes, the right one rams, a charge past top
speed that turns into the nearest rider ahead in clear view, L dives under for a moment (bumps, rams and Electrode pass
over, no one can aim at the rider, and a Poké Ball that reaches them misses), R throws a Poké Ball at a rider in clear
view ahead, which homes in, the top face button throws Electrode, which flies a short way and then floats as a trap, and
the right trigger fires a boost. On the keyboard: X is the engine, C brakes, Z rams, A dives,
S throws a Poké Ball, V throws Electrode, and E boosts. Dives, Poké Balls, Electrode and boosts float on the sea for a short
time, then go, and come back elsewhere inside the circle. Enter or Start starts a new round, and Backspace or Select changes the
camera.

The other riders are stand-ins (`RoyalePilot`). `COURSE_RACE=royale-pilot` lets one drive the player's rider too.
`viewer/RoyaleDrive.cs` lists the settings: the riders in a round, its random seed, a faster circle, riders who start with all they can hold,
and a picture of each state the player reaches. The round's rules are in
`src/HoennHydroGp/Royale.cs`; its health, damage, timings, pickups and circle stages are in
`src/HoennHydroGp/RoyaleParts.cs` (`RoyaleSettings`).

## Credits

The race is **Infinite Turbo Boat** by Stephan van den Heuvel and Casey Banner (Global Game Jam 2015). The 3D course comes from the
Emerald voxel mod by Petya Bouianov. Trees, flowers and grass are from Quaternius's Stylized Nature MegaKit; rocks, bushes,
mushrooms and logs are from Avramania's Nature & Terrain pack; the boats, ships, rings and ramps are from Kenney's Watercraft Kit.
The setup runs the voxel mod in LÖVE. Licences are in `LICENSE.md`; LÖVE's own is in the mod's package.
