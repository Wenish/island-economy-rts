// Fog, drifting clouds and their shadows (DD-117): one pass over the whole picture that finds the place behind every pixel in the depth
// buffer. Fog lies on the sea and the lowland, summits stand out. Drawn above smoke and wakes and below marks, grid and borders, so
// everything a player has to read stays clear. Hidden in clear weather (Atmosphere.cs).
shader_type spatial;
render_mode blend_premul_alpha, depth_draw_never, depth_test_disabled, cull_disabled, unshaded, shadows_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

uniform sampler2D depth_map : hint_depth_texture, filter_nearest, repeat_disable;
uniform float sea_level = -0.45;
uniform float fog = 0.0;
uniform float cloud = 0.0;
// Low quality: one layer of banks, no cloud shadows.
uniform bool simple = false;

void vertex() {
	POSITION = vec4(VERTEX.xy * 2.0, 1.0, 1.0);
}

void fragment() {
	vec4 behind = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, textureLod(depth_map, SCREEN_UV, 0.0).r, 1.0);
	vec3 world = (INV_VIEW_MATRIX * vec4(behind.xyz / behind.w, 1.0)).xyz;
	vec3 ahead = -INV_VIEW_MATRIX[2].xyz;
	// The sea is transparent and not in the depth buffer.
	if (world.y < sea_level) world += ahead * ((sea_level - world.y) / ahead.y);
	vec2 p = world.xz;
	vec2 drift = vec2(0.62, -0.30) * air_wind_time;

	float veil = 0.0;
	vec3 colour = vec3(0.0);
	if (fog > 0.0) {
		float broad = soft_noise(p * 0.052 - drift * 0.018);
		// Banks lean on what stands in them: the noise is read a little higher up.
		float banks = simple ? broad : broad * 0.62 + soft_noise(vec2(p.x + p.y, (p.y - p.x) * 1.9) * 0.105 + vec2(world.y * 0.35) - drift * 0.05) * 0.38;
		float low = 1.0 - smoothstep(0.9, 4.6, world.y + (banks - 0.5) * 2.0);
		float over_sea = 1.0 - smoothstep(sea_level + 0.1, 0.6, world.y);
		// Farther away means more air in between.
		float far = clamp(dot(p - air_view.xy, -vec2(sin(air_view.z), cos(air_view.z))) / air_view.w * 0.5 + 0.5, 0.0, 1.0);
		float thick = mix(0.10, 0.34, far) + smoothstep(0.38, 0.62, banks) * mix(0.42, 0.52, over_sea);
		// Thinner over the land, where the player has to see what is built.
		veil = clamp(thick * low * mix(0.72, 1.0, over_sea), 0.0, 0.84) * fog;
		// Lit crests, cooler hollows, and a warm glow where lamps burn in it.
		colour = sky_at(p) * mix(0.78, 1.16, smoothstep(0.35, 0.70, banks));
		colour += lamp_light(vec3(p.x, 0.6, p.y)) * 0.30;
	}
	float shade = 0.0;
	if (cloud > 0.0 && !simple) {
		float heaps = soft_noise(p * 0.034 - drift * 0.030 + 40.0);
		shade = smoothstep(0.40, 0.66, heaps) * 0.36 * cloud * (1.0 - air_flash * 0.8);
	}
	ALBEDO = colour * veil;
	ALPHA = 1.0 - (1.0 - veil) * (1.0 - shade);
}
