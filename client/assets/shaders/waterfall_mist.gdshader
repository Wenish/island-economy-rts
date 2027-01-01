// Water in the air at a waterfall (WaterfallMist.cs): soft lumps of mist that rise from the foot, drift with the wind and dissolve, and drops that
// jump out of the churned water. The instance stands at the foot and looks down the river (+Z). INSTANCE_CUSTOM: r = phase, g = 0 mist, 1 drop,
// b = seed, a = half the width of the fall. COLOR: r = height of the fall, g = 1 at the sea.
// Every lump and drop draws new random values each time it starts, so nothing repeats.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, unshaded, shadows_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

// Progress of shrinking away while zooming out (ViewDetail.cs).
uniform float shrink = -1.0;
uniform vec3 c_mist : source_color;
uniform vec3 c_shade : source_color;
uniform vec3 c_water : source_color;
uniform vec3 c_foam : source_color;

varying float v_age;
varying float v_drop;
varying float v_white;
varying vec3 v_n;
varying vec3 v_body;

void vertex() {
	v_body = VERTEX;
	float phase = INSTANCE_CUSTOM.r;
	float seed = INSTANCE_CUSTOM.b;
	float half_width = INSTANCE_CUSTOM.a;
	float height = max(COLOR.r, 1.0); // a low fall still throws up a cloud of its own
	bool drop = INSTANCE_CUSTOM.g > 0.5;
	float rate = (drop ? 1.25 : 0.30) * mix(0.82, 1.22, hash12(vec2(seed * 913.0, phase * 77.0)));
	float run = TIME * rate + phase;
	float cycle = floor(run);
	float age = run - cycle;
	vec2 key = vec2(phase * 251.0 + cycle * 17.0, seed * 613.0);
	vec2 r1 = hash22(key);
	vec2 r2 = hash22(key + 41.7);
	float side = r1.x * 2.0 - 1.0;
	if (drop) {
		// Thrown up and out, mostly down the river.
		vec3 from = vec3(side * half_width * 0.95, 0.02, 0.05 + 0.10 * r2.x);
		float up = mix(0.10, 0.34, r1.y * r1.y) * mix(0.7, 1.15, height);
		vec3 way = vec3(side * 0.20 + (r2.y - 0.5) * 0.24, 0.0, mix(0.06, 0.42, r2.x));
		vec3 at = from + way * age + vec3(0.0, up * 4.0 * age * (1.0 - age), 0.0);
		vec3 along = normalize(way + vec3(0.0, up * 4.0 * (1.0 - 2.0 * age), 0.0));
		float size = mix(0.055, 0.170, r2.y * r2.y) * smoothstep(0.0, 0.12, age) * (1.0 - smoothstep(0.86, 1.0, age)) * kept(shrink, seed * 0.7);
		vec3 v = VERTEX * size;
		v += along * dot(v, along) * 0.9;
		VERTEX = v + at;
	} else {
		float grow = mix(0.60, 1.80, sqrt(age)) * mix(0.65, 1.25, r1.y) * mix(0.70, 1.0, height) * kept(shrink, seed);
		vec3 at = vec3(side * half_width * 0.62, 0.06 + 0.06 * r2.x, 0.04 + 0.16 * r2.y);
		// Some of it comes loose from the falling water already.
		if (fract(r1.x * 7.3) < 0.28) at += vec3(0.0, 0.34 * COLOR.r, -0.12);
		at += vec3(side * 0.10, mix(0.30, 0.62, r2.x) * height, mix(0.10, 0.34, r1.y)) * (1.0 - (1.0 - age) * (1.0 - age));
		// The wind blows the same way at every fall.
		vec3 wind = vec3(0.62, 0.0, -0.30) * age * age * 0.34 * mix(1.0, air_wind, 0.7);
		at += transpose(mat3(MODEL_MATRIX)) * wind;
		// Wider than high, each a little different, so no lump is a ball.
		VERTEX = VERTEX * grow * vec3(mix(0.85, 1.45, r1.x), mix(0.75, 1.05, r2.x), mix(0.85, 1.25, r2.y)) + at;
	}
	v_age = age;
	v_drop = drop ? 1.0 : 0.0;
	v_white = r2.x;
	v_n = mat3(MODEL_MATRIX) * NORMAL;
}

void fragment() {
	float lit = clamp(v_n.y * 0.5 + 0.5, 0.0, 1.0);
	vec3 mist = mix(c_shade, c_mist, smoothstep(0.15, 0.80, lit));
	vec3 water = mix(c_water, c_foam, smoothstep(0.1, 0.6, v_white)) * mix(vec3(0.84, 0.90, 0.95), vec3(1.0), lit);
	ALBEDO = mix(mist, water, v_drop) * air_tint * (1.0 + air_flash);
	float rim = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	// Torn like a dab of a dry brush, the more the older it gets. A plain lump looks like a ball.
	float dab = v_drop > 0.5 ? 0.0 : vnoise3(v_body * 9.0 + v_white * 40.0) * 0.6 + vnoise3(v_body * 19.0 + v_white * 90.0) * 0.4;
	float haze = smoothstep(0.0, 0.16, v_age) * (1.0 - smoothstep(0.35, 1.0, v_age)) * smoothstep(0.22, 1.10, rim - (dab - 0.38) * mix(0.9, 1.3, v_age)) * 0.84;
	ALPHA = mix(haze, 0.95, v_drop);
}
