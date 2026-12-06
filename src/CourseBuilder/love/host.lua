-- host.lua: what the gen1recomp engine gives the Emerald voxel mod, made from this builder's own map and tile data, so the
-- mod's scene builder (third_party/voxel-mod, loaded unchanged, then patched by fixes.lua)
-- runs outside its engine, on LÖVE with no window. Meshes are kept
-- as data, never drawn. main.lua provides HOST: source(rel) (a voxel-mod file's text), maps (id -> map), atlas(pair)
-- (tileset pictures), note, progress and load.

local HOST = ...
local MAP_TYPES = {MAP_TYPE_NONE=0, MAP_TYPE_TOWN=1, MAP_TYPE_CITY=2, MAP_TYPE_ROUTE=3, MAP_TYPE_UNDERGROUND=4,
  MAP_TYPE_UNDERWATER=5, MAP_TYPE_OCEAN_ROUTE=6, MAP_TYPE_UNUSED_2=7, MAP_TYPE_INDOOR=8, MAP_TYPE_SECRET_BASE=9}
local SURFABLE = {}
for _, b in ipairs({0x10,0x11,0x12,0x13,0x14,0x15,0x19,0x22,0x2a,0x50,0x51,0x52,0x53,0x6c,0x6d,0x6f,0x2c,0x2d}) do SURFABLE[b] = true end

-- A module the builder loads but never calls while building: any field is a function doing nothing. Reads are logged
-- once each, so a missing piece of the engine shows up instead of failing silently.
local seen = {}
local function lenient(name)
  local t = {}
  return setmetatable(t, {__index = function(_, k)
    local key = name .. '.' .. tostring(k)
    if not seen[key] then seen[key] = true; HOST.note('stub ' .. key) end
    local f = lenient(key)
    rawset(t, k, f)
    return f
  end, __call = function() return nil end})
end

-- A LÖVE Image over an ImageData: the methods the mod calls on images, none of which draw.
local ImageMeta = {__index = {
  release = function() end, setFilter = function() end, setWrap = function() end, setMipmapFilter = function() end,
  replacePixels = function(self, data) self.data:paste(data, 0, 0, 0, 0, data:getWidth(), data:getHeight()) end,
  getWidth = function(self) return self.data:getWidth() end, getHeight = function(self) return self.data:getHeight() end,
  getDimensions = function(self) return self.data:getWidth(), self.data:getHeight() end,
  type = function() return 'Image' end, typeOf = function(_, n) return n == 'Image' or n == 'Texture' or n == 'Drawable' end,
}}
local function newImage(data, extra)
  local img = {kind = 'image', data = data}
  for k, v in pairs(extra or {}) do img[k] = v end
  return setmetatable(img, ImageMeta)
end

-- Tilesets -----------------------------------------------------------------------------------------------------------
local Tiles = {_pairs = {}}
local behaviors = {}
function Tiles.get(pair)
  local ts = Tiles._pairs[pair]
  if ts then return ts end
  local a = HOST.atlas(pair)
  if not a then return nil end
  ts = {pair = pair, cols = a.cols, rows = a.rows, midToSlot = {}, imageData = a.image, overImageData = a.over}
  ts.image = newImage(a.image, {pair = pair, layer = 'under'})
  ts.overImage = newImage(a.over, {pair = pair, layer = 'over'})
  local b = {}
  for _, mid in ipairs(a.mids) do ts.midToSlot[mid] = mid; b[mid] = a.behaviors[mid] end
  behaviors[pair] = b
  Tiles._pairs[pair] = ts
  return ts
end
function Tiles.prefetch() end

-- Maps -----------------------------------------------------------------------------------------------------------------
local defs = {}
local function defOf(id)
  if defs[id] then return defs[id] end
  local m = HOST.maps[id]
  if not m then return nil end
  local l = {width = m.width, height = m.height, pair = m.pair, overrides = {}}
  function l:midAt(x, y) if x < 0 or y < 0 or x >= self.width or y >= self.height then return nil end return m.mid(x, y) end
  function l:collAt(x, y) if x < 0 or y < 0 or x >= self.width or y >= self.height then return nil end return m.coll(x, y) end
  function l:cellAt(x, y)
    if x < 0 or y < 0 or x >= self.width or y >= self.height then return nil end
    return {mid = m.mid(x, y), coll = m.coll(x, y), elev = m.elev(x, y)}
  end
  local def = {id = 'EM_' .. id:gsub('^MAP_', ''), mapId = id, mapType = MAP_TYPES[m.mapType] or 0, midLayout = l, objects = {}}
  def.environment = (def.mapType == 1 or def.mapType == 2) and 'TOWN' or 'ROUTE'
  defs[id] = def
  Tiles.get(m.pair)
  return def
end

local Map = {WORLD_HOPS = 2, world = {}, neighborList = {}, neighbors = {}}
-- The scene is built around Map.current; the world lists every map placed around it, offsets relative to it.
function Map.place(currentId, placed)
  Map.current = currentId
  Map.world = {}
  local cur = placed[currentId]
  for id, p in pairs(placed) do
    local def = defOf(id)
    if def then
      Map.world[#Map.world + 1] = {id = def.id, map = id, def = def, ox = p.x - cur.x, oy = p.y - cur.y}
    end
  end
  table.sort(Map.world, function(a, b) return a.id < b.id end)
  Map.neighborList = {}
  for _, e in ipairs(Map.world) do if e.map ~= currentId then Map.neighborList[#Map.neighborList + 1] = {map = e.map} end end
end
function Map.currentDef() return defOf(Map.current) end
function Map.ensureMidLayout(def) return def and def.midLayout end
function Map.refreshWorld() end
function Map.computeWorld() return Map.world end
function Map.worldMidAt(cx, cy, def)
  for _, e in ipairs(Map.world) do
    local l = e.def.midLayout
    local x, y = cx - e.ox, cy - e.oy
    if x >= 0 and y >= 0 and x < l.width and y < l.height then return l:midAt(x, y), l.pair, false end
  end
  return nil, nil, true
end

local Collision = {}
function Collision.isSurfable(b) return b ~= nil and SURFABLE[b] == true end
function Collision.behaviorOn(def, x, y)
  local l = def and def.midLayout
  local mid = l and l:midAt(x, y)
  return mid and behaviors[l.pair] and behaviors[l.pair][mid]
end

local Versions = {TILESET_PAIRS = setmetatable({}, {__index = function(t, pair)
  local p, s = tostring(pair):match('^([%w_]+)__(.+)$')
  if not p then return nil end
  local spec = {primary = p, secondary = s}
  rawset(t, pair, spec)
  return spec
end})}

local Player = {px = 0, py = 0, elevation = 0, jumpSpriteY = 0, spriteYOffset = 0, spriteXOffset = 0, walkPhase = 0,
  facing = 'down', isVisible = false}

local NAMES = HOST.load('host/behaviors.lua')
local MB = {}
function MB.nameOf(b) return b and NAMES[b] end

local engine = {
  ['src.core.game3.mb'] = MB,
  -- Tile animation: none here, the pictures are the still frames.
  ['src.core.game3.tileset_anim'] = {counter = 0, _pairs = {}},
  ['src.core.game3.map'] = Map,
  ['src.core.game3.tileset_native'] = Tiles,
  ['src.core.game3.scripting.interaction_scripts'] = {behaviors = behaviors},
  ['src.core.game3.collision'] = Collision,
  ['src.import.gba.versions'] = Versions,
  ['src.core.game3.player'] = Player,
}
function require(name)
  local m = engine[name]
  if m == nil then m = lenient(name); engine[name] = m end
  return m
end

-- LÖVE: love.image is the real one; the graphics module is off (no window), so love.graphics stands in. Meshes are kept
-- as tables of vertices and indices. Nothing is drawn.
local meshes = {}
love.graphics = lenient('love.graphics')
-- Drawing one model many times: the mod then keeps each tree variant as one model with a list of positions
-- (ModelInstances), which Godot draws the same way, instead of a copy of the tree per tile.
love.graphics.drawInstanced = function() end
-- A real Image copies its pixels, and the mod may release the ImageData afterwards: keep a copy.
love.graphics.newImage = function(data) return newImage(data:clone()) end
love.graphics.newMesh = function(format, vertices, mode, usage)
  local m = {kind = 'mesh', format = format, v = vertices, mode = mode}
  function m:attachAttribute() end
  function m:detachAttribute() end
  function m:setTexture(t) self.texture = t end
  function m:setVertexMap(map) self.i = map end
  function m:setVertices(verts) self.v = verts end
  function m:setDrawRange() end
  function m:release() end
  meshes[#meshes + 1] = m
  return m
end

-- The voxel mod's own loader (its main.lua), over its files ------------------------------------------------------------
local V = {path = 'voxel-mod'}
V.mod = {path = 'voxel-mod', log = {warn = function(_, ...) HOST.note('warn ' .. table.concat({...}, ' ')) end,
  info = function() end}, options = lenient('options'), read = function(_, rel) return HOST.source(rel) end}
local modules, overrides = {}, {}
local function chunk(rel, patch)
  local src = HOST.source(rel)
  if not src then error('voxel-mod file missing: ' .. rel, 0) end
  if patch then src = patch(src) end
  return assert(load(src, '@' .. rel))
end
-- Load-time patches, each changing nothing the code does. Exact text is replaced; a patch that no longer matches stops the
-- build, so a new upstream version is checked rather than silently mis-patched.
local function replace(src, from, to, file)
  local a, b = src:find(from, 1, true)
  if not a then error('host.lua patch no longer matches ' .. file .. ': ' .. from, 0) end
  return src:sub(1, a - 1) .. to .. src:sub(b + 1)
end
local PATCH = {
  -- Gen3Scene keeps its builder local; expose it so it can be called directly.
  Gen3Scene = function(src)
    local at = src:find('return M%s*$')
    return src:sub(1, at - 1) .. 'M._build=build\nM._request=request\nreturn M\n'
  end,
}
function V.require(name)
  if overrides[name] ~= nil then return overrides[name] end
  if modules[name] ~= nil then return modules[name] end
  HOST.note('load ' .. name)
  local value = chunk('lib/' .. name .. '.lua', PATCH[name])(V)
  modules[name] = value
  -- The course's own changes to a module (fixes.lua), made around its functions, never inside its files
  if HOST.fix then HOST.fix(name, value, V) end
  return value
end
local data = {}
function V.data(name)
  if data[name] ~= nil then return data[name] end
  local value = chunk('data/' .. name .. '.lua')(V)
  -- The course's own changes to the mod's data (fixes.lua)
  if HOST.fixData then value = HOST.fixData(name, value) or value end
  data[name] = value
  return value
end

-- The renderer: only newMesh is used while building; everything else is a no-op.
local R = lenient('Voxel3D')
R.FORMAT = {{'VertexPosition', 'float', 3}, {'VertexTexCoord', 'float', 2}, {'VertexShade', 'float', 1}}
R.TREE_FORMAT = {{'VertexPosition', 'float', 3}, {'VertexTexCoord', 'float', 2}, {'VertexShade', 'float', 1},
  {'VertexAnchor', 'float', 3}}
function R.newMesh(vertices, indices, format)
  local m = {kind = 'mesh', v = vertices, i = indices, format = format or R.FORMAT}
  function m:attachAttribute() end
  function m:detachAttribute() end
  meshes[#meshes + 1] = m
  return m
end
function R.available() return true end
overrides.Voxel3D = R

-- The build's own budget ticks, used to report where a long build is (every 500,000 ticks, with the Lua stack).
local Budget = {n = 0}
function Budget.begin() end
function Budget.finish() end
function Budget.tick()
  Budget.n = Budget.n + 1
  if Budget.n % 20000 == 0 then HOST.progress(Budget.n, debug.traceback('', 2)) end
end
function Budget.check() Budget.tick() end
overrides.BuildBudget = Budget

-- Building one map -------------------------------------------------------------------------------------------------------
local B = {V = V, Map = Map, meshes = meshes}
function B.build(currentId, placed)
  Map.place(currentId, placed)
  local def = Map.currentDef()
  local Boundary = V.require('Gen3Boundary')
  local regions = Boundary.regions(def, Map.world)
  local l = def.midLayout
  local req = {cam = {level = 3}, def = def, regions = regions, x0 = 0, z0 = 0, x1 = l.width - 1, z1 = l.height - 1,
    px = l.width * 8, pz = l.height * 8, radius = math.max(l.width, l.height)}
  local Scene = V.require('Gen3Scene')
  for k = #meshes, 1, -1 do meshes[k] = nil end
  HOST.note('build ' .. def.id)
  local cache = Scene._build(req, {}, nil)
  return cache
end

-- What the mod's own draw step (Gen3Scene's terrain()) draws, as {mesh, image, layer} in the same order, plus the water.
-- Images are ImageData; a mesh is {v = vertices, i = indices or nil, format}.
function B.drawList(cache)
  local Tiles = require('src.core.game3.tileset_native')
  local Outdoor, Roof, Shapes = V.require('Gen3Outdoor'), V.require('Gen3RoofDetails'), V.require('Gen3TileShape')
  local Tree = V.require('NativeTreeArt')
  local out = {}
  local function data(img) if type(img) == 'table' then return img.data end return img end
  local function add(mesh, img, layer, extra)
    if mesh and img then out[#out + 1] = {mesh = mesh, image = data(img), layer = layer, height = extra} end
  end
  for _, p in ipairs(cache.parts or {}) do
    local ts = Tiles._pairs[p.pair]
    if ts then
      -- The race camera turns every way: on the sea routes, rock tops and walls get art that reads from every side
      -- (fixes.lua). Towns keep the mod's own cliffs, which it builds as steps from their art.
      if HOST.retexture and HOST.maps[Map.current].mapType == 'MAP_TYPE_OCEAN_ROUTE' then
        HOST.retexture(p.under, ts)
        if p.over and p.over ~= p.under then HOST.retexture(p.over, ts) end
      end
      add(p.under, ts.image, 'under')
      if ts.overImage then add(p.over or p.under, ts.overImage, 'over') end
      -- The mod's canopy layer (flat crown boxes and skirts round its trees) isn't added: the course's scenery stands a
      -- 3D tree at each tree's place (scenery.lua)
      if p.plants then add(p.plants, Outdoor.image(ts, 0) or ts.image, 'plants') end
      if p.roof then
        local material = Roof.image(ts, p.secondary, Shapes.of, p.roofMids)
        add(p.roof, material or ts.image, 'roof')
        if not material and ts.overImage then add(p.roof, ts.overImage, 'roof-over') end
      end
      for _, w in ipairs(p.waters or {}) do add(w.mesh, ts.image, 'water', w.height) end
    end
  end
  for _, bld in ipairs(cache.buildingModels or {}) do add(bld.mesh, bld.image, 'building') end
  add(cache.leaves, Tree.image(), 'leaves')
  -- Instanced trees: one model each, {x, y, z} per copy.
  for _, batch in ipairs(cache.treeInstances or {}) do
    out[#out + 1] = {mesh = batch.instanceMesh, positions = batch.offsets.v, image = data(Tree.image()), layer = 'trees'}
  end
  return out
end
return B
