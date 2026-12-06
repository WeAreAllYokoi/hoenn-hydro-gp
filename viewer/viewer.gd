extends Node3D
# Course viewer (development): draws what CourseBuilder exported for the course's maps and saves pictures from set cameras.
# Run: godot --path viewer -- <export folder> <course-maps.json> <shots folder> <cameras.json> [map id...]
# course-maps.json places each map (x, y in blocks); with no map ids, every map in it is drawn.
# One unit = one art pixel (16 per block), as the voxel mod builds it; y is up, z runs south.

var folder := ""
var shots := ""
var cam: Camera3D
var textures := {}
var models := {}
var foliage: Shader = preload("res://foliage.gdshader")
var waterfall: Shader = preload("res://waterfall.gdshader")
var race: Node3D = null

func _ready() -> void:
	var args := OS.get_cmdline_user_args()
	folder = args[0]; shots = args[2]
	var placed: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(args[1]))
	var ids: Array = args.slice(4) if args.size() > 4 else placed.keys()
	var t0 := Time.get_ticks_msec()
	for id in ids:
		var at: Array = placed[id]
		var node := Node3D.new(); node.position = Vector3(at[0] * 16.0, 0, at[1] * 16.0); add_child(node)
		var manifest: Array = JSON.parse_string(FileAccess.get_file_as_string(folder.path_join(id + ".json")))
		# Layers left out. The canopy layer is the flat edge of crowns over walkable paths, cut for the mod's camera looking
		# north; from the race's free camera those pieces float, and the tree models already make whole crowns.
		# COURSE_HIDE replaces the list (development), e.g. "leaves" or "none".
		var hide := OS.get_environment("COURSE_HIDE").split(",", false) if OS.get_environment("COURSE_HIDE") != "" else PackedStringArray(["canopy"])
		for item in manifest:
			if not hide.has(item["layer"]):
				node.add_child(_scenery(item) if item.has("scenery") else _draw(item))
	print("loaded %d maps in %d ms" % [ids.size(), Time.get_ticks_msec() - t0])
	_world()
	cam = Camera3D.new(); cam.fov = 50; cam.near = 4.0; cam.far = 30000.0; add_child(cam)
	# COURSE_RACE=drive (the keyboard or a controller; the README lists the keys) or pilot (the race's test pilot drives):
	# the race test instead of the set cameras.
	var mode := OS.get_environment("COURSE_RACE")
	# royale or royale-pilot: the battle royale's test (RoyaleView.cs lists its settings)
	if mode.begins_with("royale"):
		race = load("res://RoyaleView.cs").new(); add_child(race); race.Begin(folder, cam, mode == "royale-pilot"); return
	if mode != "":
		race = load("res://Race.cs").new()
		add_child(race)
		race.Shots = shots
		var start_camera := OS.get_environment("COURSE_CAMERA")
		if start_camera != "":
			race.CameraMode = int(start_camera)
		race.Begin(folder, args[1].get_base_dir().path_join("rings.json"), cam, mode == "pilot")
		return
	_shoot(JSON.parse_string(FileAccess.get_file_as_string(args[3])))

# The scenery (course builder's scenery.lua): one model at many places, each [x, y, z, height, degrees about y] in the
# map's units. The model is loaded once; every mesh in it is drawn at all the places at once (a MultiMesh), scaled so the
# whole model stands that tall.
var scenery_models := {}
func _scenery(item: Dictionary) -> Node3D:
	var root := Node3D.new()
	var path: String = folder.path_join(item["scenery"])
	if not scenery_models.has(path):
		var doc := GLTFDocument.new()
		var st := GLTFState.new()
		var parts := []
		var box := AABB()
		if doc.append_from_file(path, st) == OK:
			var scene: Node3D = doc.generate_scene(st)
			for m in scene.find_children("*", "MeshInstance3D", true, false):
				# the mesh's place in the model, from the model's root
				var t := Transform3D.IDENTITY
				var n: Node = m
				while n != scene:
					t = (n as Node3D).transform * t
					n = n.get_parent()
				var mesh: Mesh = (m as MeshInstance3D).mesh
				parts.append([mesh, t])
				var b: AABB = t * mesh.get_aabb()
				box = b if parts.size() == 1 else box.merge(b)
			scene.free()
		else:
			push_error("can't load scenery " + path)
		scenery_models[path] = [parts, box]
	var parts: Array = scenery_models[path][0]
	var height: float = max(0.01, (scenery_models[path][1] as AABB).size.y)
	var places: Array = item["places"]
	for part in parts:
		var mm := MultiMesh.new()
		mm.transform_format = MultiMesh.TRANSFORM_3D
		mm.mesh = part[0]
		mm.instance_count = places.size()
		for k in places.size():
			var p: Array = places[k]
			var at := Transform3D(Basis(Vector3.UP, deg_to_rad(p[4])).scaled(Vector3.ONE * (p[3] / height)), Vector3(p[0], p[1], p[2]))
			mm.set_instance_transform(k, at * (part[1] as Transform3D))
		var mmi := MultiMeshInstance3D.new()
		mmi.multimesh = mm
		root.add_child(mmi)
	return root

