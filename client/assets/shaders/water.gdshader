// Painted sea: deep blue, a narrow light shelf, a thin foam line at the foot of the coast, sparse brush strokes for waves.
// Rivers and lakes have their own surface: inland_water.gdshader.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, specular_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

uniform vec2 map_size = vec2(1.0);
uniform sampler2D coast_map : filter_linear, repeat_disable, hint_default_black;
uniform sampler2D flow_map : filter_nearest, repeat_disable, hint_default_black; // RiverFlow.cs
uniform vec3 c_deep : source_color;
uniform vec3 c_mid : source_color;
uniform vec3 c_shallow : source_color;
// The same in the north, east, south and west (RegionStyle.cs).
uniform vec3 c_deep_regions[4] : source_color;
uniform vec3 c_mid_regions[4] : source_color;
uniform vec3 c_shallow_regions[4] : source_color;
uniform vec3 c_stroke : source_color;
uniform vec3 c_foam : source_color;
uniform float sea_level = -0.45;

uniform sampler2D depth_map : hint_depth_texture, filter_nearest, repeat_disable;

varying vec3 v_world;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

// Cost: strokes only where the open sea shows them, foam and the collar only near land (a third of the noise lookups before).
// Thin broken strokes along the crests of drifting noise.
float strokes(vec2 p, float t, float scale, float width) {
	vec2 q = mat2(vec2(0.82, 0.57), vec2(-0.57, 0.82)) * p * scale;
	q.x *= 0.42;
	q += vec2(t * 0.05, t * 0.16);
	// Most of the sea lies between the groups of strokes: ask for the group first.
	float group = smoothstep(0.62, 0.82, vnoise(q * 0.37 + vec2(-t * 0.02, 9.0)));
	if (group <= 0.0) return 0.0;
	float warp = vnoise(q * 0.8 + 3.0) * 1.7;
	float n = vnoise(q + vec2(warp, warp * 0.6 + t * 0.03));
	float line = 1.0 - smoothstep(0.0, width, abs(n - 0.5));
	if (line <= 0.0) return 0.0;
	float broken = smoothstep(0.30, 0.62, vnoise(q * vec2(1.9, 5.0) + 21.0));
	return line * group * broken;
}

// Swell of a rough sea: rows of waves that run with the wind. Each has a lit back, a dark face in front of the crest and foam where it
// breaks. x = light (above 0) and shade (below 0), y = foam, z = light that shines through the thin crest.
vec3 swell(vec2 p, float time, float px) {
	const float SPACING = SWELL_SPACING;
	const float CREST = SWELL_CREST;
	const vec2 RUN = SWELL_RUN;
	vec2 q = vec2(dot(p, RUN), dot(p, vec2(-RUN.y, RUN.x)));
	float phase = swell_phase(p, time);
	float wave = floor(phase);
	float f = phase - wave;
	// Crests are short: every wave swells and sinks along its length. All of it is 0 where one wave ends and the next begins.
	// Broad calmer waters lie between the wild ones.
	float power = smoothstep(0.40, 0.66, soft_noise(vec2(q.y * 0.30 + wave * 7.3, wave * 3.1 + time * 0.05)) + (soft_noise(p * 0.055 + 60.0) - 0.5) * 0.45);
	float soft = clamp(px / SPACING * 1.5, 0.012, 0.2);
	float top = smoothstep(CREST + soft, CREST - soft, f);
	float back = smoothstep(0.12, CREST - 0.04, f) * top;
	float face = (1.0 - top) * (1.0 - smoothstep(CREST + 0.08, 0.98, f));
	vec3 result = vec3((back * back * 0.46 - face * 0.68) * mix(0.30, 1.0, power), 0.0, 0.0);
	float behind = (CREST - f) * SPACING;
	result.z = smoothstep(0.55, 0.0, behind) * top * power;
	if (power > 0.25 && behind > -0.12 && behind < 1.7) {
		// The breaking lip, then streaks that stay behind in the water and tear apart.
		float torn = vnoise(q * vec2(2.2, 3.6) + vec2(-time * 0.25, 0.0));
		float lip = smoothstep(0.10 + px, 0.0, abs(behind - 0.10 * power + (torn - 0.5) * 0.30) - 0.13 * power) * smoothstep(0.35, 0.80, power);
		float streak = vnoise(vec2(q.x * 0.55, q.y * 5.5 + torn * 0.5));
		float from = mix(0.46, 0.80, clamp(behind / 1.6, 0.0, 1.0));
		float trail = smoothstep(from, from + 0.22, streak * 0.75 + torn * 0.25) * smoothstep(0.0, 0.15, behind) * smoothstep(0.50, 0.95, power);
		result.y = max(lip, trail * 0.55);
	}
	return result;
}

