// Dust where a figure comes out of a building or goes in: round lumps that burst out low over the ground, swell and melt away.
// INSTANCE_CUSTOM: r = age (0..1, set by PuffRenderer), g = seed of the cloud, b = place of the lump in the ring.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, unshaded, shadows_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

// Progress of shrinking away while zooming out (ViewDetail.cs).
uniform float shrink = -1.0;
uniform vec3 c_dust : source_color;

varying float v_age;
varying vec3 v_n;

void vertex() {
	float age = INSTANCE_CUSTOM.r;
	float seed = INSTANCE_CUSTOM.g;
	vec2 r = hash22(vec2(seed * 613.0, INSTANCE_CUSTOM.b * 251.0));
	float angle = (INSTANCE_CUSTOM.b + seed + (r.x - 0.5) * 0.12) * 6.2832;
	float burst = 1.0 - (1.0 - age) * (1.0 - age);
	float grow = mix(0.45, 1.15, burst) * mix(0.75, 1.2, r.y) * (1.0 - 0.55 * smoothstep(0.55, 1.0, age)) * kept(shrink, seed);
	vec3 way = vec3(cos(angle), 0.0, sin(angle)) * mix(0.04, 0.20, burst);
	way.y = 0.05 + (0.05 + 0.09 * r.y) * age;
	VERTEX = VERTEX * grow + way;
	v_age = age;
	v_n = NORMAL;
}

void fragment() {
	float lit = clamp(v_n.y * 0.5 + 0.5, 0.0, 1.0);
	ALBEDO = c_dust * mix(vec3(0.70, 0.68, 0.70), vec3(1.0), lit) * air_tint * (1.0 + air_flash);
	float rim = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	ALPHA = (1.0 - smoothstep(0.45, 1.0, v_age)) * smoothstep(0.02, 0.45, rim) * 0.9;
}
