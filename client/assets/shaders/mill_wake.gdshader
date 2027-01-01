// Foam on the river at the wheel of a water mill (MillWater.cs, DD-175): it boils where the paddles dip in and come out, two arms run around the
// wheel, and torn patches drift down the river and melt. It ends within the two river tiles of the mill, a bend may follow.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, specular_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

// As in mill_spray.gdshader.
instance uniform vec4 mill : instance_index(0) = vec4(0.0, 1.0, 0.0, 0.62);

uniform vec3 hub;
uniform float radius;
uniform float width;
uniform float paddles;
uniform vec3 c_water : source_color;
uniform vec3 c_foam : source_color;

varying vec2 v_at; // along the river and across from the middle of the wheel

void vertex() {
	VERTEX.y = -abs(mill.w) + 0.012;
	v_at = vec2(VERTEX.x * (mill.w < 0.0 ? -1.0 : 1.0), VERTEX.z - hub.z);
}

void fragment() {
	float run = smoothstep(0.0, 1.0, clamp(mill.y, 0.0, 1.0));
	if (run <= 0.0) discard;
	vec2 p = v_at;
	float px = max(length(dFdx(p)), length(dFdy(p)));
	float dip = asin(clamp((hub.y + abs(mill.w)) / radius, 0.0, 1.0));
	float out_at = cos(dip) * radius;
	float half_width = width * 0.5;
	float aside = abs(p.y);

	// Drifts with the river, finer boiling at the wheel.
	float torn = vnoise(vec2(p.x * 4.6 - TIME * 1.9, p.y * 9.0)) * 0.6 + vnoise(vec2(p.x * 9.5 - TIME * 4.1, p.y * 18.0 + 7.0)) * 0.4;
	float boil = vnoise(vec2(p.x * 13.0 - TIME * 1.4, p.y * 13.0 + TIME * 0.5)) * 0.55 + vnoise(vec2(p.x * 24.0 - TIME * 2.3, p.y * 24.0 - TIME * 0.8)) * 0.45;

	// Each paddle gives a push when it dips in and when it comes out.
	float beat_in = fract((mill.x - PI - dip) * paddles / TAU);
	float beat_out = fract((mill.x + dip) * paddles / TAU);
	vec2 to_in = vec2((p.x + out_at) * 1.25, max(aside - half_width * 0.8, 0.0));
	vec2 to_out = vec2((p.x - out_at) * (p.x > out_at ? 0.75 : 1.25), max(aside - half_width * 0.8, 0.0));
	float dense = max((1.0 - smoothstep(0.02, 0.24, length(to_in))) * mix(1.08, 0.84, beat_in), (1.0 - smoothstep(0.02, 0.30, length(to_out))) * mix(1.08, 0.88, beat_out));
	// Between the two the water is stirred up by the paddles.
	float under = smoothstep(out_at + 0.05, out_at - 0.10, abs(p.x)) * smoothstep(half_width + 0.06, half_width - 0.04, aside);
	dense = max(dense, under * 0.52);
	float foam = smoothstep(0.50, 0.62, boil + dense * 0.72 - 0.34) * smoothstep(0.05, 0.30, dense);

	// Patches behind the wheel, wider and thinner on their way.
	float s = p.x - out_at;
	float spread = half_width * 1.05 + max(s, 0.0) * 0.28;
	float tail = smoothstep(-0.05, 0.10, s) * smoothstep(spread + 0.07, spread - 0.10, aside + (torn - 0.5) * 0.14) * (1.0 - smoothstep(0.18, 0.66, s));
	foam = max(foam, smoothstep(0.50, 0.60, torn + tail * 0.50 - 0.20) * smoothstep(0.0, 0.25, tail) * 0.92);

	// Two arms from the place where the paddles dip in.
	float a = p.x + out_at + 0.05;
	float arm = abs(aside - half_width - 0.03 - max(a, 0.0) * 0.15 + (boil - 0.5) * 0.03);
	float arms = smoothstep(0.026 + px * 0.5, 0.004, arm) * smoothstep(-0.02, 0.06, a) * (1.0 - smoothstep(0.7, 1.35, a)) * smoothstep(0.34, 0.52, torn) * resolved(px, 0.12);

	// Small rings where drops fall from the wheel.
	vec2 q = vec2(p.x - TIME * 0.18, p.y) * 7.0;
	vec2 cell = floor(q);
	float turn = TIME * 1.3 + hash12(cell + 3.0) * 9.0;
	float cycle = floor(turn);
	float age = turn - cycle;
	vec2 middle = 0.35 + 0.3 * hash22(cell + cycle * 7.0);
	float ring = smoothstep(0.10 + px * 3.5, 0.0, abs(length(q - cell - middle) - age * 0.34)) * (1.0 - age) * smoothstep(0.05, 0.25, p.x) * (1.0 - smoothstep(0.55, 0.80, p.x))
		* smoothstep(half_width + 0.12, half_width, aside) * resolved(px, 0.07);

	float line = max(arms * 0.75, ring * 0.65);
	// Dissolves before the ends of the two tiles, in pieces.
	float ends = smoothstep(0.98, 0.78, abs(p.x) + (torn - 0.5) * 0.16);
	vec3 c = mix(c_water, c_foam, smoothstep(0.25, 0.8, foam));
	float alpha = max(foam * 0.94, line) * ends * run;
	if (alpha < 0.01) discard;
	ALBEDO = c;
	ROUGHNESS = 1.0;
	ALPHA = alpha;
}

void light() {
	DIFFUSE_LIGHT += clamp(dot(NORMAL, LIGHT), 0.0, 1.0) * mix(0.45, 1.0, ATTENUATION) * LIGHT_COLOR / PI;
}
