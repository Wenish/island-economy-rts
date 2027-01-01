// Rivers and lakes: just below the banks, with strokes that drift with the current (DD-166), deep still lakes and white rapids at the
// mouth (DD-089).
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, specular_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

uniform vec2 map_size = vec2(1.0);
uniform sampler2D coast_map : filter_linear, repeat_disable, hint_default_black;
uniform sampler2D flow_map : filter_nearest, repeat_disable, hint_default_black; // RiverFlow.cs
uniform sampler2D usage_map : filter_nearest, repeat_disable, hint_default_black;
uniform float sea_level = -0.45;
uniform float surface_level = 0.0;
uniform vec3 c_river : source_color;
uniform vec3 c_lake : source_color;
uniform vec3 c_shallow : source_color;
uniform vec3 c_stroke : source_color;
uniform vec3 c_foam : source_color;

const float STONE_ALONG = 0.30; // RiverFlow.StoneAlong

uniform sampler2D depth_map : hint_depth_texture, filter_nearest, repeat_disable;

varying vec3 v_world;

void vertex() {
	v_world = VERTEX;
}

vec2 side_dir(int side) {
	return side == 0 ? vec2(-1.0, 0.0) : side == 1 ? vec2(1.0, 0.0) : side == 2 ? vec2(0.0, -1.0) : vec2(0.0, 1.0);
}

// Water data of the tile, or of the nearest water beside it: the water reaches a little over the edge of its tiles.
vec4 flow_at(vec2 p, out vec2 tile) {
	tile = floor(p);
	vec4 flow = texelFetch(flow_map, ivec2(tile), 0);
	if (flow.a > 0.1) return flow;
	vec2 d = p - tile - 0.5;
	vec2 along_x = vec2(d.x < 0.0 ? -1.0 : 1.0, 0.0);
	vec2 along_y = vec2(0.0, d.y < 0.0 ? -1.0 : 1.0);
	vec2 first = abs(d.x) > abs(d.y) ? along_x : along_y;
	vec2 from = tile;
	tile = from + first;
	flow = texelFetch(flow_map, ivec2(tile), 0);
	if (flow.a > 0.1) return flow;
	tile = from + along_x + along_y - first;
	flow = texelFetch(flow_map, ivec2(tile), 0);
	if (flow.a > 0.1) return flow;
	tile = from + along_x + along_y;
	return texelFetch(flow_map, ivec2(tile), 0);
}

// Place q in a tile, seen with the current from side a to side b: x = along (0..1), y = across (left positive). Bends are quarter
// circles, so strokes run around them without a seam.
vec2 along_across(vec2 q, int a, int b) {
	vec2 from = side_dir(a);
	vec2 to = side_dir(b);
	if (dot(from, to) < -0.5) return vec2(dot(q, to) + 0.5, dot(q, vec2(to.y, -to.x)));
	vec2 v = q - 0.5 * (from + to);
	float turn = clamp(atan(dot(v, -from), dot(v, -to)) / 1.5707963, -0.2, 1.2);
	float left = dot(to, vec2(-from.y, from.x)) > 0.0 ? 1.0 : -1.0;
	return vec2(turn, left * (0.5 - length(v)));
}

// Strokes of the current at u (tiles since the source) and n (across): thin comets with a round head downstream and a long tail.
// lane = distance between strokes side by side, reach = length of the cells in which they follow each other.
float comets(float u, float n, float px, float lane, float reach, float thick) {
	n += 0.035 * sin(u * 2.1 + 1.0) + 0.02 * sin(u * 4.7);
	float row = floor(n / lane + 0.5);
	// The middle of the river is faster than its edges.
	float pace = mix(0.52, 0.27, min(abs(row) * lane * 2.2, 1.0)) * mix(0.9, 1.1, hash12(vec2(row, 5.0)));
	float v = (u - TIME * pace) / reach + hash12(vec2(row, 31.0)) * 7.0;
	float cell = floor(v);
	float f = v - cell;
	vec2 h = hash22(vec2(cell, row * 13.0 + 40.0));
	if (h.x < 0.34) return 0.0;
	float size = mix(0.38, 0.80, fract(h.x * 7.3));
	float t = (f - (1.0 - size) * h.y) / size;
	if (t <= 0.0 || t >= 1.0) return 0.0;
	float d = abs(n - (row + (fract(h.y * 9.1) - 0.5) * 0.45) * lane);
	float width = thick * pow(t, 0.7) * sqrt(clamp((1.0 - t) * 9.0, 0.0, 1.0));
	return smoothstep(width + px * 0.7, max(width - px * 0.7, 0.0), d) * smoothstep(0.0, 0.25, t) * mix(0.55, 1.0, h.y);
}

