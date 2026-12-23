// Mark floating on the sea: the ring around a selected ship or harbour (progress < 0) or the marker of an order (progress
// 0..1). The mesh is a flat plane of size 2, its scale is the half size in tiles; the ring lies MARGIN inside of it.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded, shadows_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

const float MARGIN = 0.35;
uniform vec3 c_shade : source_color;
instance uniform vec4 tint : source_color = vec4(1.0);
instance uniform float progress = -1.0;

varying vec2 v_at;
varying vec2 v_half;
varying vec2 v_ground;

void vertex() {
	v_half = vec2(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[2].xyz));
	v_at = VERTEX.xz * v_half;
	v_ground = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
}

// Signed distance to an ellipse in tiles (first order, exact enough near the line).
float ellipse(vec2 p, vec2 r) {
	float f = length(p / r);
	return (f - 1.0) * f / max(length(p / (r * r)), 0.001);
}

float line(float d, float width, float px) {
	return 1.0 - smoothstep(width - px, width + px, abs(d));
}

void fragment() {
	float px = max(max(length(dFdx(v_ground)), length(dFdy(v_ground))), 0.004);
	vec2 radius = v_half - MARGIN;
	// The line rides on the small waves.
	float swell = (vnoise(v_ground * 1.6 + vec2(TIME * 0.45, -TIME * 0.3)) - 0.5) * 0.05;
	float bright, shade, glow = 0.0;
	if (progress < 0.0) {
		float d = ellipse(v_at, radius) + swell;
		bright = line(d, max(0.045, px * 0.9), px);
		shade = smoothstep(0.17, 0.03, abs(d + 0.01));
		glow = smoothstep(-0.55, 0.0, d) * step(d, 0.0) * 0.20;
	} else {
		float at = length(v_at);
		float full = radius.x;
		float fade = 1.0 - smoothstep(0.62, 1.0, progress);
		// The ring closes in on the target, two ripples run out from it.
		float closing = mix(full, full * 0.42, 1.0 - pow(1.0 - min(progress * 1.8, 1.0), 3.0));
		float d = at - closing + swell * 0.6;
		bright = line(d, max(0.060, px * 0.9), px) * fade;
		shade = smoothstep(0.19, 0.04, abs(d)) * fade;
		float dot_at = at - 0.10;
		bright = max(bright, (1.0 - smoothstep(-px, px, dot_at)) * fade);
		shade = max(shade, smoothstep(0.12, 0.0, dot_at) * fade);
		for (int i = 0; i < 2; i++) {
			float run = clamp((progress - 0.18 - float(i) * 0.22) / 0.55, 0.0, 1.0);
			float ripple = line(at - mix(full * 0.42, full, run) + swell, max(0.022, px * 0.7), px);
			bright = max(bright, ripple * step(0.001, run) * (1.0 - run) * 0.75);
		}
	}
	float light = max(bright, glow);
	float dark = shade * 0.38 * (1.0 - bright);
	ALPHA = clamp(light * tint.a + dark * (1.0 - glow), 0.0, 1.0);
	ALBEDO = mix(c_shade, tint.rgb, light / max(light + dark, 0.001));
}
