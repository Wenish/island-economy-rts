// Light of a ship's stern lantern (DD-117), two planes in one mesh around the lantern. UV2.x = 0: warm light on the water all around the
// lantern, carried by the small waves. It belongs to the world and looks the same from every side: a reflection that always points at
// the camera felt rigid. UV2.x = 1: the glow around the lantern, facing the eye. Both are light and not paint: part of it is added to
// the picture, so it never covers the water with a flat colour.
shader_type spatial;
render_mode blend_premul_alpha, depth_draw_never, cull_disabled, unshaded, shadows_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

uniform float sea_level = -0.68;

// Half sizes in tiles.
const float REACH = 1.40;
const float GLOW = 0.50;

varying vec2 v_at;
varying vec2 v_ground;
varying flat vec2 v_lantern;
varying flat float v_glow;

void vertex() {
	vec3 lantern = MODEL_MATRIX[3].xyz;
	v_at = UV * 2.0 - 1.0;
	vec3 at;
	if (UV2.x > 0.5) {
		// A little in front of the stern, so the planks around the lantern catch the light.
		at = lantern + (INV_VIEW_MATRIX[0].xyz * v_at.x + INV_VIEW_MATRIX[1].xyz * v_at.y) * GLOW + INV_VIEW_MATRIX[2].xyz * 0.45;
	} else {
		at = vec3(lantern.x + v_at.x * REACH, sea_level + 0.015, lantern.z + v_at.y * REACH);
	}
	v_glow = UV2.x;
	v_ground = at.xz;
	v_lantern = lantern.xz;
	VERTEX = (inverse(MODEL_MATRIX) * vec4(at, 1.0)).xyz;
}

void fragment() {
	// A candle behind glass: it breathes, and never flashes.
	float candle = 0.90 + 0.20 * (vnoise(vec2(TIME * 1.6, v_lantern.x * 0.2)) * 0.65 + vnoise(vec2(TIME * 4.3, v_lantern.y * 0.2)) * 0.35);
	float light;
	if (v_glow > 0.5) {
		float near = clamp(1.0 - length(v_at), 0.0, 1.0);
		light = (near * near * 0.24 + pow(near, 6.0) * 0.26) * mix(0.3, 1.0, air_night);
	} else {
		float px = max(length(dFdx(v_ground)), length(dFdy(v_ground)));
		float time = air_sea_time;
		vec2 p = v_ground; // the waves lie still in the sea while the ship sails over them
		// Uneven at the edge and never a disc.
		float away = length(v_at) + (vnoise(p * 1.7 + vec2(time * 0.16, -time * 0.11)) - 0.5) * 0.34;
		float pool = clamp(1.0 - away, 0.0, 1.0);
		pool *= pool;
		// Two layers of small waves run through each other. Light gathers where they meet, in all directions.
		// Only short dabs of it: a connected web looks like lava.
		vec2 bent = p + (vec2(vnoise(p * 2.1 + time * 0.21), vnoise(p * 2.1 + 19.0 - time * 0.18)) - 0.5) * 0.30;
		float a = vnoise(bent * 5.2 + vec2(time * 0.34, time * 0.22));
		float b = vnoise(bent * 6.1 + vec2(-time * 0.27, time * 0.31) + 37.0);
		float line = 1.0 - smoothstep(0.0, 0.17 + px, abs(a - b));
		float broken = smoothstep(0.50, 0.74, vnoise(p * 6.8 + vec2(time * 0.42, -time * 0.33) + 11.0) + pool * 0.10);
		float glints = line * broken * smoothstep(0.02, 0.40, pool);
		light = pool * 0.17 + glints * mix(0.07, 0.29, resolved(px, 0.15));
		light *= mix(0.12, 1.0, air_night) * mix(1.0, 0.55, air_sea);
	}
	light = clamp(light * candle, 0.0, 1.0) * air_lamps;
	ALBEDO = air_lamp_colour * light;
	ALPHA = light * 0.72;
}
