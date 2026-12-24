// Ground of the islands: meadow, forest floor, dry soil, steep coast, roads, fields and yards, blended per pixel from tile maps
// (TerrainMaps.cs) with painted edges close to the tiles. Mountains have their own mesh and shader (mountain.gdshader), here is only
// the grass they stand on.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, specular_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

uniform vec2 map_size = vec2(1.0);
// R land, G distance to land / 12, B river or lake
uniform sampler2D coast_map : filter_linear, repeat_disable, hint_default_black;
// R forest, G beach, B rock, A brown soil
uniform sampler2D ground_map : filter_linear, repeat_disable, hint_default_black;
// R earth road, G paved road, B field, A yard (building tile)
uniform sampler2D usage_map : filter_linear, repeat_disable, hint_default_black;

uniform vec3 c_forest : source_color;
uniform vec3 c_dry : source_color;
uniform vec3 c_soil : source_color;
uniform vec3 c_cliff_light : source_color;
uniform vec3 c_cliff : source_color;
uniform vec3 c_cliff_dark : source_color;
uniform vec3 c_shore : source_color;
uniform vec3 c_shore_wet : source_color;
uniform vec3 c_paved : source_color;
uniform vec3 c_seafloor : source_color;
uniform float land_level = 0.62;
uniform float sea_level = -0.45;
uniform float grid_strength = 0.2;
// 0 hidden, 1 shown (TerrainRenderer: while building, or always by setting).
uniform float grid_shown = 0.0;
// Off in the low quality.
varying vec3 v_world;
varying vec3 v_normal;

void vertex() {
	v_world = VERTEX;
	v_normal = NORMAL;
}

