// Water in the air at the wheel of a water mill (MillWater.cs, DD-175): sheets that run off the rising paddles and tear into threads, drops that
// fall from them, splashes where paddles dip in and come out, and a little mist. Everything is computed for a river that runs towards +X and
// mirrored at the end. UV2.x = kind. Sheets: UV = across the paddle and along the way, UV2.y = number of the paddle.
// Lumps: UV = phase and seed, UV2.y = rank.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded, shadows_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

// Angle of the wheel, its run (1 = full, below 0 = the last drops fall), change of the run per second, and the direction of the river times
// how far the water lies below the ground (MillWheel.cs).
instance uniform vec4 mill : instance_index(0) = vec4(0.0, 1.0, 0.0, 0.62);

// Progress of shrinking away while zooming out (ViewDetail.cs).
uniform float shrink = -1.0;
uniform vec3 hub;
uniform float radius;
uniform float width;
uniform float paddles;
uniform vec3 c_mist : source_color;
uniform vec3 c_shade : source_color;
uniform vec3 c_water : source_color;
uniform vec3 c_foam : source_color;

const float TURN = 0.7; // MillWheel.TurnSpeed
const float G = 2.4;
const float REACH = 0.78; // seconds from the top to the end of a sheet

varying flat int v_kind;
varying flat float v_seed;
varying float v_age;
varying float v_white;
varying float v_wet;
varying vec3 v_n;
varying vec3 v_body;
varying vec2 v_sheet; // across in tiles, moment at which this water left the paddle

vec2 on_wheel(float a, float r) {
	return vec2(cos(a), sin(a)) * r + hub.xy;
}

void vertex() {
	int kind = int(UV2.x + 0.5);
	float side = mill.w < 0.0 ? -1.0 : 1.0;
	float level = -abs(mill.w);
	float run = clamp(mill.y, 0.0, 1.0);
	float pace = TURN * smoothstep(0.0, 1.0, run);
	float dip = asin(clamp((hub.y - level) / radius, 0.0, 1.0)); // paddles come out of the water at this angle below the axle
	v_kind = kind;
	v_body = VERTEX;
	v_n = NORMAL;
	v_wet = 1.0;
	v_white = 0.0;
	v_age = 0.0;
	if (kind < 2) {
		// Each point left the paddle a moment ago, when it stood a little lower. So the sheet hangs back in a curve by itself.
		float a = mod(mill.x + UV2.y * TAU / paddles + PI, TAU) - PI;
		float r = kind == 0 ? radius * 1.01 : radius * 0.65;
		float from = kind == 0 ? -dip : max(-0.10, -dip);
		float gone = UV.y * REACH;
		float then = a - pace * gone;
		vec2 at = on_wheel(then, r) + pace * r * vec2(-sin(then), cos(then)) * gone;
		at.y -= 0.5 * G * gone * gone;
		// As long as the paddle carries water: the tip lets go of it first, the rest runs inwards once the paddle stands level.
		float much = kind == 0 ? 1.0 - smoothstep(0.0, 0.80, a) : smoothstep(-0.10, 0.12, a) * (1.0 - smoothstep(0.50, 1.30, a)) * 0.9;
		v_wet = a < -dip || a > 1.3 || a < from ? 0.0 : much * run * kept(shrink, 0.55);
		v_sheet = vec2((UV.x - 0.5) * width, TIME - gone);
		v_seed = UV2.y * 7.31 + float(kind) * 3.7;
		v_age = UV.y;
		VERTEX = v_wet > 0.0 ? vec3(at.x * side, max(at.y, level), hub.z + (UV.x - 0.5) * (width + 0.02)) : vec3(0.0, level, hub.z);
	} else {
		float phase = UV.x;
		float seed = UV.y;
		v_seed = seed;
		vec3 at;
		vec3 way;
		float size;
		float secs; // since this drop started
		if (kind == 2) {
			// Drops from the rising paddles.
			float go = TIME / 1.25 + phase;
			float cycle = floor(go);
			secs = (go - cycle) * 1.25;
			vec2 r1 = hash22(vec2(phase * 251.0 + cycle * 17.0, seed * 613.0));
			vec2 r2 = hash22(vec2(phase * 251.0 + cycle * 17.0, seed * 613.0) + 41.7);
			float a = mix(-dip + 0.08, 1.35, r1.x * r1.x);
			float r = radius * mix(0.68, 1.0, r1.y > 0.35 ? 1.0 : r1.y * 2.0);
			way = vec3(pace * r * vec2(-sin(a), cos(a)), (r2.y - 0.5) * 0.10);
			at = vec3(on_wheel(a, r), hub.z + (r2.x - 0.5) * width * 1.08);
			size = mix(0.009, 0.022, r2.y * r2.y);
			v_white = r2.x;
		} else if (kind < 5) {
			// Every paddle throws up water when it dips in and when it comes out. Two bursts are in the air at a time.
			bool in_side = kind == 3;
			float beat = TAU / paddles / TURN;
			float go = ((mill.x - (in_side ? PI + dip : -dip)) * paddles / TAU + step(0.5, phase) + 64.0) * 0.5;
			float cycle = floor(go);
			secs = (go - cycle) * 2.0 * beat;
			vec2 key = vec2(phase * 251.0 + cycle * 17.0, seed * 613.0);
			vec2 r1 = hash22(key);
			vec2 r2 = hash22(key + 41.7);
			secs -= r2.x * 0.16; // not all at once
			float across = r1.x * 2.0 - 1.0;
			at = vec3((in_side ? -1.0 : 1.0) * cos(dip) * radius + (r2.y - 0.5) * 0.10, level + 0.01, hub.z + across * width * 0.56);
			float up = mix(0.35, in_side ? 1.25 : 0.95, r1.y * r1.y);
			way = vec3((in_side ? -1.0 : 1.0) * mix(-0.04, 0.34, r2.y), up, across * 0.20 + (r2.x - 0.5) * 0.16);
			size = mix(0.010, 0.025, fract(r1.y * 7.7) * fract(r1.y * 7.7));
			v_white = 0.35 + r2.y * 0.65;
		} else {
			// Mist close above the water, torn by the wind.
			float rate = 0.34 * mix(0.82, 1.22, seed);
			float go = TIME * rate + phase;
			float cycle = floor(go);
			float age = go - cycle;
			vec2 r1 = hash22(vec2(phase * 251.0 + cycle * 17.0, seed * 613.0));
			vec2 r2 = hash22(vec2(phase * 251.0 + cycle * 17.0, seed * 613.0) + 41.7);
			secs = age / rate;
			at = vec3((r1.x < 0.6 ? -1.0 : 1.0) * cos(dip) * radius * mix(0.9, 1.1, r2.x), level + 0.05, hub.z + (r1.y - 0.5) * width * 1.2);
			at += vec3((r1.x < 0.6 ? -0.10 : 0.14) * age, mix(0.12, 0.30, r2.x) * (1.0 - (1.0 - age) * (1.0 - age)), (r1.y - 0.5) * 0.16 * age);
			way = vec3(0.0);
			size = 0.085 * mix(0.7, 1.7, sqrt(age)) * mix(0.7, 1.2, r2.y) * kept(shrink, seed * 0.6);
			v_age = age;
			v_white = r2.x;
			VERTEX *= vec3(mix(0.9, 1.5, r1.y), mix(0.7, 1.0, r2.x), mix(0.9, 1.3, r2.y));
		}
		// As much water as there was when the drop left the wheel.
		float born = clamp(mill.y - mill.z * secs, 0.0, 1.0);
		if (UV2.y * 0.9 + 0.05 > born || secs < 0.0) size = 0.0;
		vec3 v = VERTEX * size;
		at.x *= side;
		way.x *= side;
		if (kind < 5) {
			at += way * secs;
			at.y -= 0.5 * G * secs * secs;
			way.y -= G * secs;
			float speed = length(way);
			vec3 along = way / max(speed, 0.01);
			// Gone as soon as it reaches the river.
			v *= smoothstep(0.0, 0.05, secs) * smoothstep(level - 0.01, level + 0.03, at.y) * kept(shrink, seed * 0.75);
			v += along * dot(v, along) * min(speed * 1.8, 2.2);
		}
		VERTEX = v + at;
	}
	v_n = mat3(MODEL_MATRIX) * v_n;
}