// Where a river falls into the sea (WaterfallMeshes.cs) the water boils, rings run out from there, and torn foam drifts away and melts. The sea
// tile at the mouth knows the direction. x = white foam, y = light, stirred water around it.
vec2 river_foam(vec2 p, float time, float px) {
	vec2 tile = floor(p);
	vec2 foam = vec2(0.0);
	for (int y = -2; y <= 2; y++) {
		for (int x = -2; x <= 2; x++) {
			vec2 at = tile + vec2(float(x), float(y));
			vec4 flow = texelFetch(flow_map, ivec2(at), 0);
			if (abs(flow.a * 255.0 - 128.0) > 0.5) continue;
			int to = int(flow.r * 255.0 + 0.5) >> 4;
			vec2 dir = to == 1 ? vec2(-1.0, 0.0) : to == 2 ? vec2(1.0, 0.0) : to == 4 ? vec2(0.0, -1.0) : vec2(0.0, 1.0);
			vec2 d = p - at - 0.5;
			float along = dot(d, dir) + 0.68; // from the foot of the fall
			float across = dot(d, vec2(dir.y, -dir.x));
			// The fall is as wide as the river: distance from that line, and farther out the foam is carried along.
			float side = max(abs(across) - 0.26, 0.0);
			float far = length(vec2(side * 1.35, max(along, 0.0) * mix(1.0, 0.72, smoothstep(0.0, 1.2, along))));
			if (far > 1.25 || along < -0.5) continue;
			float seed = float(lattice_bits(uint(at.x) * 73856093u ^ uint(at.y) * 19349663u) >> 20u) / 200.0;
			float spread = across / (1.0 + max(along, 0.0) * 0.45);
			float torn = vnoise(vec2(along * 2.3 - time * 0.80 + seed, spread * 6.0 + seed)) * 0.58 + vnoise(vec2(along * 5.2 - time * 1.25, spread * 13.0 + seed)) * 0.42;
			float boil = vnoise(vec2(along * 8.0 - time * 1.6, across * 7.5 + seed)) * 0.55 + vnoise(vec2(along * 14.0 - time * 2.3 + seed, across * 15.0 + time * 0.5)) * 0.45;
			float dense = 1.0 - smoothstep(0.0, 1.05, far);
			float n = mix(torn, mix(torn, boil, 0.6), smoothstep(0.45, 0.10, far));
			float white = smoothstep(0.54, 0.65, n + dense * 0.50 - 0.16) * smoothstep(1.10, 0.70, far);
			white = max(white, smoothstep(0.17, 0.05, far + (boil - 0.5) * 0.22));
			float run = far * 4.3 - time * 0.55 + (torn - 0.5) * 0.9 + seed;
			float ring = smoothstep(0.17, 0.05, abs(fract(run) - 0.5)) * smoothstep(0.40, 0.60, boil * 0.35 + torn * 0.65) * smoothstep(1.20, 0.55, far) * smoothstep(0.15, 0.40, far) * resolved(px, 0.22);
			foam = max(foam, vec2(max(white, ring * 0.60), smoothstep(0.30, 0.80, torn * 0.45 + dense * 0.75) * smoothstep(1.15, 0.5, far)));
		}
	}
	return foam;
}