// Cost: every part first works out its mask from a few lookups, then paints only where the mask shows. A meadow pixel must not
// pay for coast, yards or the grid, and nothing is painted that a field or a road covers completely.
void fragment() {
	vec2 p = v_world.xz;
	float px = max(length(dFdx(v_world)), length(dFdy(v_world)));
	float over_sea = v_world.y - sea_level;
	// Deep sea floor: one colour.
	if (over_sea < -0.30) {
		ALBEDO = c_seafloor;
		ROUGHNESS = 1.0;
	} else {
	// Ragged edges: large bends plus small brush breaks.
	vec2 ragged = vec2(vnoise(p * 1.7), vnoise(p * 1.7 + 31.0)) - 0.5;
	float fray = vnoise(p * 7.5) - 0.5;
	vec4 g = texture_tiles(ground_map, (p + ragged * 0.16) / map_size, map_size);
	vec4 coast = texture_tiles(coast_map, p / map_size, map_size);
	vec4 u = textureLod(usage_map, tile_uv((p + ragged * 0.12) / map_size, map_size), 0.0);
	float slope = 1.0 - v_normal.y;

	// Coast (DD-089): ragged turf edge, earth face with strata and cracks, stones at the foot, dark wet band.
	float level = over_sea / (land_level - sea_level); // 0 sea, 1 building land
	float steep = smoothstep(0.10, 0.45, slope);
	float shore = smoothstep(0.01, 0.06, g.g);
	if (shore > 0.0) shore *= 1.0 - smoothstep(0.84, 0.92, level + (vnoise(p * 5.5) - 0.5) * 0.20);

	// Use: yards, fields, roads.
	float yard = 0.0;
	if (u.a > 0.0) {
		yard = smoothstep(0.38, 0.80, u.a + (fbm(p * 1.6 + 2.0) - 0.5) * 0.9);
		yard *= 1.0 - shore * steep * 0.85; // not on the face of the coast
	}
	float field = u.b > 0.01 ? smoothstep(0.44, 0.56, textureLod(usage_map, (p + ragged * 0.10) / map_size, 0.0).b + fray * 0.08) : 0.0;
	float road = u.r + fray * 0.16;
	float trodden = smoothstep(0.52, 0.64, road);
	float paved = u.g > 0.01 ? smoothstep(0.50, 0.58, u.g + fray * 0.10) : 0.0;

	vec3 c = vec3(0.0);
	if (max(max(field, trodden), paved) < 1.0) {
		c = meadow(p, px);
		float dry = smoothstep(0.35, 0.65, g.a + fray * 0.25);
		if (dry > 0.0) c = mix(c, mix(c_dry * (0.86 + 0.28 * fbm(p * 0.6 + 4.0)), c, 0.22), dry * 0.88);
		float forest = smoothstep(0.30, 0.70, g.r + fray * 0.3);
		if (forest > 0.0) c = mix(c, c_forest * (0.82 + 0.36 * fbm(p * 1.1)), forest * 0.80);
		if (shore > 0.0) {
			float strata = vnoise3(v_world * vec3(1.4, 9.0, 1.4) + 3.0);
			float cracks = vnoise3(v_world * vec3(6.0, 1.3, 6.0));
			float fine = resolved(px, 0.16);
			vec3 face = mix(c_cliff_dark, c_cliff, smoothstep(0.22, 0.52, mix(0.5, cracks * 0.65 + strata * 0.35, 0.35 + 0.65 * fine)));
			face = mix(face, c_cliff_light, smoothstep(0.54, 0.78, strata * 0.55 + cracks * 0.45) * 0.80);
			face = mix(face, c_cliff_light, (1.0 - steep) * 0.35);
			// Shade right below the overhanging turf.
			face = mix(face, c_cliff_dark, smoothstep(0.66, 0.86, level) * steep * 0.55);
			// Rubble at the foot: single stones of different size in dark earth.
			float foot = smoothstep(0.40, 0.22, level + fray * 0.14);
			if (foot > 0.0) {
				face = mix(face, mix(c_cliff_dark, c_cliff, 0.25 + 0.35 * cracks), foot * 0.8);
				vec2 cell = cells(p * 3.4 + vec2(vnoise(p * 3.0), vnoise(p * 3.0 + 9.0)) * 0.7);
				float stone = smoothstep(0.44, 0.34, cell.x + (0.75 - cell.y) * 0.25) * step(0.74, cell.y);
				face = mix(face, c_shore * (0.82 + 0.30 * cell.y + 0.25 * (v_normal.y - 0.7)), stone * foot * mix(0.4, 0.9, fine));
			}
			// Reefs and mountains at the sea stand on stone, not on earth.
			float stony = g.b > 0.05 ? smoothstep(0.12, 0.34, g.b + fray * 0.20) : 0.0;
			if (stony > 0.0) face = mix(face, c_shore * (0.72 + 1.5 * dot(face, vec3(0.30, 0.59, 0.11))), stony);
			face = mix(face, c_shore_wet, smoothstep(0.090, 0.030, over_sea + fray * 0.05) * 0.85);
			c = mix(c, face, shore);
		}
		if (coast.b > 0.25) {
			float bank = smoothstep(0.30, 0.52, coast.b + wobble(p) * 0.05);
			c = mix(c, mix(c_dirt_dark, c_cliff_dark, 0.35), bank * 0.85);
			c = mix(c, c_shore_wet, smoothstep(0.045, 0.005, v_world.y + fray * 0.03) * bank * 0.6);
		}
	}

	// Trodden earth is shared by yards, roads and the edge of paving.
	float edging = u.g > 0.01 ? smoothstep(0.42, 0.52, u.g + fray * 0.10) : 0.0;
	vec3 earth = max(max(yard, trodden), edging) > 0.0 ? bare_earth(p, px) : vec3(0.0);
	c = mix(c, earth, yard * 0.62);
	if (field > 0.0) {
		float furrow = sin(p.x * 6.2832 * 3.0 + sin(p.y * 1.7) * 0.5);
		c = mix(c, c_soil * (0.86 + 0.30 * fbm(p * 2.0)) * (1.0 + furrow * 0.17 * resolved(px, 0.33)), field);
	}
	c = mix(c, c * 0.80, smoothstep(0.42, 0.56, road) * 0.6);
	c = mix(c, earth, trodden);
	if (edging > 0.0) {
		vec2 cell = cells(p * 5.5);
		float show = resolved(px, 0.18);
		vec3 stone = c_paved * (1.0 + (cell.y - 0.5) * 0.26 * show) * (1.0 - smoothstep(0.34, 0.62, cell.x) * 0.45 * show);
		stone *= 0.92 + 0.16 * fbm(p);
		c = mix(c, earth * 0.85, edging);
		c = mix(c, stone, paved);
	}

	// Tile grid: soft brush lines and a hint of a checker, so tiles can be counted while building.
	if (grid_shown > 0.0) {
		float laid = max(smoothstep(0.42, 0.60, road), smoothstep(0.42, 0.58, u.g));
		float free = (1.0 - laid * 0.65) * (1.0 - yard * 0.5) * (1.0 - step(0.5, u.b)) * smoothstep(0.02, 0.07, over_sea) * (1.0 - steep * shore * 0.7);
		vec2 edge = abs(fract(p + ragged.yx * 0.05 + fray * 0.02) - 0.5);
		float width = max(0.022, px * 0.8);
		float line = smoothstep(width * 1.7, width * 0.5, 0.5 - max(edge.x, edge.y));
		line *= mix(0.55, 1.0, smoothstep(0.25, 0.60, vnoise(p * 2.6 + 9.0))) * smoothstep(0.13, 0.045, px);
		float checker = mod(floor(p.x) + floor(p.y), 2.0) - 0.5;
		c *= 1.0 + grid_shown * free * (checker * 0.035 - line * grid_strength );
	}

	NORMAL = normalize((VIEW_MATRIX * vec4(v_normal, 0.0)).xyz);

	// Below the water line.
	c = mix(c, c_seafloor, smoothstep(-0.02, -0.30, over_sea));

	vec3 lamps = lamp_light(v_world);
	EMISSION = c * lamps;
	if (air_wet > 0.0 && over_sea > 0.0) {
		c = soaked(c, air_wet * (1.0 - 0.35 * field));
		EMISSION = c * lamps;
		// Puddles stand where people and carts have trodden the ground, a few in the meadow. They mirror the sky and the lamps.
		float hollow = max(max(trodden, paved * 0.85), max(yard * 0.8, 0.30)) * (1.0 - field) * (1.0 - smoothstep(0.02, 0.10, slope));
		float water = air_puddles < 0.5 ? 0.0 : smoothstep(0.02, 0.09, vnoise(p * 1.05 + 7.0) * 0.66 + vnoise(p * 2.7 + 3.0) * 0.34 - 1.06 + hollow * 0.50 * air_wet);
		if (water > 0.0) {
			vec3 mirror = sky_at(p) * 0.62 + lamps * 0.55 + vec3(rain_rings(p, px)) * 0.16 * air_tint;
			if (air_glint.a > 0.0) mirror += air_glint.rgb * light_path(p) * air_glint.a * 0.5;
			EMISSION = mix(EMISSION, mirror, water * 0.80);
			c *= 1.0 - water * 0.70;
		}
		EMISSION += sky_at(p) * 0.05 * air_wet * (1.0 - water);
	}
	ALBEDO = c;
	ROUGHNESS = 1.0;
	}
}

void light() {
	const float wrap = 0.12;
	float d = clamp((dot(NORMAL, LIGHT) + wrap) / (1.0 + wrap), 0.0, 1.0);
	DIFFUSE_LIGHT += d * ATTENUATION * LIGHT_COLOR / PI;
}
