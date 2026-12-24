// Foam that ships leave on the sea. The strips are built along the sailed path by WakeRenderer.cs:
// UV = across the strip (-1..1), age (0 at the ship, 1 when it is gone); UV2 = strength, kind (0 = bow wave, 1 = churned water,
// 2 = stirred water between the bow waves).
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded, shadows_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

uniform vec3 c_foam : source_color;
uniform vec3 c_stirred : source_color;
varying vec2 v_ground;

void vertex() {
	v_ground = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
}

void fragment() {
	float age = UV.y;
	float strength = UV2.x;
	float churned = step(0.5, UV2.y);
	float between = step(1.5, UV2.y);
	float across = abs(UV.x);
	float px = max(length(dFdx(v_ground)), length(dFdy(v_ground)));
	// The noise lies still in the water; the foam dissolves where it stands.
	float n = vnoise(v_ground * 5.5) * 0.50 + vnoise(v_ground * 12.0 + TIME * 0.35) * 0.32 + vnoise(v_ground * 23.0 - TIME * 0.3) * 0.18;
	n = mix(0.5, n, resolved(px, 0.30));
	float body = 1.0 - smoothstep(0.15, 1.0, across);
	float fade = 1.0 - smoothstep(0.35, 1.0, age);
	// Old foam breaks into flakes: the threshold rises with the age.
	float threshold = mix(mix(0.14, 0.60, age), mix(0.24, 0.66, age), churned);
	float foam = smoothstep(threshold, threshold + 0.26, n * (0.45 + body * 0.75)) * smoothstep(0.0, 0.35, body);
	// Lighter, stirred water below the foam keeps the track readable for longer.
	float stirred = body * mix(0.22, 0.38, churned);
	stirred = mix(stirred, 0.17 * smoothstep(1.0, 0.75, across) * (0.6 + 0.8 * n), between);
	float a_foam = foam * mix(0.92, 0.80, churned) * (1.0 - between);
	float a = max(a_foam, stirred);
	ALBEDO = mix(c_stirred, c_foam, a_foam / max(a_foam + stirred * (1.0 - a_foam), 0.001)) * air_tint;
	ALPHA = clamp(a * fade * strength, 0.0, 1.0);
}