void fragment() {
	vec2 p = v_world.xz;
	float px = max(length(dFdx(p)), length(dFdy(p)));
	vec4 smooth_coast = texture_cubic(coast_map, p / map_size, map_size);
	vec4 coast = mix(smooth_coast, textureLod(coast_map, tile_uv(p / map_size, map_size), 0.0), TILE_SHAPE);
	// Beyond the map edge the last texel continues and the sea gets deeper, so no seam shows.
	float beyond = length(max(max(-p, p - map_size), vec2(0.0)));
	float inside = 1.0 - smoothstep(0.0, 1.0, beyond);
	float shore = coast.r * inside;
	float dist = min(smooth_coast.g * 12.0 + beyond, 12.0);
	float wob = wobble(p);
	float t = shore + wob * 0.06 * 4.0 * shore * (1.0 - shore);
	float off = smooth_coast.r * inside; // even slope, for everything that keeps a distance from the shore

	float time = air_sea_time;
	bool flat_view = air_eye.w > 0.5; // photo mode: the sea reaches to the horizon
	float fine = flat_view ? resolved(px, 9.0) : 1.0;
	float broad = fbm(p * 0.06 + vec2(time * 0.008, 0.0));
	float wavy = dist + (broad - 0.5) * 2.6 + (vnoise(p * 0.55) - 0.5) * 0.9;
	vec4 region = region_water(p, map_size);
	vec3 deep = in_region(c_deep, c_deep_regions, region);
	vec3 mid = in_region(c_mid, c_mid_regions, region);
	vec3 shallow = in_region(c_shallow, c_shallow_regions, region);
	vec3 c = mix(mid, deep, smoothstep(3.0, 8.5, wavy));
	c *= mix(1.0, 0.90 + 0.20 * fbm(p * 0.21 + vec2(-time * 0.015, time * 0.01)), fine);
	c = mix(shallow, c, smoothstep(0.3, 3.1, wavy));
	float caps = 0.0;
	float open_sea = smoothstep(0.8, 2.4, dist);
	if (open_sea > 0.0) {
		if (air_sea > 0.0) {
			vec3 wave = swell(p, time, px) * air_sea * open_sea;
			if (flat_view) wave *= resolved(px, SWELL_SPACING * 2.0);
			c = mix(c, shallow, wave.z * 0.42);
			c *= 1.0 + wave.x;
			// Only a really rough sea breaks.
			caps = wave.y * smoothstep(0.25, 0.8, air_sea) * mix(1.0, 0.5, smoothstep(0.03, 0.10, px));
		}
		float s = strokes(p, time, 0.75, 0.05 + px * 0.6) * 0.75;
		float small = resolved(px, 0.30);
		if (small > 0.0) s += strokes(p + 40.0, time * 1.2, 1.7, 0.07 + px * 0.9) * 0.40 * small;
		s *= mix(1.0, 0.38, smoothstep(0.035, 0.09, px)); // calm from far away
		s *= mix(0.25, 1.0, fine);
		c = mix(c, c_stroke, s * open_sea * 0.50);
		c = mix(c, c * 1.16, strokes(p.yx + 11.0, time * 0.7, 0.32, 0.12) * open_sea);
	}

	// Thresholds of t belong to TerrainField.ShoreFrom / ShoreTo (water line at about 0.61).
	// Foam: a solid lip at the waterline and one ring that washes in.
	float ragged = (vnoise(p * 4.3 + time * 0.15) - 0.5) * 0.12;
	float lip = 0.0;
	float white = 0.0;
	if (max(off, t) > 0.02) {
	float lap = 0.5 + 0.5 * sin(time * 0.9 + vnoise(p * 0.35) * 9.0);
	// The bank drops steeply, so the line is thin, uneven and open in places.
	float mouth = smoothstep(0.10, 0.45, coast.b);
	lip = smoothstep(0.545, 0.585, t + ragged * (0.75 + 0.6 * air_sea) + 0.085 * air_sea * lap) * mix(0.12, 1.0, smoothstep(0.34, 0.60, vnoise(p * 1.35 + time * 0.05)));
	lip *= 1.0 - mouth * smoothstep(0.42, 0.60, vnoise(p * 6.0 - time * 0.8)) * 0.8;
	float ring_at = mix(0.14, 0.36, lap);
	float ring = smoothstep(0.045 + 0.055 * air_sea, 0.0, abs(off + ragged * 0.9 - ring_at)) * smoothstep(0.0, 0.45, lap) * smoothstep(0.42, 0.58, vnoise(p * 1.9 + 5.0));
	white = clamp(lip * 0.92 + ring * mix(0.45, 0.85, air_sea), 0.0, 1.0);
	}
	if (smooth_coast.b > 0.01) {
		vec2 stirred = river_foam(p, time, px) * inside;
		c = mix(c, c_stroke, stirred.y * 0.55);
		white = max(white, stirred.x * 0.96);
	}
	white = max(white, caps * 0.85);
	if (air_rain > 0.0) c = mix(c, c_stroke, rain_rings(p, px) * 0.55);
	c = mix(c, c_foam, white);

	// Foam collar around everything that stands or floats in the water (rocks, piles, hulls).
	vec4 behind = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, textureLod(depth_map, SCREEN_UV, 0.0).r, 1.0);
	float below = sea_level - (INV_VIEW_MATRIX * vec4(behind.xyz / behind.w, 1.0)).y;
	float collar = smoothstep(0.13 + ragged * 0.5 + air_sea * (0.14 + ragged), 0.05, below) * step(0.0, below) * smoothstep(0.55, 0.40, t);
	// Seen flat the collar would stand there like a rim of ice: thinner, torn and moving.
	if (flat_view) collar *= smoothstep(0.10, 0.03, below + ragged * 0.3) * smoothstep(0.34, 0.66, vnoise(p * 5.0 + vec2(time * 0.22, -time * 0.15)) + 0.10 * sin(time * 0.9));
	c = mix(c, c_foam, collar * 0.75);

	// Sky and light of the hour lie on the water like glaze. In the clear afternoon there is none.
	if (flat_view) {
		// Seen flat the sea is a mirror, and the more so the lower the sun.
		vec3 look = eye_to(p, v_world.y);
		float tilt = (soft_noise(p * vec2(0.35, 0.8) + time * 0.05) - 0.5) * 2.0 * resolved(px, 6.0);
		float steep = pow(1.0 - max(-look.y, 0.0), 5.0);
		float share = mix(0.05, mix(0.36, 0.80, clamp(air_sky * 1.8, 0.0, 1.0)) * mix(1.0, 0.6, air_sea), steep) + air_sky * 0.16;
		share = clamp(share * (1.0 + tilt * 0.30), 0.0, 0.9) * (1.0 - max(white, collar * 0.75)) * mix(0.35, 1.0, smoothstep(0.3, 3.5, wavy));
		EMISSION = sky_mirror(look, tilt) * (1.0 + air_flash * 0.8) * share;
		c *= 1.0 - share;
	} else if (air_sky > 0.0) {
		float share = air_sky * mix(0.25, 1.0, smoothstep(0.3, 3.5, wavy)) * (0.80 + 0.40 * soft_noise(p * vec2(0.35, 0.8) + time * 0.05));
		share = clamp(share, 0.0, 0.9) * (1.0 - max(white, collar * 0.75));
		EMISSION = sky_at(p) * share;
		c *= 1.0 - share;
	}
	if (air_glint.a > 0.0) {
		float path = light_path(p);
		// Far out the strokes melt into one glow.
		if (flat_view) path *= 0.9;
		if (flat_view && path > 0.01) EMISSION += air_glint.rgb * air_glint.a * (1.0 - white) * path * (1.0 - resolved(px, 1.1)) * (0.55 + 0.45 * vnoise(vec2(SCREEN_UV.x * 90.0, SCREEN_UV.y * 520.0 + time * 1.3)));
		if (path > 0.01) EMISSION += air_glint.rgb * (light_strokes(p, path, px) * 0.85 + path * 0.10) * air_glint.a * smoothstep(0.2, 1.4, dist) * (1.0 - white);
	}
	ALBEDO = c;
	ROUGHNESS = 1.0;
	// The shelf shines through close to the shore.
	ALPHA = mix(0.80, 1.0, smoothstep(0.2, 1.8, dist));
	ALPHA = max(ALPHA, max(lip, collar));
}

void light() {
	DIFFUSE_LIGHT += clamp(dot(NORMAL, LIGHT), 0.0, 1.0) * mix(0.45, 1.0, ATTENUATION) * LIGHT_COLOR / PI;
}
