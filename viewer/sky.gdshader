// The course's sky: Emerald's sky blue overhead fading to a pale horizon, the sun as a soft disc where the light comes from,
// and flat stylised clouds from layered noise, moving slowly.
shader_type sky;

uniform vec3 top_color = vec3(0.35, 0.62, 0.93);
uniform vec3 horizon_color = vec3(0.70, 0.84, 0.96);
uniform float cloud_cover = 0.48;
uniform float cloud_speed = 0.004;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), u.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), u.x), u.y);
}
float fbm(vec2 p) {
	float v = 0.0, a = 0.5;
	for (int k = 0; k < 5; k++) { v += a * noise(p); p *= 2.03; a *= 0.5; }
	return v;
}

void sky() {
	float up = clamp(EYEDIR.y, 0.0, 1.0);
	vec3 col = mix(horizon_color, top_color, pow(up, 0.6));
	// The sun: the first directional light
	if (LIGHT0_ENABLED) {
		float d = dot(EYEDIR, LIGHT0_DIRECTION);
		col += vec3(1.0, 0.95, 0.8) * smoothstep(0.9990, 0.9996, d) * 1.5;
		col += vec3(1.0, 0.9, 0.7) * pow(max(d, 0.0), 64.0) * 0.35;
	}
	// Clouds on a flat layer high above, thinning toward the horizon
	if (EYEDIR.y > 0.0) {
		vec2 p = EYEDIR.xz / (EYEDIR.y + 0.08) * 1.6 + vec2(TIME * cloud_speed, 0.0);
		float n = fbm(p);
		float c = smoothstep(cloud_cover, cloud_cover + 0.18, n) * smoothstep(0.0, 0.25, EYEDIR.y);
		vec3 cloud = mix(vec3(0.82, 0.86, 0.92), vec3(1.0), smoothstep(cloud_cover, cloud_cover + 0.3, fbm(p + 0.07)));
		col = mix(col, cloud, c * 0.92);
	}
	COLOR = col;
}
