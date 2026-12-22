# Licence and credits

The race mod (its code, `mod.json`, the files in `assets/` and the course builder) is licensed under the
[Creative Commons Attribution-NonCommercial-ShareAlike 3.0 Unported licence](https://creativecommons.org/licenses/by-nc-sa/3.0/)
([legal code](https://creativecommons.org/licenses/by-nc-sa/3.0/legalcode)).

In the mod's package, `course-kit.zip` also holds what builds the 3D course. These parts keep their own licences, each in the
part's folder there:

- `lovec/`: LÖVE 11.5 by the LÖVE Development Team, zlib, with the libraries it uses (`license.txt`, and `more-licenses.txt` for
  those LÖVE's own file doesn't list).
- `love-linux/`: the same LÖVE for Linux, as its AppImage, with the same two licence files.
- `voxel-mod/`: the Emerald voxel mod by Petya Bouianov, MIT (`LICENSE`, `THIRD_PARTY_NOTICES.md`).
- `scenery/megakit/`: models from Quaternius's Stylized Nature MegaKit, CC0 (`License_Standard.txt`).
- `scenery/avramania/`: models from Avramania's Nature & Terrain pack, CC0 (`License.txt`).
- `scenery/watercraft/`: models from Kenney's Watercraft Kit, CC0 (`License.txt`).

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
while the race runs. The 3D course is built from the player's game too, when they join a server.
