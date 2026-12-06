-- The course's own changes to what the voxel mod builds. The mod is made for Emerald's camera, looking north: a rock
-- tile's art holds both the top of the rock and its front face, so seen from any other way the face art lies on the
-- tops and the top art stands on the walls. The race camera turns every way, so after a map is built:
--  - a rock top showing face art gets the map's plain rock top (the most used rock tile on tops),
--  - a rock wall showing top art gets the map's rock face (the most used face tile on walls).
-- A tile counts as rock when nearly all of it is warm and it is pink to brown, not yellow; sand, grass, water and trees
-- are left alone.
local HOST = ...

local function warmDark(ts, mid)
  ts.courseRock = ts.courseRock or {}
  local v = ts.courseRock[mid]
  if v ~= nil then return v end
  v = false
  local slot = ts.midToSlot[mid]
  if slot and ts.imageData then
    local ox, oy = slot % ts.cols * 16, math.floor(slot / ts.cols) * 16
    local warm, dark, green, blue, water = 0, 0, 0, 0, 0
    for y = 0, 15 do for x = 0, 15 do
      local r, g, b = ts.imageData:getPixel(ox + x, oy + y)
      if r > b + .04 and r >= g - .02 then warm = warm + 1 end
      if .299 * r + .587 * g + .114 * b < .42 then dark = dark + 1 end
      if b > r + .15 and b > g then water = water + 1 end
      green, blue = green + g, blue + b
    end end
    -- yellow: green well above blue (sand is about .80 against .51; Emerald's rock about .65 against .60)
    v = {warm = warm / 256, dark = dark / 256, yellow = (green - blue) / 256, water = water / 256}
  end
  ts.courseRock[mid] = v
  return v
end

-- 'face' (a third or more dark: a face, or a top with a face drawn across it), 'top' (light rock) or nil (not rock)
local function rockKind(ts, mid)
  local t = warmDark(ts, mid)
  if not t or t.warm < .8 or t.yellow > .15 then return nil end
  return t.dark >= .3 and 'face' or 'top'
end

local function slotToMid(ts)
  if ts.courseSlotMid then return ts.courseSlotMid end
  local s = {}
  for mid, slot in pairs(ts.midToSlot) do if s[slot] == nil or mid < s[slot] then s[slot] = mid end end
  ts.courseSlotMid = s
  return s
end

local function retexture(mesh, ts)
  local v = mesh and mesh.v
  if not v or #v < 4 or #v % 4 ~= 0 or not ts.midToSlot then return end
  local cols, rows, toMid = ts.cols, ts.rows, slotToMid(ts)
  -- each quad: which way it faces, its tile and the tile's corner in the atlas
  local quads = {}
  for q = 0, #v / 4 - 1 do
    local a, b, c = v[q * 4 + 1], v[q * 4 + 2], v[q * 4 + 3]
    local ux, uy, uz = b[1] - a[1], b[2] - a[2], b[3] - a[3]
    local wx, wy, wz = c[1] - a[1], c[2] - a[2], c[3] - a[3]
    local nx, ny, nz = uy * wz - uz * wy, uz * wx - ux * wz, ux * wy - uy * wx
    local len = math.sqrt(nx * nx + ny * ny + nz * nz)
    if len > 1e-9 then
      local cu, cv = 0, 0
      for k = 1, 4 do cu, cv = cu + v[q * 4 + k][4] / 4, cv + v[q * 4 + k][5] / 4 end
      local tx, ty = math.floor(cu * cols), math.floor(cv * rows)
      local mid = toMid[ty * cols + tx]
      local kind = mid and rockKind(ts, mid)
      if kind then
        local up = math.abs(ny / len)
        -- a top at least half a block across both ways: a cliff the mod builds as thin steps (Mossdeep's) keeps its art
        local x0, x1, z0, z1 = math.huge, -math.huge, math.huge, -math.huge
        for k = 1, 4 do local p = v[q * 4 + k] x0, x1, z0, z1 = math.min(x0, p[1]), math.max(x1, p[1]), math.min(z0, p[3]), math.max(z1, p[3]) end
        local lid = up > .9 and x1 - x0 >= 8 and z1 - z0 >= 8
        quads[#quads + 1] = {q = q, tx = tx, ty = ty, mid = mid, kind = kind,
          side = lid and 'lid' or up < .8 and 'wall' or nil}
      end
    end
  end
  -- the map's plain top and its face: the most used of each in their right place
  if ts.courseTop == nil then
    local count = {top = {}, face = {}}
    for _, d in ipairs(quads) do
      if d.side == 'lid' and d.kind == 'top' then count.top[d.mid] = (count.top[d.mid] or 0) + 1 end
      -- the face: mostly dark (not a top with a face drawn across it) and no water drawn at its foot (as on the shore)
      local t = warmDark(ts, d.mid)
      if d.side == 'wall' and d.kind == 'face' and t.dark >= .6 and t.water == 0 then count.face[d.mid] = (count.face[d.mid] or 0) + 1 end
    end
    local function most(t) local best, n = nil, 0 for mid, k in pairs(t) do if k > n or (k == n and mid < best) then best, n = mid, k end end return best end
    ts.courseTop, ts.courseFace = most(count.top) or false, most(count.face) or false
    HOST.note(string.format('rock top %s, face %s', tostring(ts.courseTop), tostring(ts.courseFace)))
  end
  local changed = 0
  for _, d in ipairs(quads) do
    local to = (d.side == 'lid' and d.kind == 'face' and ts.courseTop) or (d.side == 'wall' and d.kind == 'top' and ts.courseFace)
    local slot = to and ts.midToSlot[to]
    if slot then
      -- the same place inside the new tile
      local nx, ny = slot % cols, math.floor(slot / cols)
      for k = 1, 4 do
        local t = v[d.q * 4 + k]
        t[4] = t[4] + (nx - d.tx) / cols
        t[5] = t[5] + (ny - d.ty) / rows
      end
      changed = changed + 1
    end
  end
  HOST.note(string.format('retextured %d of %d rock quads (%d tops, %d walls)', changed, #quads,
    (function() local n = 0 for _, d in ipairs(quads) do if d.side == 'lid' then n = n + 1 end end return n end)(),
    (function() local n = 0 for _, d in ipairs(quads) do if d.side == 'wall' then n = n + 1 end end return n end)()))
  return changed
end

HOST.retexture = retexture

-- A map's rock top and rock face for the walls closing its edges: of the rock tiles the map uses, the most used plain top
-- (little dark) and the most used face (mostly dark), neither with water drawn in it. mids: metatile id -> blocks using it.
function HOST.rockTiles(ts, mids)
  local top, tn, face, fn = nil, 0, nil, 0
  for mid, k in pairs(mids) do
    local t = ts.midToSlot[mid] and warmDark(ts, mid)
    if t and t.warm >= .8 and t.yellow <= .15 and t.water == 0 then
      if t.dark < .3 and (k > tn or (k == tn and mid < top)) then top, tn = mid, k end
      if t.dark >= .6 and (k > fn or (k == fn and mid < face)) then face, fn = mid, k end
    end
  end
  return top, face
end

-- Mossdeep's Space Center model (data/buildings) is built from the building's picture, where Emerald draws the rocket
-- and its towers above the building; the model stands them behind the building's back wall with their feet at its roof,
-- over nothing. The building is made deeper instead, so they stand on its roof: its last slice of faces (the row against
-- its back wall: the roof's last row and the ends of its side walls) is repeated back to the far side of the rocket and
-- towers, and the back wall moves there.
local function deepenSpaceCenter(m)
  local q = m.quads
  local back, far = 0, 0
  for i = 1, #q, 10 do
    local z = math.min(q[i + 5], q[i + 6])
    if q[i + 3] == 0 then back = math.min(back, z) end
    far = math.min(far, z)
  end
  if far >= back then return end
  local out, n = {}, 0
  local function put(i, dz)
    for j = 0, 9 do out[n + 1 + j] = q[i + j] end
    out[n + 6], out[n + 7] = q[i + 5] + dz, q[i + 6] + dz
    n = n + 10
  end
  for i = 1, #q, 10 do
    local f, za, zb, h0 = q[i], q[i + 5], q[i + 6], q[i + 3]
    local building = math.min(za, zb) >= back
    if building and f == 2 and za == back then
      put(i, far - back)                                    -- the back wall, moved back
    else
      put(i, 0)
      if building and math.min(za, zb) == back and f ~= 2 then
        for dz = -1, far - back, -1 do put(i, dz) end       -- the last slice, repeated
      end
    end
  end
  m.quads = out
end

-- Pacifidlog's rafts stand half a course out of the sea in the mod's height table (gen3_heightmaps); from the race camera
-- that reads as flooded, so they stand three quarters of a course (12 art pixels) instead, the huts on them too.
function HOST.fixData(name, value)
  if name == 'buildings/b064_mossdeepcity_spacecenter' and value.quads then return deepenSpaceCenter(value) end
  if name ~= 'gen3_heightmaps' or not value.EM_PACIFIDLOG_TOWN then return end
  local map = value.EM_PACIFIDLOG_TOWN
  map[3] = map[3]:gsub('%S+', function(tok)
    if tok == '0.5' then return '0.75' end
    if tok == 'o0.5' then return 'o0.75' end
  end)
end

-- The small brown sea rocks (a 2x2 cone of general tiles 0x175, 0x176, 0x17D, 0x17E) stand up as rocks only on the maps
-- the mod lists in Gen3Reef (Routes 104-106); elsewhere they lie flat on the water. Every course map gets them, and only
-- those four tiles, so the long ridges keep the shape the mod gives them here.
local CONES = {[0x175] = true, [0x176] = true, [0x17D] = true, [0x17E] = true}
-- Maps whose sea goes down to sea level, as the mod does for Slateport (SEA_LEVEL_MAPS in Gen3Scene). On Mossdeep the
-- mod gives the sea under its north-east cliff, and the Space Center's rocket tiles (drawn over the sea), the height of
-- the cliff, so blue water steps down the cliff like a waterfall Emerald doesn't have. Done where
-- Gen3Scene's own rule runs and again after Gen3Blocks puts its saved heights back, so the mesh has the sea where it belongs.
local SEA_LEVEL = setmetatable({EM_EVER_GRANDE_CITY = false}, {__index = function() return true end})
local function seaLevel(cells)
  for _, c in pairs(cells) do
    if c.shape and c.shape.kind == 'water' and not c.shape.river and (c.base or 0) ~= 0 then
      c.base, c.floorHigh = 0, nil
      -- Gen3Scene next sets every cell to its shape's level; shapes are shared, so this cell gets its own copy
      if c.shape.level then
        local shape = {}
        for k, v in pairs(c.shape) do shape[k] = v end
        shape.level, c.shape = nil, shape
      end
    end
  end
end
-- Mossdeep's big tree on its north cliff, three by three tiles of its own tileset: the mod takes the tiles (sea round the
-- crown) for things standing in the sea, so the cliff gets a notch down to sea level with the tree's art standing in it.
-- The two lower rows become the plateau's grass at the height the mod's height table gives them, the crown's row over
-- the sea becomes sea, and the course's scenery stands a tree where the trunk is (HOST.looseTrees, see main.lua).
local BIG_TREE = {[0x2F2] = 0, [0x2F3] = 0, [0x2F4] = 0, [0x301] = 1, [0x30B] = 1, [0x305] = 1,
  [0x312] = 2, [0x313] = 2, [0x314] = 2}
local function bigTree(cells)
  for _, c in pairs(cells) do
    -- the tree's top left tile, with the rest of it below and to the right
    if c.mid == 0x2F2 then
      for dy = 0, 2 do for dx = 0, 2 do
        local t = cells[(c.cx + dx) .. ':' .. (c.cy + dy)]
        local sea = cells[(c.cx + dx) .. ':' .. (c.cy - 1)]
        if t and BIG_TREE[t.mid] == dy then
          t.object, t.objectTop, t.objectOwner, t.floorHigh = nil, nil, nil, nil
          if dy == 0 and sea and sea.shape and sea.shape.kind == 'water' then
            t.shape, t.base = sea.shape, 0
          else
            t.shape, t.base = {kind = 'flat', groundMid = 0x001}, 64
          end
        end
      end end
      if HOST.looseTrees then HOST.looseTrees[#HOST.looseTrees + 1] = {c.cx * 16 + 24, 64, c.cy * 16 + 40} end
    end
  end
end
local BIG_TREE_MAPS = {EM_MOSSDEEP_CITY = true}
-- A shore tile (sea on its lower layer, the rock's edge on the upper) raised beside a bank (Gen3Objects.bank, the white
-- rock round Sootopolis) stands as a column with the tile down every side, so the bank's edge is a row of blue and grey
-- slabs. It joins the bank instead, and the bank's slope runs down through it to the sea with its tile on top.
local function waterShare(ts, mid)
  local slot = ts and ts.imageData and ts.midToSlot[mid]
  if not slot then return 0 end
  local ox, oy, n = slot % ts.cols * 16, math.floor(slot / ts.cols) * 16, 0
  for y = 0, 15 do for x = 0, 15 do
    local r, g, b = ts.imageData:getPixel(ox + x, oy + y)
    if b > r * 1.25 and b > g * 1.05 then n = n + 1 end
  end end
  return n / 256
end
local function shoreBanks(cells)
  -- raised, blocked flat cells whose lower layer is mostly sea (the rock is drawn on the upper layer), joined to a bank
  -- through each other
  local shore, join, queue = {}, {}, {}
  for _, c in pairs(cells) do
    if c.shape and c.shape.kind == 'flat' and (c.base or 0) > 3 and (c.collision or 0) ~= 0 and waterShare(c.ts, c.mid) >= .5 then
      shore[c] = true
    end
  end
  for _, c in pairs(cells) do if c.shape and c.shape.bank then queue[#queue + 1] = c end end
  local head = 1
  while queue[head] do
    local c = queue[head]; head = head + 1
    for _, d in ipairs({{1, 0}, {-1, 0}, {0, 1}, {0, -1}}) do
      local n = cells[(c.cx + d[1]) .. ':' .. (c.cy + d[2])]
      if n and shore[n] and not join[n] then join[n] = join[c] or c.shape; queue[#queue + 1] = n end
    end
  end
  local count = 0
  for c, bank in pairs(join) do
    local shape = {}
    for k, v in pairs(bank) do shape[k] = v end
    shape.cap, shape.side, shape.ground = c.mid, c.mid, c.shape.ground
    c.shape, count = shape, count + 1
  end
  if count > 0 then print(string.format('  %d shore tiles joined their banks', count)) end
end
-- The map's cells in row order, so a pass over them gives the same result on every run (pairs() order isn't fixed)
local function inOrder(cells)
  local list = {}
  for _, c in pairs(cells) do list[#list + 1] = c end
  table.sort(list, function(a, b) return a.cy < b.cy or (a.cy == b.cy and a.cx < b.cx) end)
  return list
end
-- Mossdeep's plants in shallow water, which the mod builds as pixel-art voxels, become the plain shallow tile. The
-- course's scenery stands 3D bushes on some of them (c.plants, see scenery.lua).
-- A tile made ground loses what the mod stands on it (the plant or tree it builds upright from the tile's art), as
-- bigTree does
local function clearStanding(c)
  c.object, c.objectTop, c.objectOwner, c.floorHigh = nil, nil, nil, nil
end
local PLANTS = {mossdeep = {tiles = {[0x2F0] = true, [0x2F1] = true, [0x2F8] = true, [0x2F9] = true}, plain = 0x19E}}
local function plainShallow(cells)
  local donors, count = {}, 0
  for _, c in ipairs(cells) do
    local p = PLANTS[c.secondary]
    if p and c.mid == p.plain and c.shape and not donors[c.secondary] then donors[c.secondary] = c end
  end
  for _, c in ipairs(cells) do
    local p, d = PLANTS[c.secondary], donors[c.secondary]
    if p and d and p.tiles[c.mid] then
      c.mid, c.shape, c.plants = d.mid, d.shape, true
      clearStanding(c)
      count = count + 1
    end
  end
  if count > 0 then print(string.format('  %d plant tiles made plain shallow water', count)) end
end
local GROUND = {flat = true, water = true, grass = true}
-- The tile a tree tile becomes: the commonest among its ground neighbours, counting a tree tile already done as the
-- tile it became
local function groundFor(c, cells, done)
  local votes, best, bestN = {}, nil, 0
  for dy = -1, 1 do for dx = -1, 1 do
    local n = cells[(c.cx + dx) .. ':' .. (c.cy + dy)]
    local src = n and n ~= c and (done[n] or (n.shape and n.shape.kind ~= 'tree' and n))
    if src and src.shape and GROUND[src.shape.kind] then
      votes[src.mid] = (votes[src.mid] or 0) + 1
      if votes[src.mid] > bestN then best, bestN = src, votes[src.mid] end
    end
  end end
  return best
end
-- A tree tile beside flat ground, grass or water becomes that ground. The course stands a 3D tree at each
-- tree's root (HOST.looseTrees), so the mod's pixel-art trees and the voxel blocks it builds from their tiles aren't
-- wanted. Ground spreads in from a grove's edge for up to 8 tiles; a tree tile it doesn't reach stays a tree tile.
local function treeGround(cells)
  local ordered = inOrder(cells)
  plainShallow(ordered)
  local trees = {}
  for _, c in ipairs(ordered) do
    if c.shape and c.shape.kind == 'tree' then trees[#trees + 1] = c end
  end
  local done = {}
  for _ = 1, 8 do
    for _, c in ipairs(trees) do
      if not done[c] then done[c] = groundFor(c, cells, done) end
    end
  end
  local count = 0
  for _, c in ipairs(trees) do
    local sh = c.shape
    if sh.root and HOST.looseTrees then
      HOST.looseTrees[#HOST.looseTrees + 1] = {c.cx * 16 + (sh.anchorX or 16), 0, c.cy * 16 + (sh.anchorZ or 12)}
    end
    if done[c] then
      c.mid, c.shape = done[c].mid, done[c].shape
      -- a tile that becomes water takes that water's height
      if c.shape.kind == 'water' then c.base = done[c].base end
      clearStanding(c)
      count = count + 1
    end
  end
  if count > 0 then print(string.format('  %d tree tiles made ground', count)) end
end
return function(name, M)
  if name == 'Gen3Reef' then
    M.maps = setmetatable({}, {__index = function() return true end})
    M.tiles = CONES
  elseif name == 'Gen3Blocks' then
    -- prepare saves the heights and restoreHeights puts them back after the rock is built, so the sea goes down after both
    local prepare, restore, lower, tree = M.prepare, M.restoreHeights, false, false
    M.prepare = function(cells, regions, def)
      local result = prepare(cells, regions, def)
      lower = def and SEA_LEVEL[def.id] or false
      tree = def and BIG_TREE_MAPS[def.id] or false
      if lower then seaLevel(cells) end
      return result
    end
    M.restoreHeights = function(cells, ...)
      local result = restore(cells, ...)
      if lower then seaLevel(cells) end
      if tree then bigTree(cells) end
      shoreBanks(cells)
      treeGround(cells)
      return result
    end
  elseif name == 'NativeTreeArt' then
    -- The course replaces the mod's trees with its scenery (scenery.lua), so it needs every tree's place. A tree the mod
    -- can't draw as a copy of one model it builds straight into the scene's leaves (appendModel with a place and no
    -- variant; the model itself is built with a variant at 0, 0, 0): its place is kept in HOST.looseTrees, and it isn't
    -- built.
    local append = M.appendModel
    M.appendModel = function(c, v, i, q, x, y, z, variant)
      if c and variant == nil and HOST.looseTrees then
        HOST.looseTrees[#HOST.looseTrees + 1] = {x, y, z}
        return q
      end
      return append(c, v, i, q, x, y, z, variant)
    end
  end
end
