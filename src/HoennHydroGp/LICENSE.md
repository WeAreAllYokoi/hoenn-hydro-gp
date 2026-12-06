# Licence and credits

Everything in this folder (the code, `mod.json` and the files in `assets/`) is licensed under the
[Creative Commons Attribution-NonCommercial-ShareAlike 3.0 Unported licence](https://creativecommons.org/licenses/by-nc-sa/3.0/)
([legal code](https://creativecommons.org/licenses/by-nc-sa/3.0/legalcode)), like the rest of the repository (`LICENSE.md` at its
top).

## Infinite Turbo Boat

The race, its steering, its bounce off walls and its clock, and the water and sky art come from **Infinite Turbo Boat** by
**Stephan van den Heuvel and Casey Banner**, made at Global Game Jam 2015 and released under CC BY-NC-SA 3.0 under the jam's rules.

- `BoatRace.cs` ports the game's `example.c`, `math.h` and `lut.c` to C#, with the lookup tables copied as they are.
- `assets/tiles.img` is the game's own tile art; the mod uses its water and its sky.
- Changes from the original:
  - The track is Emerald's own map from Mossdeep City to Pacifidlog Town, drawn at half size, and its walls are the map's: a
    racer can only be on water they could surf.
  - The course has a finish at Pacifidlog instead of laps.
  - The racer is the player's own character on their water ride instead of the boat.
  - The original's L and R camera keys and its engine sounds are left out, and START leaves the race.
  - The race runs as a screen inside the game instead of as a cartridge of its own.

## The game's own art

The mod ships no art from Pokémon Emerald. `CourseArt.cs` draws the course from the map around the racer, `Racer.cs` draws the
player's own character on their water ride, and `Hud.cs` draws in the game's own window and font, all read from the player's game
while the race runs.
