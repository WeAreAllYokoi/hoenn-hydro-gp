# Licence and credits

The race mod (its code, `mod.json` and the course builder) is licensed under the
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

The race, its steering and its bounce off walls come from **Infinite Turbo Boat** by
**Stephan van den Heuvel and Casey Banner**, made at Global Game Jam 2015 and released under CC BY-NC-SA 3.0 under the jam's rules.

- `BoatRace.cs` ports the game's `example.c`, `math.h` and `lut.c` to C#, with its sine and cosine tables copied as they are.
- Changes from the original:
  - The track is the sea of Emerald's own map from Mossdeep City to Ever Grande City, at half size and built in 3D, so the
    original's Mode 7 floor and sky are gone.
  - Racers pass rings in order to a finish at Ever Grande City's waterfall, instead of laps against the clock.
  - The racer is the player's own character on their water ride instead of the boat.
  - Up to 16 racers share a race, which a game server runs, with items to throw and dives.
  - The water holds the boat sideways, a stick steers as far as it is tilted, and a wall throws the boat back harder.
  - A slow boat turns faster, the top speed grows the longer the engine runs, a brake stops the boat or drifts it, a drift
    charges a boost, boosts are earned from the rings, and hits slow the boat or spin it out.
  - The original's L and R camera keys and its engine sounds are left out.

## The game's own art

The mod ships no art from Pokémon Emerald. The 3D course and the race's letters, windows and Poké
Balls are made from a player's own game when they join a server, and `RacerPicture.cs` reads each player's character from theirs.
