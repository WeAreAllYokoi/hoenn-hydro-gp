// Development check for see-through ground (COURSE_HOLES): the open sea, painted magenta wherever the line from the camera
// to it passed underneath the course's ground on the way, which only a hole lets the camera see.
shader_type spatial;
render_mode unshaded;

uniform sampler2D tops : filter_nearest; // one pixel a block: red * 256 + green = the ground's top in 1/4 units
uniform vec2 corner;                     // the picture's top left block
varying vec3 world;

void vertex() { world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }

float top_at(vec2 p) {
	ivec2 b = ivec2(floor(p / 16.0) - corner);
	ivec2 size = textureSize(tops, 0);
	if (b.x < 0 || b.y < 0 || b.x >= size.x || b.y >= size.y) return 0.0;
	vec3 c = texelFetch(tops, b, 0).rgb * 255.0;
	return (c.r * 256.0 + c.g) / 4.0;
}

void fragment() {
	vec3 from = CAMERA_POSITION_WORLD, to = world;
	float len = distance(from.xz, to.xz);
	bool hole = false;
	// every 2 units along the way, leaving out the last block before the sea
	for (float d = 0.0; d < len - 16.0 && d < 8000.0; d += 2.0) {
		vec3 p = mix(from, to, d / len);
		if (p.y < top_at(p.xz) - 4.0) { hole = true; break; }
	}
	ALBEDO = hole ? vec3(1.0, 0.0, 1.0) : vec3(0.25, 0.4, 0.85);
}
