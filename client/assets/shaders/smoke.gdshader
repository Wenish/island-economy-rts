// Chimney smoke: soft puffs that rise, grow, drift with the wind and fade. COLOR = shade of the lit side (linear),
// INSTANCE_CUSTOM: r = phase, g = size, b = density (opacity, dark underside, steadiness), a = seed of the chimney.
// Every chimney runs at its own speed and every puff draws new random values each time it starts, so nothing repeats.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, unshaded, shadows_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

// Progress of shrinking away while zooming out (ViewDetail.cs).
uniform float shrink = -1.0;

varying float v_age;
varying float v_density;
varying vec3 v_n;
varying vec3 v_shade;

void vertex() {
	float phase = INSTANCE_CUSTOM.r;
	float seed = INSTANCE_CUSTOM.a;
	float rate = 0.115 * mix(0.80, 1.25, hash12(vec2(seed * 913.0, 3.0)));
	float run = TIME * rate + phase;
	float cycle = floor(run);
	float age = run - cycle;
	vec2 key = vec2(phase * 251.0 + cycle * 17.0, seed * 613.0);
	vec2 r1 = hash22(key);
	vec2 r2 = hash22(key + 41.7);

	// The fire burns up and dies down. Taken at the start of the puff, so a puff keeps its size on the way.
	float birth = (cycle - phase) / rate;
	float fire = vnoise(vec2(birth * 0.13, floor(seed * 757.0)));
	float steady = min(INSTANCE_CUSTOM.b * 1.6, 1.0);
	float draught = mix(mix(0.70, 1.15, smoothstep(0.10, 0.80, fire)), 1.0, steady);
	// Now and then a small fire skips a puff; at size 0 it costs no pixels.
	draught *= step(0.12 * (1.0 - steady), fire);

	float size = INSTANCE_CUSTOM.g * mix(0.80, 1.25, r1.x) * draught * kept(shrink, seed);
	float grow = mix(0.35, 1.25, sqrt(age)) * size;
	float rise = 1.05 * mix(0.85, 1.15, r1.y) * (0.75 + 0.25 * INSTANCE_CUSTOM.g);
	float veer = (r2.x - 0.5) * 0.7;
	vec2 wind = mat2(vec2(cos(veer), sin(veer)), vec2(-sin(veer), cos(veer))) * vec2(0.62, -0.30);
	rise *= mix(1.0, 0.72, clamp((air_wind - 1.0) * 0.5, 0.0, 1.0));
	wind *= age * age * 0.9 * mix(1.0, air_wind, 0.6) * mix(0.75, 1.25, r2.y);
	wind += vec2(sin(age * 7.0 + r1.x * 30.0), cos(age * 6.0 + r1.y * 17.0)) * 0.045 * age;

	float turn = r2.y * 6.2832;
	mat2 spin = mat2(vec2(cos(turn), sin(turn)), vec2(-sin(turn), cos(turn)));
	VERTEX.xz = spin * VERTEX.xz;
	NORMAL.xz = spin * NORMAL.xz;
	VERTEX = VERTEX * grow + vec3(wind.x, age * rise, wind.y);
	v_age = age;
	v_density = INSTANCE_CUSTOM.b;
	v_n = NORMAL;
	v_shade = COLOR.rgb;
}

void fragment() {
	float lit = clamp(v_n.y * 0.5 + 0.5, 0.0, 1.0);
	vec3 underside = mix(vec3(0.645, 0.652, 0.708), vec3(0.360, 0.353, 0.382), v_density);
	ALBEDO = v_shade * mix(underside, vec3(1.0), lit) * air_tint * (1.0 + air_flash);
	float rim = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	ALPHA = smoothstep(0.0, 0.10, v_age) * (1.0 - smoothstep(0.35, 1.0, v_age)) * smoothstep(0.05, 0.75, rim) * mix(0.62, 0.85, v_density);
}