// What the current paints on one way through the tile: x = light and dark lanes, y = strokes, z = foam.
vec3 current(vec2 q, vec2 place, float since, float stone, float drop, float px) {
	float u = since + place.x;
	float n = place.y;
	vec3 result = vec3(0.0);
	// Broad lanes of lighter and darker water slide along, also visible from far away.
	result.x = vnoise(vec2(u * 0.75 - TIME * 0.24, n * 4.2 + 20.0)) * 0.65 + vnoise(vec2(u * 1.7 - TIME * 0.45, n * 9.0 + 7.0)) * 0.35;
	float show = resolved(px, 0.13);
	if (show > 0.0) result.y = comets(u, n, px, 0.155, 1.6, 0.026) * show;
	// Few bold strokes take over from afar.
	if (show < 1.0) result.y += comets(u, n, px, 0.34, 2.6, 0.050) * (1.0 - show) * resolved(px, 0.34) * 0.8;
	if (stone != 0.0) {
		// Wake behind a stone: two arms that open downstream, and a cushion in front.
		float s = place.x - STONE_ALONG;
		float d = abs(n - stone + 0.02 * sin(s * 14.0 - TIME * 3.0) * s);
		float arm = abs(d - 0.075 - max(s, 0.0) * 0.26);
		float torn = vnoise(vec2(s * 9.0 - TIME * 2.2, n * 11.0));
		float wake = smoothstep(0.030 + px * 0.5, 0.006, arm) * smoothstep(-0.05, 0.03, s) * smoothstep(0.62, 0.10, s + (torn - 0.5) * 0.35);
		float cushion = smoothstep(0.135 + px * 0.5, 0.110, length(vec2(s, n - stone))) * smoothstep(0.05, -0.05, s);
		result.z = max(wake, cushion * 0.85);
	}
	if (drop > 0.01) {
		// Rapids: long streaks that tumble down over the step.
		float fall = u * 1.5 + drop * 1.6 - TIME * 1.5;
		float tumble = vnoise(vec2(fall, n * 9.0)) * 0.55 + vnoise(vec2(fall * 2.3 + 9.0, n * 19.0)) * 0.45;
		result.z = max(result.z, smoothstep(0.62, 0.42, tumble + (0.42 - drop) * 0.55) * smoothstep(0.0, 0.22, drop) * 0.92);
	}
	return result;
}

// Still water: small rings that appear here and there, widen slowly and fade, as if a fish had touched the surface.
float lake_rings(vec2 p, float px) {
	float show = resolved(px, 0.34);
	if (show <= 0.0) return 0.0;
	const float ROOM = 1.7; // tiles, one ring at a time in each
	vec2 cell = floor(p / ROOM);
	float run = TIME / mix(6.5, 10.0, hash12(cell + 3.0)) + hash12(cell + 9.0) * 7.0;
	float turn = floor(run);
	float t = run - turn;
	vec2 h = hash22(cell + turn * 5.0);
	if (h.x < 0.35) return 0.0;
	vec2 at = (cell + 0.33 + 0.34 * hash22(cell + turn * 11.0 + 40.0)) * ROOM;
	// Not at the bank, which would cut it.
	float open_water = 1.0;
	for (int k = 0; k < 4; k++) open_water = min(open_water, textureLod(coast_map, (at + 0.55 * side_dir(k)) / map_size, 0.0).b);
	if (open_water < 0.90) return 0.0;
	vec2 d = p - at;
	float far = length(d);
	float width = 0.013 + px * 0.55;
	float wide = mix(0.07, mix(0.30, 0.46, h.y), 1.0 - (1.0 - t) * (1.0 - t));
	float outer = smoothstep(width, width * 0.35, abs(far - wide));
	float inner = smoothstep(width, width * 0.35, abs(far - wide * 0.52)) * 0.6 * smoothstep(0.1, 0.35, t);
	// Brushed: each ring is open in places.
	float broken = smoothstep(0.24, 0.50, vnoise(d / max(far, 0.01) * 1.6 + h * 30.0));
	return max(outer, inner) * broken * smoothstep(0.0, 0.12, t) * (1.0 - smoothstep(0.45, 1.0, t)) * show;
}