void fragment() {
	float alpha;
	vec3 c;
	if (v_kind < 2) {
		if (v_wet <= 0.0) discard;
		// The pattern belongs to the water: it is fixed to the moment at which the water left the paddle, and falls with it.
		vec2 q = v_sheet;
		float broad = vnoise(vec2(q.x * 11.0 + v_seed, q.y * 2.6));
		float strand = vnoise(vec2(q.x * 30.0 + v_seed * 2.3, q.y * 3.8 + 9.0));
		float fine = vnoise(vec2(q.x * 62.0 + v_seed * 1.7, q.y * 5.0 + 3.0));
		float n = broad * 0.35 + strand * 0.45 + fine * 0.20;
		// Closed at the paddle, threads farther down, and less of it the longer the paddle is out of the water.
		float need = mix(0.20, 0.50, smoothstep(0.0, 0.85, v_age)) + (1.0 - v_wet) * 0.30;
		float there = smoothstep(need, need + 0.07, n);
		float white = smoothstep(need + 0.08, need + 0.24, n + v_age * 0.10);
		c = mix(c_water * 0.93, c_foam, white * 0.85);
		alpha = there * mix(0.72, 0.95, white) * smoothstep(0.0, 0.05, v_wet) * (1.0 - smoothstep(0.86, 1.0, v_age));
	} else {
		if (!FRONT_FACING) discard;
		float lit = clamp(normalize(v_n).y * 0.5 + 0.5, 0.0, 1.0);
		if (v_kind < 5) {
			c = mix(c_water, c_foam, smoothstep(0.1, 0.6, v_white)) * mix(vec3(0.84, 0.90, 0.95), vec3(1.0), lit);
			alpha = 0.95;
		} else {
			c = mix(c_shade, c_mist, smoothstep(0.15, 0.80, lit));
			float rim = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
			float dab = vnoise3(v_body * 1.4 + v_seed * 40.0) * 0.6 + vnoise3(v_body * 2.9 + v_seed * 90.0) * 0.4;
			alpha = smoothstep(0.0, 0.16, v_age) * (1.0 - smoothstep(0.35, 1.0, v_age)) * smoothstep(0.22, 1.10, rim - (dab - 0.38) * mix(0.9, 1.3, v_age)) * 0.62;
		}
	}
	if (alpha < 0.01) discard;
	ALBEDO = c * air_tint * (1.0 + air_flash);
	ALPHA = alpha;
}