func _process(_delta: float) -> void:
	# Driving, the run stops when the clock runs out (Enter starts again); the pilot's recording closes the window.
	if race != null and race.Done and OS.get_environment("COURSE_RACE") == "pilot":
		print("race over at frame %d" % race.Frame)
		get_tree().quit()

func _texture(img_name: String) -> Texture2D:
	if not textures.has(img_name):
		textures[img_name] = ImageTexture.create_from_image(Image.load_from_file(folder.path_join(img_name)))
	return textures[img_name]

# A mesh file: int32 vertex count, int32 index count, float32 vertices (x, y, z, u, v, shade[, anchor x, y, z]),
# int32 indices.
func _array_mesh(file: String, stride: int) -> ArrayMesh:
	var f := FileAccess.open(folder.path_join(file), FileAccess.READ)
	var nv := f.get_32(); var ni := f.get_32()
	var floats := f.get_buffer(nv * stride * 4).to_float32_array()
	var ints := f.get_buffer(ni * 4).to_int32_array()
	var pos := PackedVector3Array(); var uv := PackedVector2Array(); var col := PackedColorArray()
	var anchor := PackedFloat32Array()
	pos.resize(nv); uv.resize(nv); col.resize(nv)
	if stride == 9: anchor.resize(nv * 3)
	for k in nv:
		var b := k * stride
		pos[k] = Vector3(floats[b], floats[b + 1], floats[b + 2])
		uv[k] = Vector2(floats[b + 3], floats[b + 4])
		var s := floats[b + 5]
		col[k] = Color(s, s, s)
		if stride == 9:
			anchor[k * 3] = floats[b + 6]; anchor[k * 3 + 1] = floats[b + 7]; anchor[k * 3 + 2] = floats[b + 8]
	var arrays := []; arrays.resize(Mesh.ARRAY_MAX)
	arrays[Mesh.ARRAY_VERTEX] = pos; arrays[Mesh.ARRAY_TEX_UV] = uv; arrays[Mesh.ARRAY_COLOR] = col
	arrays[Mesh.ARRAY_INDEX] = ints
	var flags := 0
	if stride == 9:
		# The foliage anchor (the mod's VertexCanopy), for foliage.gdshader
		arrays[Mesh.ARRAY_CUSTOM0] = anchor
		flags = Mesh.ARRAY_CUSTOM_RGB_FLOAT << Mesh.ARRAY_FORMAT_CUSTOM0_SHIFT
	var am := ArrayMesh.new(); am.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays, [], {}, flags)
	return am

func _material(item: Dictionary) -> Material:
	if item["layer"] == "waterfall":
		# The fall's art runs down its walls (CUSTOM0: the tile's corner and height)
		var w := ShaderMaterial.new(); w.shader = waterfall
		w.set_shader_parameter("art", _texture(item["image"]))
		return w
	if int(item["stride"]) == 9:
		# Foliage turns to face the camera, as in the mod
		var f := ShaderMaterial.new(); f.shader = foliage
		f.set_shader_parameter("art", _texture(item["image"]))
		return f
	var m := StandardMaterial3D.new()
	m.albedo_texture = _texture(item["image"])
	m.texture_filter = BaseMaterial3D.TEXTURE_FILTER_NEAREST
	m.vertex_color_use_as_albedo = true
	# The mod's quads wind the other way from Godot's front faces; draw both sides as it does.
	m.cull_mode = BaseMaterial3D.CULL_DISABLED
	m.roughness = 1.0
	if item["layer"] != "under" and item["layer"] != "water":
		m.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA_SCISSOR
		m.alpha_scissor_threshold = 0.5
	return m