void fragment() {
	vec2 p = v_world.xz;
	float px = max(length(dFdx(p)), length(dFdy(p)));
	float wob = wobble(p);
	float inland = texture_tiles(coast_map, p / map_size, map_size).b + wob * 0.05;
	// The bank starts at 0.36 in TerrainField.Height. Beside it the surface must not cover lower ground at the coast.
	if (inland < 0.38) discard;
	float drop = (surface_level - v_world.y) / (surface_level - sea_level);
	if (drop > 0.985) discard; // the sea takes over

	vec2 tile;
	vec4 flow = flow_at(p, tile);
	int sides = int(flow.r * 255.0 + 0.5);
	float since = floor(flow.g * 255.0 + 0.5);
	float stone = flow.b > 0.0 ? (flow.b * 255.0 - 128.0) / 255.0 : 0.0;
	// Under a bridge or the wheel of a mill there is no stone (ScatterRenderer).
	if (stone != 0.0 && texelFetch(usage_map, ivec2(tile), 0).r > 0.1) stone = 0.0;
	bool lake = flow.a < 0.4;
	vec3 moves = vec3(0.5, 0.0, 0.0);
	float runs = 0.0;
	if (sides != 0) {
		vec2 q = p - tile - 0.5;
		vec3 sum = vec3(0.0);
		float total = 0.0;
		for (int a = 0; a < 4; a++) {
			if ((sides & (1 << a)) == 0) continue;
			for (int b = 0; b < 4; b++) {
				if ((sides & (16 << b)) == 0) continue;
				vec2 place = along_across(q, a, b);
				// Where a river forks or joins, every place belongs to the way whose middle is nearer.
				float weight = 1.0 / (0.004 + place.y * place.y * place.y * place.y * 16.0);
				sum += current(q, place, since, stone, drop, px) * weight;
				total += weight;
				// A lake only moves where a river leaves it (distance 0) or comes in.
				if (lake) {
					float near = clamp(since < 0.5 ? place.x : 1.0 - place.x, 0.0, 1.0);
					runs = max(runs, smoothstep(0.45, 1.0, near) * smoothstep(0.80, 0.50, abs(place.y) + (1.0 - near) * 0.5));
				}
			}
		}
		moves = sum / total;
		if (!lake) runs = 1.0;
	}

	// Lakes are light along the shore and deep in the middle. Rivers are too narrow for that.
	vec2 uv = p / map_size;
	vec2 wide = 1.25 / map_size;
	float deep = 0.25 * (textureLod(coast_map, uv + wide, 0.0).b + textureLod(coast_map, uv - wide, 0.0).b
		+ textureLod(coast_map, uv + vec2(wide.x, -wide.y), 0.0).b + textureLod(coast_map, uv + vec2(-wide.x, wide.y), 0.0).b);
	deep += (vnoise(p * 1.3 + 4.0) - 0.5) * 0.09;

	vec3 c = mix(c_river, c_lake, smoothstep(0.57, 0.92, deep));
	c = mix(c, c_shallow, (1.0 - smoothstep(0.46, 0.72, deep)) * (1.0 - runs) * 0.34);
	float still = 0.92 + 0.16 * vnoise(p * 1.6 + vec2(TIME * 0.08, TIME * 0.06));
	c *= mix(still, 0.84 + 0.32 * moves.x, runs);
	if (runs < 1.0) {
		c = mix(c, c_stroke, lake_rings(p, px) * (1.0 - runs) * 0.50);
	}

	// The bank throws a narrow shadow on the water, beside it runs a light rim.
	vec2 light = normalize(air_to_light.xz + vec2(0.0001, 0.0));
	float shade = texture_tiles(coast_map, (p + light * 0.14) / map_size, map_size).b + wob * 0.05;
	float ragged = (vnoise(p * 4.3 + TIME * 0.15) - 0.5) * 0.10;
	float calm = 1.0 - smoothstep(0.0, 0.2, drop);
	// The ground rises out of the water at about 0.60.
	c *= 1.0 - 0.30 * smoothstep(0.76, 0.62, shade + ragged * 0.4) * calm;
	vec4 behind = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, textureLod(depth_map, SCREEN_UV, 0.0).r, 1.0);
	float below = v_world.y - (INV_VIEW_MATRIX * vec4(behind.xyz / behind.w, 1.0)).y;
	float rim = smoothstep(0.085 + ragged * 0.5, 0.045, below) * step(0.0, below) * smoothstep(0.90, 0.78, inland) * calm;
	c = mix(c, c_stroke, rim * 0.60);

	float white = moves.z * mix(runs, 1.0, step(0.01, drop));
	c = mix(c, c_stroke, moves.y * runs * 0.62);
	if (air_rain > 0.0) c = mix(c, c_stroke, rain_rings(p, px) * 0.55);
	c = mix(c, c_foam, white * 0.88);

	if (air_sky > 0.0) {
		float share = clamp(air_sky * 0.8, 0.0, 0.8) * (1.0 - smoothstep(0.0, 0.5, drop)) * smoothstep(0.40, 0.75, inland) * (1.0 - 0.75 * max(moves.y * runs, white));
		EMISSION = sky_at(p) * share;
		c *= 1.0 - share;
	}
	if (air_glint.a > 0.0 && drop <= 0.01) {
		float path = light_path(p);
		if (path > 0.01) EMISSION += air_glint.rgb * light_strokes(p, path, px) * air_glint.a * 0.6 * smoothstep(0.40, 0.70, inland);
	}
	ALBEDO = c;
	ROUGHNESS = 1.0;
	ALPHA = 0.92;
}

void light() {
	DIFFUSE_LIGHT += clamp(dot(NORMAL, LIGHT), 0.0, 1.0) * mix(0.45, 1.0, ATTENUATION) * LIGHT_COLOR / PI;
}
