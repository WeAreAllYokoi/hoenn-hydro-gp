-- The course's scenery: third-party models (CC0, third_party/quaternius-stylized-nature-megakit and
-- third_party/avramania-nature-terrain) stood on a map's land. Every tree the voxel mod places becomes a MegaKit tree, and
-- grass, sand and high rock get flowers, grass, bushes, rocks and the like. The places come from a random generator
-- seeded by the map's id, so every player's course is the same.
-- scenery(m, cache, behaviors, ts, trees) returns {model -> {{x, y, z, height, degrees}, ...}} in the map's units (16 a
-- block), model paths relative to the course's output folder (CourseBuilder copies the models to scenery/).

local MK, AV = 'scenery/megakit/', 'scenery/avramania/mdvl_nature_'
local function list(prefix, names, ext)
  local out = {}
  for i, n in ipairs(names) do out[i] = prefix .. n .. ext end
  return out
end
-- Each kind: its models and how tall it stands (lowest, highest) in art pixels
local KINDS = {
  bigTree = {list(MK, {'CommonTree_1', 'CommonTree_2', 'CommonTree_3', 'CommonTree_4', 'CommonTree_5'}, '.gltf'), 64, 84},
  tree = {list(MK, {'CommonTree_1', 'CommonTree_2', 'CommonTree_3', 'CommonTree_4', 'Pine_1', 'Pine_2'}, '.gltf'), 60, 80},
  flower = {list(MK, {'Flower_3_Group', 'Flower_4_Group', 'Flower_3_Single'}, '.gltf'), 9, 13},
  grass = {list(MK, {'Grass_Common_Short', 'Grass_Wispy_Short', 'Clover_1', 'Fern_1'}, '.gltf'), 6, 9},
  tallGrass = {list(MK, {'Grass_Wispy_Tall', 'Plant_1'}, '.gltf'), 8, 12},
  bush = {list(AV, {'bush_01'}, '.glb'), 10, 14},
  mushroom = {list(AV, {'mushrooms_01'}, '.glb'), 5, 7},
  wood = {list(AV, {'stump_01', 'log_01'}, '.glb'), 7, 10},
  rock = {list(AV, {'rocks_01', 'boulder_01', 'rock_mossy_01'}, '.glb'), 6, 12},
  pebbles = {list(AV, {'pebbles_01'}, '.glb'), 2, 3},
}

-- What a block is, for the scenery: '~' water (and off the map), 'T' a mod tree, 'f' the mod's flowers, 'H' a building
-- or sign, and for flat ground by its tile's colour 'G' grass, 'S' sand, 'r' rock; '.' anything else.
local function classes(m, cache, ts)
  local colour = {}
  local function mean(mid)
    if colour[mid] then return colour[mid] end
    local slot = ts.midToSlot[mid]
    local r, g, b = 0, 0, 0
    if slot then
      local ox, oy = slot % ts.cols * 16, math.floor(slot / ts.cols) * 16
      for py = 0, 15 do for px = 0, 15 do
        local pr, pg, pb = ts.imageData:getPixel(ox + px, oy + py)
        r, g, b = r + pr, g + pg, b + pb
      end end
      r, g, b = r / 256, g / 256, b / 256
    end
    colour[mid] = {r, g, b}
    return colour[mid]
  end
  local HOUSE = {roof = true, wall = true, sign = true}
  local out = {}
  for y = 0, m.height - 1 do for x = 0, m.width - 1 do
    local c = cache.cells[x .. ':' .. y]
    local kind = c and c.shape and c.shape.kind
    local class = '.'
    if not c or kind == 'water' then class = '~'
    elseif kind == 'tree' then class = 'T'
    elseif kind == 'flowers' then class = 'f'
    elseif HOUSE[kind] then class = 'H'
    elseif kind == 'flat' then
      local rgb = mean(m.mid(x, y))
      local r, g, b = rgb[1], rgb[2], rgb[3]
      if g > r + 20 / 255 and g > b then class = 'G'
      elseif r > 150 / 255 and g > 140 / 255 and b < 150 / 255 then class = 'S'
      elseif r > g then class = 'r' end
    end
    out[x .. ':' .. y] = {class, c and math.max(c.base or 0, c.floorHigh or 0) or 0}
  end end
  return out
end

return function(m, cache, ts, trees, id)
  local seed = 7
  for k = 1, #id do seed = (seed * 31 + id:byte(k)) % 2147483647 end
  local rnd = love.math.newRandomGenerator(seed)
  local cells = classes(m, cache, ts)
  local out = {}
  local function put(kind, px, py, pz)
    local k = KINDS[kind]
    local model = k[1][rnd:random(#k[1])]
    out[model] = out[model] or {}
    local places = out[model]
    places[#places + 1] = {px, py, pz, k[2] + rnd:random() * (k[3] - k[2]), rnd:random() * 360}
  end
  local function at(x, y, kind, jitter)
    local c = cells[x .. ':' .. y]
    put(kind, x * 16 + 8 + (rnd:random() * 2 - 1) * jitter, c[2], y * 16 + 8 + (rnd:random() * 2 - 1) * jitter)
  end
  -- any block within r of (x, y) one of these classes (off the map counts as water)
  local function near(x, y, set, r)
    for dy = -r, r do for dx = -r, r do
      local c = cells[(x + dx) .. ':' .. (y + dy)]
      if set:find(c and c[1] or '~', 1, true) then return true end
    end end
    return false
  end
  -- The mod's trees, where it put them
  for _, p in ipairs(trees) do put('bigTree', p[1], p[2], p[3]) end
  for y = 0, m.height - 1 do for x = 0, m.width - 1 do
    local class, h = cells[x .. ':' .. y][1], cells[x .. ':' .. y][2]
    local roll = rnd:random()
    if class == 'G' then
      -- trees only inside a lawn: off its edges and two blocks clear of buildings
      if roll < .10 and not near(x, y, 'H~Sr.', 1) and not near(x, y, 'H', 2) then at(x, y, 'tree', 2)
      elseif roll < .28 then at(x, y, 'flower', 4)
      elseif roll < .55 then at(x, y, 'grass', 4)
      elseif roll < .60 then at(x, y, 'bush', 4)
      elseif roll < .62 then at(x, y, 'mushroom', 4)
      elseif roll < .63 and not near(x, y, 'H', 1) then at(x, y, 'wood', 4) end
    elseif class == 'S' then
      if roll < .08 then at(x, y, 'tallGrass', 4)
      elseif roll < .13 then at(x, y, 'rock', 4)
      elseif roll < .18 then at(x, y, 'pebbles', 4) end
    elseif class == 'r' and h >= 16 and not near(x, y, '~', 1) then
      if roll < .05 then at(x, y, 'rock', 4)
      elseif roll < .08 then at(x, y, 'bush', 4) end
    end
  end end
  return out
end
