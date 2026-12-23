extends Node3D
# Course viewer (development): draws what the setup built for the course and saves pictures from set cameras, or runs the race's or the
# battle royale's test drive.
# Run: godot --path viewer -- <course folder> <course-maps.json> <shots folder> <cameras.json or none>
# course-maps.json places each map (x, y in blocks). One unit is one art pixel (16 a block); y is up, z runs south.
# COURSE_RACE: drive or pilot for the race (RaceDrive.cs), royale or royale-pilot for the battle royale (RoyaleView.cs).

func _ready() -> void:
	var args := OS.get_cmdline_user_args()
	var mode := OS.get_environment("COURSE_RACE")
	if mode == "drive" or mode == "pilot":
		var race: Node3D = load("res://RaceDrive.cs").new()
		add_child(race)
		race.Begin(args[0], args[1], args[2], mode == "pilot")
		return
	var course: Node3D = load("res://Course.cs").new()
	add_child(course)
	course.Begin(args[0], args[1])
	var cam := Camera3D.new(); cam.fov = 50; cam.near = 4.0; cam.far = 30000.0; add_child(cam)
	if mode.begins_with("royale"):
		var royale: Node3D = load("res://RoyaleView.cs").new()
		add_child(royale)
		royale.Begin(args[0], cam, mode == "royale-pilot")
		return
	_shoot(cam, args[2], JSON.parse_string(FileAccess.get_file_as_string(args[3])))

# Each camera: pos, look and name, and "wait", seconds to let animations run first
func _shoot(cam: Camera3D, shots: String, cams: Array) -> void:
	for c in cams:
		cam.position = Vector3(c["pos"][0], c["pos"][1], c["pos"][2])
		cam.look_at(Vector3(c["look"][0], c["look"][1], c["look"][2]), Vector3.UP)
		if c.has("wait"):
			await get_tree().create_timer(float(c["wait"])).timeout
		for k in 30:
			await RenderingServer.frame_post_draw
		get_viewport().get_texture().get_image().save_png(shots.path_join(c["name"] + ".png"))
	get_tree().quit()
