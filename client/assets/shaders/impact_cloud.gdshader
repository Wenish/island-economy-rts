// Flash, smoke, dust and water of a cannonball impact and the smoke of a damaged ship: round lumps, placed and sized by
// ImpactRenderer.cs. COLOR = lit side (linear), alpha = opacity. INSTANCE_CUSTOM: r = shade of the underside (0 = as bright as the
// top, 1 = dark), g = 1 for fire, which shines by itself, b = seed, a = how soft the rim is.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, unshaded, shadows_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

varying vec4 v_paint;
varying vec4 v_look;
varying vec3 v_n;
varying vec3 v_body;

void vertex() {
	v_paint = COLOR;
	v_look = INSTANCE_CUSTOM;
	v_body = VERTEX;
	v_n = normalize(mat3(MODEL_MATRIX) * NORMAL);
}

void fragment() {
	// Seen from above, so light only from the top would leave every lump flat.
	float lit = dot(v_n, normalize(vec3(-0.62, 0.62, -0.30))) * 0.5 + 0.5;
	// Two soft tones like dabs of a brush, broken up a little.
	float dab = vnoise3(v_body * 3.1 + v_look.b * 57.0) - 0.5;
	float tone = smoothstep(0.24, 0.82, lit + dab * 0.34);
	vec3 c = v_paint.rgb * mix(vec3(1.0) - vec3(0.62, 0.60, 0.54) * v_look.r, vec3(1.0), tone);
	ALBEDO = mix(c * air_tint * (1.0 + air_flash), v_paint.rgb, v_look.g);
	float rim = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	ALPHA = v_paint.a * smoothstep(0.02, mix(0.10, 0.70, v_look.a), rim);
}