func _draw(item: Dictionary) -> GeometryInstance3D:
	if item.has("model"):
		# One model at many places: a MultiMesh, the model loaded once for the whole course.
		var key: String = item["model"]
		if not models.has(key):
			models[key] = _array_mesh(key, int(item["stride"]))
		var f := FileAccess.open(folder.path_join(item["instances"]), FileAccess.READ)
		var n := f.get_32()
		var p := f.get_buffer(n * 12).to_float32_array()
		var mm := MultiMesh.new(); mm.transform_format = MultiMesh.TRANSFORM_3D; mm.mesh = models[key]
		mm.instance_count = n
		for k in n:
			mm.set_instance_transform(k, Transform3D(Basis(), Vector3(p[k * 3], p[k * 3 + 1], p[k * 3 + 2])))
		var mmi := MultiMeshInstance3D.new(); mmi.multimesh = mm; mmi.material_override = _material(item)
		return mmi
	var mi := MeshInstance3D.new()
	mi.mesh = _array_mesh(item["mesh"], int(item["stride"]))
	mi.material_override = _material(item)
	return mi

func _world() -> void:
	var env := Environment.new()
	# The sky (sky.gdshader); the distance haze touches it only lightly, so far islands fade but the clouds stay
	var sky_material := ShaderMaterial.new(); sky_material.shader = load("res://sky.gdshader")
	var sky := Sky.new(); sky.sky_material = sky_material
	env.background_mode = Environment.BG_SKY; env.sky = sky; env.fog_sky_affect = 0.15
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = Color(1, 1, 1); env.ambient_light_energy = 0.7
	# COURSE_FOG=0 turns the distance haze off (development: the overhead render the minimap mockup is made from)
	env.fog_enabled = OS.get_environment("COURSE_FOG") != "0"; env.fog_light_color = Color8(170, 210, 245); env.fog_density = 0.00005
	var we := WorldEnvironment.new(); we.environment = env; add_child(we)
	var sun := DirectionalLight3D.new(); sun.light_energy = 0.55; sun.shadow_enabled = true
	sun.directional_shadow_max_distance = 1500.0
	add_child(sun); sun.rotation_degrees = Vector3(-55, -30, 0)
	# Past the built maps the sea goes on to the horizon: one plane in Emerald's open-sea blue, just under the water.
	# Built like the maps' meshes (white vertex colour, no normals) so the light treats it exactly as it treats their water.
	var size := 80000.0
	var c := Vector3(10880, -0.5, 2880)
	var arrays := []; arrays.resize(Mesh.ARRAY_MAX)
	arrays[Mesh.ARRAY_VERTEX] = PackedVector3Array([c + Vector3(-size / 2, 0, -size / 2), c + Vector3(size / 2, 0, -size / 2),
		c + Vector3(size / 2, 0, size / 2), c + Vector3(-size / 2, 0, size / 2)])
	# One metatile a block (16 units); centred on a block corner, so its tiles meet the maps' tiles edge to edge
	var t := size / 16.0
	arrays[Mesh.ARRAY_TEX_UV] = PackedVector2Array([Vector2(0, 0), Vector2(t, 0), Vector2(t, t), Vector2(0, t)])
	arrays[Mesh.ARRAY_COLOR] = PackedColorArray([Color.WHITE, Color.WHITE, Color.WHITE, Color.WHITE])
	arrays[Mesh.ARRAY_INDEX] = PackedInt32Array([0, 1, 2, 0, 2, 3])
	var am := ArrayMesh.new(); am.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays)
	var sea := MeshInstance3D.new(); sea.mesh = am
	# It wears the course's own open-sea metatile (sea.png), with the maps' water material
	var sm := _material({"image": "sea.png", "layer": "water", "stride": 6}) as StandardMaterial3D
	sm.texture_repeat = true
	sea.material_override = sm; add_child(sea)
	# COURSE_HOLES=<tops.png>,<corner x>,<corner y> (development): the sea shows magenta where it's seen through the ground
	if OS.get_environment("COURSE_HOLES") != "":
		var h := OS.get_environment("COURSE_HOLES").split(",")
		var hm := ShaderMaterial.new(); hm.shader = load("res://holes.gdshader")
		hm.set_shader_parameter("tops", ImageTexture.create_from_image(Image.load_from_file(h[0])))
		hm.set_shader_parameter("corner", Vector2(float(h[1]), float(h[2])))
		sea.material_override = hm

func _shoot(cams: Array) -> void:
	for c in cams:
		cam.position = Vector3(c["pos"][0], c["pos"][1], c["pos"][2])
		cam.look_at(Vector3(c["look"][0], c["look"][1], c["look"][2]), Vector3.UP)
		# "wait": seconds to let animations run before the shot (development: frames of a moving waterfall)
		if c.has("wait"):
			await get_tree().create_timer(float(c["wait"])).timeout
		for k in 30:
			await RenderingServer.frame_post_draw
		get_viewport().get_texture().get_image().save_png(shots.path_join(c["name"] + ".png"))
	get_tree().quit()
