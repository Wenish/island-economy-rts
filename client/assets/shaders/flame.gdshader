// Fire on buildings, ships and camp fires: round painted lumps that are born in the embers, rise, draw together and shrink away.
// Nothing is rooted and nothing bends, so it never looks like an arm. The mesh comes from EffectMeshes.Blaze: NORMAL = direction on the
// lump, VERTEX - NORMAL * size = foot of the fire, UV = place of the lump (0..1), seed of the fire, UV2 = size of the fire, kind of lump
// (0 embers, 1 flame, 2 spark). Opaque, so it needs no sorting against the smoke.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, unshaded, shadows_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

uniform vec3 c_core : source_color;
uniform vec3 c_body : source_color;
uniform vec3 c_tip : source_color;

varying float v_heat;
varying float v_side;
varying vec3 v_place;

void vertex() {
	float place = UV.x;
	float seed = UV.y;
	float size = UV2.x;
	vec3 n = NORMAL;
	vec3 foot = VERTEX - n * size;
	// The same breeze for every building, however it is turned.
	vec3 wind = inverse(mat3(MODEL_MATRIX)) * vec3(0.62, 0.0, -0.30) * length(MODEL_MATRIX[1].xyz);

	if (UV2.y < 0.5) {
		// Embers: wide and flat, they only breathe.
		float breath = 1.0 + 0.07 * sin(TIME * 2.3 + (seed + place) * 40.0);
		float angle = (place + seed) * 6.2832;
		vec3 at = vec3(cos(angle), 0.0, sin(angle)) * 0.13 * size;
		VERTEX = foot + at + n * vec3(0.31, 0.15, 0.31) * size * breath;
		v_heat = 1.0;
	} else {
		bool spark = UV2.y > 1.5;
		// Every lump draws new random values each time it starts.
		float rate = (spark ? 0.55 : 0.80) * mix(0.85, 1.15, hash12(vec2(seed * 913.0, 3.0)));
		float run = TIME * rate + place + seed * 7.0;
		float cycle = floor(run);
		float age = run - cycle;
		vec2 key = vec2(place * 251.0 + cycle * 17.0, seed * 613.0);
		vec2 r1 = hash22(key);
		vec2 r2 = hash22(key + 41.7);
		float angle = (place + r1.x * 0.35 + cycle * 0.381) * 6.2832;
		vec3 out_dir = vec3(cos(angle), 0.0, sin(angle));
		if (spark) {
			float fly = 1.0 - (1.0 - age) * (1.0 - age);
			vec3 at = out_dir * mix(0.08, 0.34, age * r2.x) + vec3(0.0, mix(0.35, 1.75, fly) * mix(0.8, 1.15, r1.y), 0.0) + wind * age * age * 0.55;
			VERTEX = foot + at * size + n * 0.042 * size * smoothstep(0.0, 0.25, age) * (1.0 - smoothstep(0.55, 1.0, age));
			v_heat = mix(1.0, 0.55, age);
		} else {
			// Wide at the foot, drawn together at the top: the fire as a whole becomes the flame.
			float radius = mix(0.19, 0.27, r2.x) * smoothstep(-0.30, 0.20, age) * (1.0 - age * age);
			vec3 at = out_dir * 0.21 * (1.0 - 0.80 * age) + vec3(0.0, 0.02 + age * mix(0.80, 1.25, r1.y), 0.0) + wind * age * age * 0.26;
			// From a ball to a drop with its point upwards.
			float drop = smoothstep(-0.15, 0.55, age);
			float up = max(n.y, 0.0);
			vec3 shape = n;
			shape.xz *= 1.0 - 0.62 * drop * up * up;
			shape.y *= 1.0 + drop * mix(0.35, 1.55, up);
			VERTEX = foot + (at + shape * radius) * size;
			// Mostly the height in the fire, so that the lumps melt into one body.
			v_heat = 1.02 - (VERTEX.y - foot.y) / size * 0.62 - age * 0.32;
		}
	}
	// How far beside the middle of the fire, as the camera sees it.
	v_side = (MODELVIEW_MATRIX * vec4(VERTEX - foot, 0.0)).x / (size * length(MODEL_MATRIX[1].xyz));
	v_place = (VERTEX - foot) / size + seed * 31.0 - vec3(0.0, TIME * 0.5, 0.0);
}

void fragment() {
	float facing = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	float dab = vnoise3(v_place * 4.5) - 0.5;
	// A yellow heart low in the middle, orange around it, red at the tips. Soft steps like strokes of a brush.
	float heat = v_heat - min(v_side * v_side * 5.5, 0.50) + (facing - 0.7) * 0.22 + dab * 0.20;
	vec3 c = mix(c_tip, c_body, smoothstep(0.24, 0.46, heat));
	ALBEDO = mix(c, c_core, smoothstep(0.68, 0.94, heat));
}
