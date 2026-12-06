# Hoenn Hydro GP

A boat race across Hoenn's sea for Pokémon Emerald Expansion's MMO servers, from Mossdeep City's south shore to Pacifidlog Town
through Routes 127 to 131. The race itself is Infinite Turbo Boat's, ported to C#. Today the mod races on a flat floor drawn from
Emerald's map. The course is also built in 3D by the Emerald voxel mod's builder and dressed with free scenery models; so far
that course is seen only in the viewer's test drive.

Players don't prepare anything. The first time they join a server that runs the race, the mod builds the course on their PC from
their own game and keeps it. That step isn't written yet: for now the course is built by hand during development, as below.

## What's here

- `src/HoennHydroGp/`: the race mod (the Infinite Turbo Boat port, the racer, the heads-up display).
- `src/CourseBuilder/`: builds the course. C# writes the race's maps and tile pictures from the game's data, LÖVE 11.5 runs the voxel
  mod's builder on them (`love/`), and the result is one mesh file per layer and map, plus where the scenery stands.
- `viewer/`: a Godot 4 viewer for the built course, with a test drive of the race. Its walls are the 3D course's, so it opens
  shallow water and low sea rocks that the in-game race treats as walls.
- `third_party/`: the voxel mod and the scenery models, each with its own licence.

## Building the course (development)

The builder reads the map data from a pokeemerald-expansion checkout and needs LÖVE 11.5's `lovec.exe`. First make the
cache of tile pictures it reads (Python with Pillow):

```text
python src/CourseBuilder/export_tiles.py <pokeemerald-expansion> <cache folder>
```

Then build the course:

```text
dotnet run --project src/CourseBuilder -- <pokeemerald-expansion> <cache folder> third_party/voxel-mod src/CourseBuilder/course-maps.json <output folder> <lovec.exe> [map ids]
```

`src/CourseBuilder/course-maps.json` places each map of the course, in blocks; with no map ids, all of them are built.

## Test drive

```text
COURSE_RACE=drive godot --path viewer -- <output folder> src/CourseBuilder/course-maps.json <pictures folder> none
```

Arrow keys steer, Z or Up is the engine, and Enter starts again.

The racer is drawn from `racer.png` in the output folder: the player's character on their water ride, as the in-game
race builds it from their game. Run the in-game race once with `WATER_RACE_TEST` set, then
`python viewer/racer_from_log.py <host log> <output folder>` writes it from the log. Without it the racer is a block.

## Credits

The race is **Infinite Turbo Boat** by Stephan van den Heuvel and Casey Banner (Global Game Jam 2015). The 3D course comes from the
Emerald voxel mod by Petya Bouianov. Trees, flowers and grass are from Quaternius's Stylized Nature MegaKit; rocks, bushes,
mushrooms and logs are from Avramania's Nature & Terrain pack; the boats and ships are from Kenney's Watercraft Kit.
Licences are in `LICENSE.md`.
