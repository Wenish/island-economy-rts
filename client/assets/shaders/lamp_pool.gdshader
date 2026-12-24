// Light of a ship's stern lantern (DD-117), two planes in one mesh around the lantern. UV2.x = 0: its reflection, short strokes on the
// water that run from the ship towards the eye like the path of the moon. UV2.x = 1: the glow around the lantern, facing the eye.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded, shadows_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

uniform float sea_level = -0.68;

// Reflection and glow in tiles.
const float REACH = 1.9;
const float HALF_WIDTH = 0.62;
const float GLOW = 0.62;

varying vec2 v_at;
varying vec2 v_drift;
varying flat float v_glow;

void vertex() {
	vec3 lantern = MODEL_MATRIX[3].xyz;
	vec2 near = vec2(sin(air_view.z), cos(air_view.z));
	vec3 at;
	if (UV2.x > 0.5) {
		v_at = UV * 2.0 - 1.0;
		// A little in front of the stern, so the planks around the lantern catch the light.
		at = lantern + (INV_VIEW_MATRIX[0].xyz * v_at.x + INV_VIEW_MATRIX[1].xyz * v_at.y) * GLOW + INV_VIEW_MATRIX[2].xyz * 0.45;
	} else {
		v_at = vec2((UV.x * 2.0 - 1.0) * HALF_WIDTH, UV.y * REACH);
		vec2 p = lantern.xz + vec2(near.y, -near.x) * v_at.x + near * v_at.y;
		at = vec3(p.x, sea_level + 0.015, p.y);
	}
	v_glow = UV2.x;
	// Every ship has other strokes, and they change while it sails.
	v_drift = lantern.xz * vec2(0.6, 0.9);
	VERTEX = (inverse(MODEL_MATRIX) * vec4(at, 1.0)).xyz;
}

void fragment() {
	float light;
	if (v_glow > 0.5) {
		float near = clamp(1.0 - length(v_at), 0.0, 1.0);
		light = near * near * 0.34 + pow(near, 6.0) * 0.30;
	} else {
		float px = length(fwidth(v_at)) * 0.7;
		float along = v_at.y / REACH;
		// Rough sea scatters the light.
		float width = mix(0.12, 0.34, along) * mix(1.0, 1.35, air_sea);
		float path = exp(-v_at.x * v_at.x / (width * width)) * smoothstep(0.02, 0.22, along) * (1.0 - smoothstep(0.45, 1.0, along));
		vec2 q = v_at + v_drift;
		float bend = (vnoise(q * 1.7) - 0.5) * 0.9;
		float n = vnoise(vec2(q.x * 2.3 + air_sea_time * 0.35, q.y * 16.0 + bend * 3.0 - air_sea_time * 0.7));
		float from = mix(0.90, 0.34, path);
		float strokes = smoothstep(from, from + 0.12, n) * smoothstep(0.04, 0.30, path);
		light = mix(path * 0.45, strokes * mix(0.85, 0.45, along), resolved(px, 0.07)) + path * 0.08;
	}
	ALBEDO = air_lamp_colour;
	ALPHA = clamp(light, 0.0, 1.0) * air_lamps * mix(0.3, 1.0, air_night);
}
