// Waterfalls: the fall's own art runs down the wall. CUSTOM0 is the tile's top-left corner in the picture and its height
// (x = u, y = v, z = tile height, 0 for the lip), so each course's art scrolls within its own tile and stays seamless.
shader_type spatial;
render_mode cull_disabled;

uniform sampler2D art : source_color, filter_nearest;
// Tiles a second the water falls
uniform float speed = 1.5;

varying vec3 tile;

void vertex() {
	tile = CUSTOM0.xyz;
}

void fragment() {
	// a tile height of 0 is the fall's lip, which stays still
	float v = tile.z > 0.0 ? tile.y + fract((UV.y - tile.y) / tile.z - TIME * speed) * tile.z : UV.y;
	vec4 c = texture(art, vec2(UV.x, v));
	ALBEDO = c.rgb * COLOR.rgb;
	ROUGHNESS = 1.0;
}
