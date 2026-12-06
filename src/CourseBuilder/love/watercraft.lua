-- Boats and ships on the course's sea (Kenney's Watercraft Kit, third_party/kenney-watercraft-kit), placed by hand:
-- map id -> {{model, x, z, height, degrees}, ...}, x and z in that map's units (16 a block), height in art pixels. Each
-- stands at sea level. A ship out past the maps belongs to the nearest map, at a place outside its own edges.
local W = 'scenery/watercraft/'
return {
  MAP_ROUTE125 = {{W .. 'ship-ocean-liner.glb', 968, -472, 150, 100}},
  MAP_EVER_GRANDE_CITY = {{W .. 'ship-ocean-liner-small.glb', 1128, 808, 120, 10}},
  MAP_MOSSDEEP_CITY = {
    {W .. 'boat-row-small.glb', 360, 552, 8, 30},
    {W .. 'boat-row-large.glb', 392, 544, 9, 70},
  },
  MAP_ROUTE127 = {{W .. 'boat-fan.glb', 530, 150, 10, 250}},
}
