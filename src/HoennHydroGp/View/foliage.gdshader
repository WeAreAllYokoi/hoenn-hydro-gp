// Foliage cards (flowers, leaves, tree crowns): turned to face the camera around their anchor, yaw only, as the voxel
// mod's CanopyBillboard.lua does when its camera is free (canopyFacing). CUSTOM0 is the mod's VertexCanopy: the anchor's
// x, z and y in the mesh's own space, y negative for a trunk, 0 for ordinary geometry.
shader_type spatial;
render_mode cull_disabled;

uniform sampler2D art : source_color, filter_nearest;

void vertex() {
	vec3 can = CUSTOM0.xyz;
	if (abs(can.z) > 0.0001) {
		vec3 anchor = vec3(can.x, abs(can.z), can.y);
		// The camera in the mesh's own space (MODELVIEW_MATRIX includes a MultiMesh instance's place)
		vec3 eye = (inverse(MODELVIEW_MATRIX) * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
		vec3 toward = vec3(eye.x - anchor.x, 0.0, eye.z - anchor.z);
		if (dot(toward, toward) < 0.0001) toward = vec3(0.0, 0.0, 1.0);
		vec3 forward = normalize(toward);
		if (can.z < 0.0) {
			// A trunk stays where it is; only wood above the leaves' anchor goes behind the leaf card
			if (VERTEX.y > anchor.y) {
				VERTEX -= forward * max(0.0, dot(VERTEX - anchor, forward) + 0.35);
			}
		} else {
			vec3 right = normalize(vec3(forward.z, 0.0, -forward.x));
			vec3 d = VERTEX - anchor;
			VERTEX = anchor + right * d.x + vec3(0.0, d.y, 0.0) + forward * d.z;
		}
	}
}

void fragment() {
	vec4 c = texture(art, UV);
	ALBEDO = c.rgb * COLOR.rgb;
	ALPHA = c.a;
	ALPHA_SCISSOR_THRESHOLD = 0.5;
	ROUGHNESS = 1.0;
}
