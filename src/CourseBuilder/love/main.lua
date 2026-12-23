-- Course builder: runs the Emerald voxel mod's scene builder on LuaJIT (LÖVE, no window) for each course map and writes
-- what it made for Godot.
-- The race mod runs it when it sets a player's PC up (src/HoennHydroGp/CoursePreparation.cs).
-- usage: lovec <this folder> <voxel-mod folder> <input folder> <output folder> <map id>...
-- The input folder is written by CourseInput.cs from the player's game: placed.lua (map id -> world x, y in blocks),
-- maps/<id>.lua (layout) and atlas/<pair>.lua with <pair>-under.png and <pair>-over.png (tileset pictures).
-- Output: <map id>.json lists the map's meshes in draw order; each mesh is <map id>-mesh<n>.bin (int32 vertex count,
-- int32 index count, float32 vertices of 6 or 9 floats, int32 0-based indices). A model drawn at many places (trees)
-- is model<n>.bin in the same format, written once for the whole course, with <map id>-inst<n>.bin listing its places
-- (int32 count, then float32 x, y, z each). Pictures are img<n>.png, written once and shared by every map that uses them.
-- The mod's trees aren't written: the course's scenery (scenery.lua) stands in their places, as manifest entries
-- {"scenery": model path, "layer": "scenery", "places": [[x, y, z, height, degrees], ...]}.
-- Everything comes from the game's data and is never shared.

local ffi = require('ffi')

-- The race mod reads these lines as they come, for the setup's progress
io.stdout:setvbuf('no')

