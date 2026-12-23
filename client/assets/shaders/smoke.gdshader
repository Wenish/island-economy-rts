// Chimney smoke: soft puffs that rise, grow, drift with the wind and fade. INSTANCE_CUSTOM: r = phase, g = size, b = darkness.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, unshaded, shadows_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

varying float v_age;
varying float v_dark;
varying vec3 v_n;

void vertex() {
	float age = fract(TIME * 0.115 + INSTANCE_CUSTOM.r);
	float grow = mix(0.35, 1.25, sqrt(age)) * INSTANCE_CUSTOM.g;
	vec2 wind = vec2(0.62, -0.30) * age * age * 0.9;
	wind += vec2(sin(age * 7.0 + INSTANCE_CUSTOM.r * 30.0), cos(age * 6.0 + INSTANCE_CUSTOM.r * 17.0)) * 0.045 * age;
	VERTEX = VERTEX * grow + vec3(wind.x, age * 1.05, wind.y);
	v_age = age;
	v_dark = INSTANCE_CUSTOM.b;
	v_n = NORMAL;
}

void fragment() {
	float lit = clamp(v_n.y * 0.5 + 0.5, 0.0, 1.0);
	vec3 light_smoke = mix(vec3(0.60, 0.60, 0.63), vec3(0.93, 0.92, 0.89), lit);
	vec3 dark_smoke = mix(vec3(0.13, 0.12, 0.13), vec3(0.36, 0.34, 0.34), lit);
	ALBEDO = mix(light_smoke, dark_smoke, v_dark);
	float rim = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	ALPHA = smoothstep(0.0, 0.10, v_age) * (1.0 - smoothstep(0.35, 1.0, v_age)) * smoothstep(0.05, 0.75, rim) * mix(0.62, 0.85, v_dark);
}
