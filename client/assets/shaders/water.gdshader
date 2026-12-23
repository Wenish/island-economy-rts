// Painted sea: deep blue, turquoise shelf, foam line on the shore, sparse brush strokes for waves.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, specular_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

uniform vec2 map_size = vec2(1.0);
uniform sampler2D coast_map : filter_linear, repeat_disable, hint_default_black;
uniform vec3 c_deep : source_color;
uniform vec3 c_mid : source_color;
uniform vec3 c_shallow : source_color;
uniform vec3 c_stroke : source_color;
uniform vec3 c_foam : source_color;
uniform vec3 c_river : source_color;

uniform sampler2D depth_map : hint_depth_texture, filter_nearest, repeat_disable;

varying vec3 v_world;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

// Thin broken strokes along the crests of drifting noise.
float strokes(vec2 p, float t, float scale, float width) {
	vec2 q = mat2(vec2(0.82, 0.57), vec2(-0.57, 0.82)) * p * scale;
	q.x *= 0.42;
	q += vec2(t * 0.05, t * 0.16);
	float warp = vnoise(q * 0.8 + 3.0) * 1.7;
	float n = vnoise(q + vec2(warp, warp * 0.6 + t * 0.03));
	float line = 1.0 - smoothstep(0.0, width, abs(n - 0.5));
	float group = smoothstep(0.62, 0.82, vnoise(q * 0.37 + vec2(-t * 0.02, 9.0)));
	float broken = smoothstep(0.30, 0.62, vnoise(q * vec2(1.9, 5.0) + 21.0));
	return line * group * broken;
}

void fragment() {
	vec2 p = v_world.xz;
	float px = max(length(dFdx(p)), length(dFdy(p)));
	vec4 smooth_coast = texture_cubic(coast_map, p / map_size, map_size);
	vec4 coast = mix(smooth_coast, textureLod(coast_map, tile_uv(p / map_size, map_size), 0.0), TILE_SHAPE);
	// Beyond the map edge the last texel continues and the sea gets deeper, so no seam shows.
	float beyond = length(max(max(-p, p - map_size), vec2(0.0)));
	float inside = 1.0 - smoothstep(0.0, 1.0, beyond);
	float shore = coast.r * inside;
	float dist = min(smooth_coast.g * 12.0 + beyond, 12.0);
	float inland = coast.b * inside;
	float wob = wobble(p);
	float t = shore + wob * 0.06 * 4.0 * shore * (1.0 - shore);
	float off = smooth_coast.r * inside; // even slope, for everything that keeps a distance from the shore

	float broad = fbm(p * 0.06 + vec2(TIME * 0.008, 0.0));
	float wavy = dist + (broad - 0.5) * 2.6 + (vnoise(p * 0.55) - 0.5) * 0.9;
	vec3 c = mix(c_mid, c_deep, smoothstep(3.0, 8.5, wavy));
	c *= 0.90 + 0.20 * fbm(p * 0.21 + vec2(-TIME * 0.015, TIME * 0.01));
	c = mix(c_shallow, c, smoothstep(0.5, 3.1, wavy));
	float river = smoothstep(0.10, 0.45, inland) * smoothstep(0.35, 0.75, shore);
	c = mix(c, c_river * (0.92 + 0.18 * vnoise(p * 1.6 + vec2(TIME * 0.12, TIME * 0.09))), river);

	float open_sea = smoothstep(0.8, 2.4, dist) * (1.0 - river);
	float s = strokes(p, TIME, 0.75, 0.05 + px * 0.6) * 0.75 + strokes(p + 40.0, TIME * 1.2, 1.7, 0.07 + px * 0.9) * 0.40 * resolved(px, 0.30);
	s *= mix(1.0, 0.38, smoothstep(0.035, 0.09, px)); // calm from far away
	c = mix(c, c_stroke, s * open_sea * 0.50);
	c = mix(c, c * 1.16, strokes(p.yx + 11.0, TIME * 0.7, 0.32, 0.12) * open_sea);

	// Thresholds of t belong to TerrainField.ShoreFrom / ShoreTo (water line at about 0.61).
	// Foam: a solid lip at the waterline and one ring that washes in.
	float lap = 0.5 + 0.5 * sin(TIME * 0.9 + vnoise(p * 0.35) * 9.0);
	float ragged = (vnoise(p * 4.3 + TIME * 0.15) - 0.5) * 0.12;
	float lip = smoothstep(0.36, 0.46, t + ragged) * (1.0 - river);
	float ring_at = mix(0.14, 0.36, lap);
	float ring = smoothstep(0.045, 0.0, abs(off + ragged * 0.9 - ring_at)) * smoothstep(0.0, 0.45, lap) * smoothstep(0.42, 0.58, vnoise(p * 1.9 + 5.0));
	c = mix(c, c_foam, clamp(lip * 0.92 + ring * 0.60 * (1.0 - river), 0.0, 1.0));
	float bank_foam = river * smoothstep(0.62, 0.55, inland + wob * 0.05 + ragged * 0.6) * 0.45;
	c = mix(c, c_foam, bank_foam);

	// Foam collar around everything that stands or floats in the water (rocks, piles, hulls).
	vec4 behind = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, textureLod(depth_map, SCREEN_UV, 0.0).r, 1.0);
	float below = -(INV_VIEW_MATRIX * vec4(behind.xyz / behind.w, 1.0)).y;
	float collar = smoothstep(0.13 + ragged * 0.5, 0.05, below) * step(0.0, below) * smoothstep(0.46, 0.30, t) * (1.0 - river);
	c = mix(c, c_foam, collar * 0.75);

	ALBEDO = c;
	ROUGHNESS = 1.0;
	// The sandy shelf shines through close to the shore.
	ALPHA = mix(mix(0.78, 1.0, smoothstep(0.3, 2.4, dist)), 0.90, river);
	ALPHA = max(ALPHA, max(lip, collar));
}

void light() {
	DIFFUSE_LIGHT += clamp(dot(NORMAL, LIGHT), 0.0, 1.0) * mix(0.45, 1.0, ATTENUATION) * LIGHT_COLOR / PI;
}