-- pairs() has no fixed order, and some of what the mod and the builder make depends on it, so here it goes by the sorted
-- keys: numbers first, then strings. That way every player's course is the same. A table with other keys, such as the mod's
-- cells, keeps Lua's order; the loops over those give the same course in any order.
local unordered = pairs
function pairs(t)
  local numbers, strings = {}, {}
  for k in unordered(t) do
    local kind = type(k)
    if kind == 'number' then numbers[#numbers + 1] = k
    elseif kind == 'string' then strings[#strings + 1] = k
    else return unordered(t) end
  end
  table.sort(numbers)
  table.sort(strings)
  local count, n = #numbers, 0
  for i = 1, #strings do numbers[count + i] = strings[i] end
  return function()
    -- A key the loop has cleared meanwhile is left out, as pairs() does
    local k, v
    repeat
      n = n + 1
      k = numbers[n]
      if k == nil then return nil end
      v = rawget(t, k)
    until v ~= nil
    return k, v
  end
end

local function readFile(path)
  local f = io.open(path, 'rb')
  if not f then return nil end
  local s = f:read('*a')
  f:close()
  return s
end

local function writeFile(path, s)
  local f = assert(io.open(path, 'wb'))
  f:write(s)
  f:close()
end

local function loadImage(path)
  local bytes = assert(readFile(path), 'missing picture ' .. path)
  return love.image.newImageData(love.filesystem.newFileData(bytes, path:match('[^/\\]+$')))
end

local function run(args)
  local modRoot, inRoot, outRoot = args[1], args[2], args[3]
  local ids = {}
  for k = 4, #args do ids[#ids + 1] = args[k] end
  assert(modRoot and inRoot and outRoot and #ids > 0,
    'usage: lovec <builder> <voxel-mod folder> <input folder> <output folder> <map id>...')
  local placed = assert(loadstring(assert(readFile(inRoot .. '/placed.lua'), 'missing placed.lua')))()

  local notes, seenNote = {}, {}
  local HOST = {}
  function HOST.source(rel) local s = readFile(modRoot .. '/' .. rel); return s and s:gsub('\r\n', '\n') end
  function HOST.note(s) if not seenNote[s] then seenNote[s] = true; notes[#notes + 1] = s end end
  function HOST.progress() end
  function HOST.load(name) return love.filesystem.load(name:gsub('^host/', ''))() end
  function HOST.atlas(pair)
    local src = readFile(inRoot .. '/atlas/' .. pair .. '.lua')
    if not src then return nil end
    local a = loadstring(src)()
    a.image = loadImage(inRoot .. '/atlas/' .. pair .. '-under.png')
    a.over = loadImage(inRoot .. '/atlas/' .. pair .. '-over.png')
    return a
  end
  HOST.maps = setmetatable({}, {__index = function(t, id)
    local src = readFile(inRoot .. '/maps/' .. id .. '.lua')
    if not src then return nil end
    local m = loadstring(src)()
    local w, blocks = m.width, m.blocks
    -- A block: metatile id in bits 0-9, collision in 10-11, elevation in 12-15.
    function m.mid(x, y) return bit.band(blocks[y * w + x + 1], 0x3FF) end
    function m.coll(x, y) return bit.band(bit.rshift(blocks[y * w + x + 1], 10), 3) end
    function m.elev(x, y) return bit.rshift(blocks[y * w + x + 1], 12) end
    rawset(t, id, m)
    return m
  end})

  HOST.fix = love.filesystem.load('fixes.lua')(HOST)
  local B = love.filesystem.load('host.lua')(HOST)
  local Scenery = love.filesystem.load('scenery.lua')()

  -- Pictures are written once, after every map is built: the mod keeps adding to some (the tree cards) as it goes.
  local images, imageList = {}, {}
  local function imageName(img)
    local name = images[img]
    if not name then
      name = 'img' .. #imageList .. '.png'
      imageList[#imageList + 1] = img
      images[img] = name
    end
    return name
  end

  -- A mesh's vertices as float32 (6 per vertex, or 9 with a tree's anchor) and its 0-based triangle indices.
  local function writeMesh(path, mesh)
    local v = mesh.v or {}
    local n = #v
    if n == 0 then return false end
    local stride = #v[1] >= 9 and 9 or 6
    local fv = ffi.new('float[?]', n * stride)
    for k = 1, n do
      local vert = v[k]
      for c = 1, stride do
        local x = vert[c]
        fv[(k - 1) * stride + c - 1] = type(x) == 'number' and x or (c == 6 and 1 or 0)
      end
    end
    local idx = mesh.i
    local ni = idx and #idx or n
    if ni == 0 then return false end
    local fi = ffi.new('int32_t[?]', ni)
    for k = 1, ni do fi[k - 1] = idx and idx[k] - 1 or k - 1 end
    local head = ffi.new('int32_t[2]', n, ni)
    writeFile(path, ffi.string(head, 8) .. ffi.string(fv, n * stride * 4) .. ffi.string(fi, ni * 4))
    return true, stride
  end

  local models, modelCount, copies = {}, 0, 0
  -- water.bin: int32 x, y of the grid's corner in course-maps.json's blocks, int32 width, height, then a byte per block row by
  -- row (1 open, 0 wall). Blocks no built map covers are walls.
  local OPEN_HEIGHT = 3
  -- Emerald's water behaviours (include/constants/metatile_behaviors.h): the water a boat can be on, with shallow
  -- water (23) and without waterfalls (19)
  local WATER = {}
  for _, b in ipairs({16, 17, 18, 20, 21, 23, 24, 26, 44, 80, 81, 82, 83}) do WATER[b] = true end
  local gx, gy, gx1, gy1 = math.huge, math.huge, -math.huge, -math.huge
  for id, at in pairs(placed) do
    local m = HOST.maps[id]
    gx, gy = math.min(gx, at.x), math.min(gy, at.y)
    gx1, gy1 = math.max(gx1, at.x + m.width), math.max(gy1, at.y + m.height)
  end
  local gw, gh = gx1 - gx, gy1 - gy
  local grid = {}
  for k = 1, gw * gh do grid[k] = 0 end
  -- every built block's height (world blocks), and each map's output, for the edges written after all maps are built
  local worldH, built = {}, {}
  for _, id in ipairs(ids) do
    local t0 = love.timer.getTime()
    HOST.looseTrees = {}
    local cache = B.build(id, placed)
    local t1 = love.timer.getTime()
    -- Where a boat can go is what the course shows: open where the builder made water or flat ground at sea level
    -- (OPEN_HEIGHT art pixels at most) with nothing standing on it, unless it is land the game lets you walk on (sand,
    -- Pacifidlog's logs): those stay walls. So water, shallow water and the sea rocks drawn flat are open.
    local m = HOST.maps[id]
    local at = placed[id]
    local behaviors = require('src.core.game3.scripting.interaction_scripts').behaviors[m.pair]
    for y = 0, m.height - 1 do for x = 0, m.width - 1 do
      local c = cache.cells[x .. ':' .. y]
      local kind = c and c.shape and c.shape.kind
      local walkable = m.coll(x, y) == 0 and not WATER[behaviors[m.mid(x, y)] or 0]
      -- a reef (a grey boulder the mod builds standing out of the sea) is a wall like any rock
      local open = (kind == 'water' or kind == 'flat') and (c.base or 0) <= OPEN_HEIGHT and not c.prop and not walkable
        and not c.shape.reef
      grid[(at.y + y - gy) * gw + at.x + x - gx + 1] = open and 1 or 0
    end end
    local mids = {}
    for y = 0, m.height - 1 do for x = 0, m.width - 1 do
      local c = cache.cells[x .. ':' .. y]
      worldH[(at.x + x) .. ':' .. (at.y + y)] = c and math.max(c.base or 0, c.floorHigh or 0) or 0
      mids[m.mid(x, y)] = (mids[m.mid(x, y)] or 0) + 1
    end end
    local list = B.drawList(cache)
    local rows, n = {}, 0
    local trees = {}
    for _, item in ipairs(list) do
      if item.layer == 'trees' then
        -- The mod's trees are replaced by the course's scenery (scenery.lua): only their places are kept
        for _, p in ipairs(item.positions) do trees[#trees + 1] = p end
      elseif item.layer == 'leaves' then
        -- Leaves of trees the mod couldn't instance; those would be lost with no place to stand a new tree
        if item.mesh and item.mesh.v and #item.mesh.v > 0 then
          print(string.format('%s: warning, %d leaf vertices of trees with no place dropped', id, #item.mesh.v))
        end
      elseif item.positions then
        -- One model drawn at many places: the model is written once for the whole course, the places per map.
        local model = models[item.mesh]
        if not model then
          local name = 'model' .. modelCount .. '.bin'
          local ok, stride = writeMesh(outRoot .. '/' .. name, item.mesh)
          model = ok and {name = name, stride = stride} or false
          models[item.mesh] = model
          if ok then modelCount = modelCount + 1 end
        end
        if model and #item.positions > 0 then
          local instName = id .. '-inst' .. n .. '.bin'
          local p = item.positions
          local f = ffi.new('float[?]', #p * 3)
          for k = 1, #p do f[k * 3 - 3], f[k * 3 - 2], f[k * 3 - 1] = p[k][1], p[k][2], p[k][3] end
          writeFile(outRoot .. '/' .. instName, ffi.string(ffi.new('int32_t[1]', #p), 4) .. ffi.string(f, #p * 12))
          n = n + 1
          copies = copies + #p
          rows[#rows + 1] = string.format('  {"model": "%s", "instances": "%s", "image": "%s", "layer": "%s", "stride": %d}',
            model.name, instName, imageName(item.image), item.layer, model.stride)
        end
      else
        local meshName = id .. '-mesh' .. n .. '.bin'
        local ok, stride = writeMesh(outRoot .. '/' .. meshName, item.mesh)
        if ok then
          n = n + 1
          rows[#rows + 1] = string.format('  {"mesh": "%s", "image": "%s", "layer": "%s", "stride": %d, "height": %s}',
            meshName, imageName(item.image), item.layer, stride, item.height and tostring(item.height) or 'null')
        end
      end
    end
    -- Pacifidlog's log walkways (behaviours 116-119, MB_PACIFIDLOG_*_LOG_*): the mod lays them flat at sea level, so from
    -- the race camera the town looks flooded. Each log pixel of the tile (not the water around it) stands LOG_HEIGHT art
    -- pixels out of the water as a little block in the tile's own colour, so the logs float.
    local LOG_HEIGHT = 3
    local LOGS = {[116] = true, [117] = true, [118] = true, [119] = true}
    local logCells = {}
    for y = 0, m.height - 1 do for x = 0, m.width - 1 do
      if LOGS[behaviors[m.mid(x, y)] or 0] then logCells[#logCells + 1] = {x, y} end
    end end
    if #logCells > 0 then
      local ts = require('src.core.game3.tileset_native').get(m.pair)
      local img, W, H = ts.imageData, ts.cols * 16, ts.rows * 16
      local verts, idx = {}, {}
      local function quad(p, u, v, shade)
        local b = #verts
        for k = 1, 4 do verts[b + k] = {p[k][1], p[k][2], p[k][3], u, v, shade} end
        for _, k in ipairs({1, 2, 3, 1, 3, 4}) do idx[#idx + 1] = b + k end
      end
      for _, cell in ipairs(logCells) do
        local x, y = cell[1], cell[2]
        local slot = ts.midToSlot[m.mid(x, y)]
        local ox, oy = slot % ts.cols * 16, math.floor(slot / ts.cols) * 16
        -- wood: warmer than it is blue (the water and foam around the log are not)
        local function wood(px, py)
          if px < 0 or py < 0 or px > 15 or py > 15 then return false end
          local r, _, b = img:getPixel(ox + px, oy + py)
          return r > b + .05
        end
        for py = 0, 15 do for px = 0, 15 do
          if wood(px, py) then
            local X, Z, T = x * 16 + px, y * 16 + py, LOG_HEIGHT
            local u, v = (ox + px + .5) / W, (oy + py + .5) / H
            quad({{X, T, Z}, {X + 1, T, Z}, {X + 1, T, Z + 1}, {X, T, Z + 1}}, u, v, 1)
            if not wood(px + 1, py) then quad({{X + 1, 0, Z + 1}, {X + 1, 0, Z}, {X + 1, T, Z}, {X + 1, T, Z + 1}}, u, v, .8) end
            if not wood(px - 1, py) then quad({{X, 0, Z}, {X, 0, Z + 1}, {X, T, Z + 1}, {X, T, Z}}, u, v, .8) end
            if not wood(px, py + 1) then quad({{X, 0, Z + 1}, {X + 1, 0, Z + 1}, {X + 1, T, Z + 1}, {X, T, Z + 1}}, u, v, .9) end
            if not wood(px, py - 1) then quad({{X + 1, 0, Z}, {X, 0, Z}, {X, T, Z}, {X + 1, T, Z}}, u, v, .72) end
          end
        end end
      end
      local meshName = id .. '-mesh' .. n .. '.bin'
      if writeMesh(outRoot .. '/' .. meshName, {v = verts, i = idx}) then
        n = n + 1
        local im = ts.image
        rows[#rows + 1] = string.format('  {"mesh": "%s", "image": "%s", "layer": "under", "stride": 6, "height": null}',
          meshName, imageName(type(im) == 'table' and im.data or im))
      end
    end
    -- Waterfalls (behaviour 19): the mod draws only the front sheet, so from the side the fall is open. Every side of the
    -- waterfall's blocks above lower ground gets falling water, the front just before the mod's sheet, on the
    -- 'waterfall' layer: 9 floats a vertex, the last three the tile's corner and height in the picture, so the viewer can
    -- run the art down the wall (height 0: the lip, which stays still).
    local fall = {}
    for y = 0, m.height - 1 do for x = 0, m.width - 1 do
      if behaviors[m.mid(x, y)] == 19 then fall[x .. ':' .. y] = cache.cells[x .. ':' .. y] or false end
    end end
    if next(fall) then
      local ts = require('src.core.game3.tileset_native').get(m.pair)
      local verts, idx, count = {}, {}, {}
      for k in pairs(fall) do
        local x, y = k:match('(%d+):(%d+)')
        local mid = m.mid(tonumber(x), tonumber(y))
        count[mid] = (count[mid] or 0) + 1
      end
      -- the fall's body: its most common tile
      local body, bn = nil, 0
      for mid, k in pairs(count) do if k > bn or (k == bn and mid < body) then body, bn = mid, k end end
      local function tile(mid)
        local slot = ts.midToSlot[mid]
        return slot % ts.cols / ts.cols, math.floor(slot / ts.cols) / ts.rows, 1 / ts.cols, 1 / ts.rows
      end
      -- a wall from (ax, az) to (bx, bz), lo up to hi, a tile a course; the top course is the fall's lip
      local function wall(ax, az, bx, bz, lo, hi, lip, shade)
        local y = hi
        while y > lo + .01 do
          local y0 = math.max(lo, y - 16)
          local u0, v0, du, dv = tile(y == hi and lip or body)
          local vb = v0 + dv * (y - y0) / 16
          local b = #verts
          -- the lip stays still (a height of 0 tells the viewer not to run it)
          local run = y == hi and 0 or dv
          local function vert(px, py, pz, u, v) verts[#verts + 1] = {px, py, pz, u, v, shade, u0, v0, run} end
          vert(ax, y0, az, u0 + du * .005, vb)
          vert(bx, y0, bz, u0 + du * .995, vb)
          vert(bx, y, bz, u0 + du * .995, v0)
          vert(ax, y, az, u0 + du * .005, v0)
          for _, k in ipairs({1, 2, 3, 1, 3, 4}) do idx[#idx + 1] = b + k end
          y = y0
        end
      end
      for k, c in pairs(fall) do
        local x, y = k:match('(%d+):(%d+)')
        x, y = tonumber(x), tonumber(y)
        local hi = c and c.base or 0
        local top = y
        while fall[x .. ':' .. (top - 1)] ~= nil do top = top - 1 end
        local lip = m.mid(x, top)
        for i, d in ipairs({{1, 0}, {-1, 0}, {0, 1}, {0, -1}}) do
          local nk = (x + d[1]) .. ':' .. (y + d[2])
          if fall[nk] == nil then
            local nc = cache.cells[nk]
            local lo = nc and (nc.floorHigh or nc.base) or 0
            if lo < hi - .5 then
              local X, Z, o = x * 16, y * 16, .3
              if i == 1 then wall(X + 16 + o, Z + 16, X + 16 + o, Z, lo, hi, lip, .78)
              elseif i == 2 then wall(X - o, Z, X - o, Z + 16, lo, hi, lip, .78)
              elseif i == 3 then wall(X, Z + 16 + o, X + 16, Z + 16 + o, lo, hi, lip, 1)
              else wall(X + 16, Z - o, X, Z - o, lo, hi, lip, .72) end
            end
          end
        end
      end
      if #verts > 0 then
        local meshName = id .. '-mesh' .. n .. '.bin'
        if writeMesh(outRoot .. '/' .. meshName, {v = verts, i = idx}) then
          n = n + 1
          local img = ts.image
          rows[#rows + 1] = string.format('  {"mesh": "%s", "image": "%s", "layer": "waterfall", "stride": 9, "height": null}',
            meshName, imageName(type(img) == 'table' and img.data or img))
        end
      end
    end
    -- Trees the mod would have built into its leaves, and Mossdeep's big tree (fixes.lua), stand on their block's ground
    for _, p in ipairs(HOST.looseTrees) do
      local c = cache.cells[math.floor(p[1] / 16) .. ':' .. math.floor(p[3] / 16)]
      trees[#trees + 1] = {p[1], c and math.max(c.base or 0, c.floorHigh or 0) or 0, p[3]}
    end
    HOST.looseTrees = nil
    -- The scenery (scenery.lua): one entry a model, its places as x, y, z, height, degrees about y
    local scenery = Scenery(m, cache, require('src.core.game3.tileset_native').get(m.pair), trees, id)
    local names, count = {}, 0
    for model in pairs(scenery) do names[#names + 1] = model end
    table.sort(names)
    for _, model in ipairs(names) do
      local places = {}
      for k, p in ipairs(scenery[model]) do
        places[k] = string.format('[%.1f, %.1f, %.1f, %.1f, %.0f]', p[1], p[2], p[3], p[4], p[5])
      end
      count = count + #places
      rows[#rows + 1] = string.format('  {"scenery": "%s", "layer": "scenery", "places": [%s]}', model,
        table.concat(places, ', '))
    end
    print(string.format('%s: %d trees replaced, %d scenery models stood', id, #trees, count))
    built[#built + 1] = {id = id, m = m, at = at, w = m.width, h = m.height, mids = mids, cells = cache.cells,
      out = {rows = rows, n = n}}
    print(string.format('%s: built in %.2f s, exported %d meshes in %.2f s', id, t1 - t0, n, love.timer.getTime() - t1))
  end
  -- Closing the course's edges. The mod builds each map alone and draws a cliff's wall only where it sees the lower
  -- ground beside it, so where high ground meets another map (or a map the course doesn't build) the wall is missing and
  -- the land hangs over the sea; inside a map it draws none facing north. Every map's edge gets its walls down to whatever lies beyond, and past the edges of the
  -- built maps, high ground steps down to the sea as rock terraces (FILL_STEP art pixels lower a block, in courses of 8),
  -- so a mountain such as Ever Grande stands on the sea instead of ending in mid-air.
  local FILL_STEP, FILL_REACH, FILL_FROM = 24, 6, 24
  local fill = {}
  for _, mp in ipairs(built) do
    for y = 0, mp.h - 1 do for x = 0, mp.w - 1 do
      if x == 0 or y == 0 or x == mp.w - 1 or y == mp.h - 1 then
        local wx, wy = mp.at.x + x, mp.at.y + y
        local h = worldH[wx .. ':' .. wy] or 0
        if h >= FILL_FROM then
          for dy = -FILL_REACH, FILL_REACH do for dx = -FILL_REACH, FILL_REACH do
            local k = (wx + dx) .. ':' .. (wy + dy)
            if worldH[k] == nil then
              local f = math.floor((h - FILL_STEP * math.max(math.abs(dx), math.abs(dy))) / 8) * 8
              if f >= 8 and (not fill[k] or f > fill[k].h) then fill[k] = {h = f, map = mp} end
            end
          end end
        end
      end
    end end
  end
  local function heightAt(wx, wy)
    local k = wx .. ':' .. wy
    return worldH[k] or (fill[k] and fill[k].h) or 0
  end
  local DIRS = {{1, 0}, {-1, 0}, {0, 1}, {0, -1}}
  for _, mp in ipairs(built) do
    local ts = require('src.core.game3.tileset_native').get(mp.m.pair)
    local top, face = HOST.rockTiles(ts, mp.mids)
    if top and face then
      local verts, idx = {}, {}
      local function uvOf(mid)
        local slot = ts.midToSlot[mid]
        return slot % ts.cols / ts.cols, math.floor(slot / ts.cols) / ts.rows, 1 / ts.cols, 1 / ts.rows
      end
      local function quad(p, uv, shade)
        local b = #verts
        for k = 1, 4 do verts[b + k] = {p[k][1], p[k][2], p[k][3], uv[k][1], uv[k][2], shade} end
        for _, k in ipairs({1, 2, 3, 1, 3, 4}) do idx[#idx + 1] = b + k end
      end
      -- a wall along one block's side, from lo up to hi, a face tile a course of 16. Walls stand .2 out from the block, so
      -- each reaches .2 past both ends to meet the wall round the corner.
      local function wall(ax, az, bx, bz, lo, hi)
        local u0, v0, du, dv = uvOf(face)
        local ex, ez = (bx - ax) / 16 * .2, (bz - az) / 16 * .2
        ax, az, bx, bz = ax - ex, az - ez, bx + ex, bz + ez
        local y = hi
        while y > lo + .01 do
          local y0 = math.max(lo, y - 16)
          local vb = v0 + dv * (y - y0) / 16
          quad({{ax, y0, az}, {bx, y0, bz}, {bx, y, bz}, {ax, y, az}},
            {{u0 + du * .005, vb}, {u0 + du * .995, vb}, {u0 + du * .995, v0}, {u0 + du * .005, v0}}, .78)
          y = y0
        end
      end
      -- the walls of block (lx, ly) of this map, standing hi high, toward every side lower than it
      local function sides(lx, ly, hi, only)
        local X, Z, o = lx * 16, ly * 16, .2
        for i, d in ipairs(DIRS) do
          local wx, wy = mp.at.x + lx + d[1], mp.at.y + ly + d[2]
          if not only or only(lx + d[1], ly + d[2]) then
            local lo = heightAt(wx, wy)
            if lo < hi - .5 then
              if i == 1 then wall(X + 16 + o, Z + 16, X + 16 + o, Z, lo, hi)
              elseif i == 2 then wall(X - o, Z, X - o, Z + 16, lo, hi)
              elseif i == 3 then wall(X, Z + 16 + o, X + 16, Z + 16 + o, lo, hi)
              else wall(X + 16, Z - o, X, Z - o, lo, hi) end
            end
          end
        end
      end
      -- Every block's sides beyond the map, and its north side inside the map too: the mod draws no wall facing north
      -- (Emerald's camera never sees one), so a plateau seen from the north shows the sea under it.
      local function outsideOrNorth(lx, ly, fromY)
        return lx < 0 or ly < 0 or lx >= mp.w or ly >= mp.h or ly < fromY
      end
      -- A block the mod builds (Gen3Blocks: rock, Pacifidlog's rafts) gets its sides beyond the map from the mod itself, in
      -- the mod's own art: Gen3Blocks.append is run again for it with the ground beyond the map standing in as water at
      -- that ground's height, and only the faces on those sides are kept.
      local Blocks, cells = B.V.require('Gen3Blocks'), mp.cells
      local function uvFor(t, mid)
        local slot = t and mid and t.midToSlot[mid]
        if not slot then return end
        local x, y = slot % t.cols, math.floor(slot / t.cols)
        return {{(x + .005) / t.cols, (y + .005) / t.rows}, {(x + .995) / t.cols, (y + .005) / t.rows},
          {(x + .995) / t.cols, (y + .995) / t.rows}, {(x + .005) / t.cols, (y + .995) / t.rows}}
      end
      local beyond = setmetatable({}, {__index = function(_, k)
        local real = cells[k]
        if real then return real end
        local lx, ly = k:match('(-?%d+):(-?%d+)')
        lx, ly = tonumber(lx), tonumber(ly)
        if lx < 0 or ly < 0 or lx >= mp.w or ly >= mp.h then
          return {cx = lx, cy = ly, shape = {kind = 'water'}, base = heightAt(mp.at.x + lx, mp.at.y + ly)}
        end
      end})
      local function modSides(c, open)
        local X, Z = c.cx * 16, c.cy * 16
        Blocks.append(c, beyond, function(v, t, shade)
          local lx, hx, lz, hz, ly, hy = math.huge, -math.huge, math.huge, -math.huge, math.huge, -math.huge
          for k = 1, 4 do
            lx, hx = math.min(lx, v[k][1]), math.max(hx, v[k][1])
            ly, hy = math.min(ly, v[k][2]), math.max(hy, v[k][2])
            lz, hz = math.min(lz, v[k][3]), math.max(hz, v[k][3])
          end
          if hy - ly < .01 then return end
          if (open[1] and lx > X + 13) or (open[2] and hx < X + 3) or (open[3] and lz > Z + 13) or (open[4] and hz < Z + 3) then
            quad(v, t, shade)
          end
        end, uvFor)
      end
      -- Flat ground (Pacifidlog's rafts, low shelves) gets the sides Gen3Scene gives it inside a map: its own tile in bands
      -- of a course, the bottom rows of the tile for a shorter band; a grass plateau 8 or more over the ground beside it
      -- drops as rock (Gen3Blocks.ledgeFaceUV).
      local NO_BAND = {cliff = true, caveWall = true, water = true, pier = true, steps = true, rail = true}
      local function bands(c, open, base)
        local X, Z = c.cx * 16, c.cy * 16
        for i, d in ipairs(DIRS) do if open[i] then
          local low = heightAt(mp.at.x + c.cx + d[1], mp.at.y + c.cy + d[2])
          local uv = uvFor(c.ts, c.mid)
          if low <= base - 8 and Blocks.grassTop(c.ts, c.mid) then uv = Blocks.ledgeFaceUV(c, beyond, uvFor) or uv end
          if uv then
            local ax, az = X + (d[1] > 0 and 16 or 0), Z + (d[2] > 0 and 16 or 0)
            local bx, bz = ax + (d[1] == 0 and 16 or 0), az + (d[2] == 0 and 16 or 0)
            local y = low
            while y < base do
              local rows = math.min(16, base - y)
              local v0, vb = uv[3][2] - (uv[3][2] - uv[1][2]) * rows / 16, uv[3][2]
              quad({{ax, y, az}, {bx, y, bz}, {bx, y + rows, bz}, {ax, y + rows, az}},
                {{uv[1][1], vb}, {uv[2][1], vb}, {uv[2][1], v0}, {uv[1][1], v0}}, .78)
              y = y + rows
            end
          end
        end end
      end
      -- the sides of block (x, y) beyond the map that are lower than h
      local function openBeyond(x, y, h)
        local open, any = {}, false
        for i, d in ipairs(DIRS) do
          local nx, ny = x + d[1], y + d[2]
          if (nx < 0 or ny < 0 or nx >= mp.w or ny >= mp.h) and heightAt(mp.at.x + nx, mp.at.y + ny) < h - .5 then
            open[i], any = true, true
          end
        end
        return any and open
      end
      -- A bank (Gen3Terrain: rock drawn as one sloped surface, Route 126's white rock) takes the height of its edge from
      -- the highest open ground touching it. Where a corner touches raised ground and the rest of the side touches water,
      -- the edge comes down from that height to the sea in 4 units with nothing under it, and the sea shows through. Each
      -- side of a bank toward lower open ground (or the edge of the map) gets a skirt from that ground up to the bank's own
      -- edge, sampled where Gen3Terrain samples it (every 4 units) and in its side tile, shaded as it shades a slope.
      local Terrain, Mass = B.V.require('Gen3Terrain'), B.V.require('Gen3Mass')
      local function skirts(c)
        local s = c.shape
        local uv = uvFor(c.ts, s.side or 121)
        if not uv then return end
        Terrain.cells = cells
        local X, Z, height = c.cx * 16, c.cy * 16, s.height or 32
        local function v(h) return uv[1][2] + (1 - math.max(0, math.min(1, h / height))) * (uv[3][2] - uv[1][2]) end
        for i, d in ipairs(DIRS) do
          local nx, ny = c.cx + d[1], c.cy + d[2]
          local n = cells[nx .. ':' .. ny]
          local outside = nx < 0 or ny < 0 or nx >= mp.w or ny >= mp.h
          local open = outside or (n and n.shape and n.shape.kind ~= 'cliff' and n.shape.kind ~= 'caveWall')
          if open then
            local lo = outside and heightAt(mp.at.x + nx, mp.at.y + ny)
              or (n.shape.kind == 'water' and 0 or (n.floorHigh or n.base or 0))
            local ax, az = X + (d[1] > 0 and 16 or 0), Z + (d[2] > 0 and 16 or 0)
            local ex, ez = d[1] == 0 and 1 or 0, d[2] == 0 and 1 or 0
            for k = 0, 3 do
              local x0, z0, x1, z1 = ax + ex * k * 4, az + ez * k * 4, ax + ex * (k + 1) * 4, az + ez * (k + 1) * 4
              local h0, h1 = Terrain.height(cells, x0, z0, height, s), Terrain.height(cells, x1, z1, height, s)
              if math.max(h0, h1) > lo + .05 then
                local u0 = uv[1][1] + (uv[2][1] - uv[1][1]) * k / 4
                local u1 = uv[1][1] + (uv[2][1] - uv[1][1]) * (k + 1) / 4
                quad({{x0, lo, z0}, {x1, lo, z1}, {x1, math.max(lo, h1), z1}, {x0, math.max(lo, h0), z0}},
                  {{u0, v(lo)}, {u1, v(lo)}, {u1, v(h1)}, {u0, v(h0)}}, .84)
              end
            end
          end
        end
      end
      -- The rest: rock walls, only for ground a course (16 art pixels) or more high
      for y = 0, mp.h - 1 do for x = 0, mp.w - 1 do
        local h = worldH[(mp.at.x + x) .. ':' .. (mp.at.y + y)] or 0
        local c = cells[x .. ':' .. y]
        -- A building's block beside lower ground: Gen3Scene runs the block's own tile (the building's front) down to that
        -- ground, so a building at a cliff's edge (Mossdeep's north shore) shows its front down the cliff to the sea. The
        -- drop below the building's floor is rock.
        if c and (c.civic or c.bldModel) and c.base and c.base >= 16 then
          for i, d in ipairs(DIRS) do
            local n = cells[(x + d[1]) .. ':' .. (y + d[2])]
            local lo = heightAt(mp.at.x + x + d[1], mp.at.y + y + d[2])
            if n and not (n.civic or n.bldModel) and lo < c.base - .5 then
              sides(x, y, c.base, function(lx, ly) return lx == x + d[1] and ly == y + d[2] end)
            end
          end
        end
        local bank = c and c.shape and c.shape.bank and not (c.mass and Mass.usable(c.mass, cells))
        if bank then skirts(c) end
        local own = c and c.shape and h > OPEN_HEIGHT and ((c.blocks and not c.ramp and 'blocks')
          or (not c.blocks and not NO_BAND[c.shape.kind] and not c.stairs and (c.base or 0) == h and 'bands'))
        if own then
          local open = openBeyond(x, y, h)
          if own == 'bands' then
            -- inside the map too, toward lower cliff: Gen3Scene leaves that side to the cliff, which draws nothing above
            -- its own top
            for i, d in ipairs(DIRS) do
              local n = cells[(x + d[1]) .. ':' .. (y + d[2])]
              if n and n.shape and (n.shape.kind == 'cliff' or n.shape.kind == 'caveWall')
                and heightAt(mp.at.x + x + d[1], mp.at.y + y + d[2]) < h - .5 then
                open = open or {}
                open[i] = true
              end
            end
          end
          if open then if own == 'blocks' then modSides(c, open) else bands(c, open, h) end end
          if h >= 16 then sides(x, y, h, function(lx, ly) return ly < y and ly >= 0 end) end
        elseif bank then
          -- closed by its skirts (rock walls up to its height would stand in the air over its slope)
        elseif h >= 16 then
          sides(x, y, h, function(lx, ly) return outsideOrNorth(lx, ly, y) end)
        end
      end end
      -- the terraces this map's edge made: a rock top and walls
      local u0, v0, du, dv = uvOf(top)
      local tuv = {{u0 + du * .005, v0 + dv * .005}, {u0 + du * .995, v0 + dv * .005},
        {u0 + du * .995, v0 + dv * .995}, {u0 + du * .005, v0 + dv * .995}}
      for k, f in pairs(fill) do
        if f.map == mp then
          local wx, wy = k:match('(-?%d+):(-?%d+)')
          local lx, ly = tonumber(wx) - mp.at.x, tonumber(wy) - mp.at.y
          -- the top reaches out to the walls (.2 out) on its lower sides
          local function out(dx, dy) return heightAt(tonumber(wx) + dx, tonumber(wy) + dy) < f.h - .5 and .2 or 0 end
          local x0, x1 = lx * 16 - out(-1, 0), lx * 16 + 16 + out(1, 0)
          local z0, z1 = ly * 16 - out(0, -1), ly * 16 + 16 + out(0, 1)
          quad({{x0, f.h, z0}, {x1, f.h, z0}, {x1, f.h, z1}, {x0, f.h, z1}}, tuv, 1)
          sides(lx, ly, f.h)
        end
      end
      if #verts > 0 then
        local o = mp.out
        local meshName = mp.id .. '-mesh' .. o.n .. '.bin'
        if writeMesh(outRoot .. '/' .. meshName, {v = verts, i = idx}) then
          o.n = o.n + 1
          local img = ts.image
          o.rows[#o.rows + 1] = string.format('  {"mesh": "%s", "image": "%s", "layer": "under", "stride": 6, "height": null}',
            meshName, imageName(type(img) == 'table' and img.data or img))
        end
      end
    end
    writeFile(outRoot .. '/' .. mp.id .. '.json', '[\n' .. table.concat(mp.out.rows, ',\n') .. '\n]\n')
  end
  -- sea.png: the course's most common open-sea metatile (Emerald's ocean water, behaviour 21), for the sea past the maps
  local seaCount, sea = {}, nil
  for id in pairs(placed) do
    local m = HOST.maps[id]
    local behaviors = require('src.core.game3.scripting.interaction_scripts').behaviors[m.pair]
    for y = 0, m.height - 1 do for x = 0, m.width - 1 do
      local mid = m.mid(x, y)
      if behaviors and behaviors[mid] == 21 then
        local k = m.pair .. '#' .. mid
        seaCount[k] = (seaCount[k] or 0) + 1
        if not sea or seaCount[k] > seaCount[sea] then sea = k end
      end
    end end
  end
  -- A picture's moving water: the tileset's picture with its moving metatiles as each later frame has them
  local WATER_FRAMES, moving, laterOf = 8, {}, {}
  local function later(pair)
    if not laterOf[pair] then
      laterOf[pair] = {}
      for f = 1, WATER_FRAMES - 1 do
        laterOf[pair][f] = loadImage(inRoot .. '/atlas/' .. pair .. '-under-' .. f .. '.png')
      end
    end
    return laterOf[pair]
  end
  if sea then
    local pair, mid = sea:match('^(.+)#(%d+)$')
    local ts = require('src.core.game3.tileset_native').get(pair)
    local tile = love.image.newImageData(16, 16)
    tile:paste(ts.imageData, 0, 0, tonumber(mid) % ts.cols * 16, math.floor(tonumber(mid) / ts.cols) * 16, 16, 16)
    writeFile(outRoot .. '/sea.png', tile:encode('png'):getString())
    if #(HOST.atlas(pair).moving) > 0 then
      for f, img in ipairs(later(pair)) do
        tile:paste(img, 0, 0, tonumber(mid) % ts.cols * 16, math.floor(tonumber(mid) / ts.cols) * 16, 16, 16)
        writeFile(outRoot .. '/sea-' .. f .. '.png', tile:encode('png'):getString())
      end
      moving[#moving + 1] = 'sea.png'
    end
  end
  local cells = ffi.new('uint8_t[?]', gw * gh)
  for k = 1, gw * gh do cells[k - 1] = grid[k] end
  writeFile(outRoot .. '/water.bin', ffi.string(ffi.new('int32_t[4]', gx, gy, gw, gh), 16) .. ffi.string(cells, gw * gh))
  for _, img in ipairs(imageList) do writeFile(outRoot .. '/' .. images[img], img:encode('png'):getString()) end
  local pairsDone = {}
  for id in pairs(placed) do
    local pair = HOST.maps[id].pair
    local ts = require('src.core.game3.tileset_native').get(pair)
    local name, mids = images[ts.imageData], HOST.atlas(pair).moving
    if not pairsDone[pair] and name and #mids > 0 then
      pairsDone[pair] = true
      for f, img in ipairs(later(pair)) do
        local moved = ts.imageData:clone()
        for _, mid in ipairs(mids) do
          local x, y = mid % ts.cols * 16, math.floor(mid / ts.cols) * 16
          moved:paste(img, x, y, x, y, 16, 16)
        end
        writeFile(outRoot .. '/' .. name:gsub('%.png$', '-' .. f .. '.png'), moved:encode('png'):getString())
      end
      moving[#moving + 1] = name
    end
  end
  -- water.json: the pictures that have later frames, each beside it as <name>-1.png to -7.png
  writeFile(outRoot .. '/water.json', #moving > 0 and '["' .. table.concat(moving, '", "') .. '"]\n' or '[]\n')
  for _, s in ipairs(notes) do if not s:find('^load ') then print('  ' .. s) end end
  print(string.format('%d pictures, %d models placed %d times', #imageList, modelCount, copies))
end

function love.run()
  return function()
    local ok, err = xpcall(run, debug.traceback, love.arg.parseGameArguments(arg))
    if not ok then io.stderr:write(tostring(err), '\n'); return 1 end
    return 0
  end
end
