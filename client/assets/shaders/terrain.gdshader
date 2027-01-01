// Ground of the islands: meadow, forest floor, dry soil, steep coast, roads, fields and yards, blended per pixel from tile maps
// (TerrainMaps.cs) with painted edges close to the tiles. Mountains have their own mesh and shader (mountain.gdshader), here is only
// the grass they stand on.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, specular_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"
#include "res://assets/shaders/paving.gdshaderinc"

uniform vec2 map_size = vec2(1.0);
// R land, G distance to land / 12, B river or lake
uniform sampler2D coast_map : filter_linear, repeat_disable, hint_default_black;
// R forest, G beach, B rock, A brown soil
uniform sampler2D ground_map : filter_linear, repeat_disable, hint_default_black;
// R road coverage, G paving weight (half under meshes), B field, A yard (building tile)
uniform sampler2D usage_map : filter_linear, repeat_disable, hint_default_black;

// Plazas and marketplaces, read per tile (TerrainMaps.Lay): R finish (bits 0-2), marketplace turned (3), sides towards open land (4-7),
// G sides and corners where the area ends, BA place in the marketplace
uniform sampler2D laid_map : filter_nearest, repeat_disable, hint_default_black;

uniform vec3 c_forest : source_color;
uniform vec3 c_dry : source_color;
uniform vec3 c_soil : source_color;
uniform vec3 c_cliff_light : source_color;
uniform vec3 c_cliff : source_color;
uniform vec3 c_cliff_dark : source_color;
uniform vec3 c_shore : source_color;
uniform vec3 c_shore_wet : source_color;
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
	int row = region_row(p);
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
	// Blend the two finishes over a continuous bed, including at mixed junctions.
	float paving = smoothstep(0.33, 0.67, u.g / max(u.r, 0.01) + fray * 0.16);
	float paved = paving * smoothstep(0.50, 0.58, u.r + fray * 0.10);

	// Plazas and marketplaces fill their tiles exactly, up to a border of stones.
	int finish = 0;
	int open = 0;
	int wild = 0;
	bool across = false;
	float border = 9.0;
	float plaza = 0.0;
	vec2 from_middle = vec2(0.0);
	if (u.r > 0.3) {
		ivec4 laid = ivec4(texelFetch(laid_map, ivec2(floor(p)), 0) * 255.0 + 0.5);
		finish = laid.r & 7;
		if (finish > 0) {
			open = laid.g;
			wild = laid.r >> 4;
			from_middle = fract(p) - 0.5 + vec2(laid.ba - 128) * 0.5;
			if ((laid.r & 8) != 0) from_middle = from_middle.yx;
			border = laid_edge(fract(p), open, wild, across) + (vnoise(p * 6.0) - 0.5) * 0.014;
			plaza = smoothstep(0.0, 0.008 + px * 0.8, border);
		}
	}

	vec3 c = vec3(0.0);
	if (max(max(field, trodden), max(paved, plaza)) < 1.0) {
		c = meadow(p, px);
		float dry = smoothstep(0.35, 0.65, g.a + fray * 0.25);
		if (dry > 0.0) c = mix(c, mix(regional(R_DRY, c_dry, row) * (0.86 + 0.28 * fbm(p * 0.6 + 4.0)), c, 0.22), dry * 0.88);
		float forest = smoothstep(0.30, 0.70, g.r + fray * 0.3);
		if (forest > 0.0) c = mix(c, regional(R_FOREST, c_forest, row) * (0.82 + 0.36 * fbm(p * 1.1)), forest * 0.80);
		if (shore > 0.0) {
			vec3 cliff_light = regional(R_CLIFF_LIGHT, c_cliff_light, row);
			vec3 cliff_dark = regional(R_CLIFF_DARK, c_cliff_dark, row);
			vec3 cliff = regional(R_CLIFF, c_cliff, row);
			vec3 shore_wet = regional(R_SHORE_WET, c_shore_wet, row);
			vec3 shore_stone = regional(R_SHORE, c_shore, row);
			float strata = vnoise3(v_world * vec3(1.4, 9.0, 1.4) + 3.0);
			float cracks = vnoise3(v_world * vec3(6.0, 1.3, 6.0));
			float fine = resolved(px, 0.16);
			vec3 face = mix(cliff_dark, cliff, smoothstep(0.22, 0.52, mix(0.5, cracks * 0.65 + strata * 0.35, 0.35 + 0.65 * fine)));
			face = mix(face, cliff_light, smoothstep(0.54, 0.78, strata * 0.55 + cracks * 0.45) * 0.80);
			face = mix(face, cliff_light, (1.0 - steep) * 0.35);
			// Shade right below the overhanging turf.
			face = mix(face, cliff_dark, smoothstep(0.66, 0.86, level) * steep * 0.55);
			// Rubble at the foot: single stones of different size in dark earth.
			float foot = smoothstep(0.40, 0.22, level + fray * 0.14);
			if (foot > 0.0) {
				face = mix(face, mix(cliff_dark, cliff, 0.25 + 0.35 * cracks), foot * 0.8);
				vec2 cell = cells(p * 3.4 + vec2(vnoise(p * 3.0), vnoise(p * 3.0 + 9.0)) * 0.7);
				float stone = smoothstep(0.44, 0.34, cell.x + (0.75 - cell.y) * 0.25) * step(0.74, cell.y);
				face = mix(face, shore_stone * (0.82 + 0.30 * cell.y + 0.25 * (v_normal.y - 0.7)), stone * foot * mix(0.4, 0.9, fine));
			}
			// Reefs and mountains at the sea stand on stone, not on earth.
			float stony = g.b > 0.05 ? smoothstep(0.12, 0.34, g.b + fray * 0.20) : 0.0;
			if (stony > 0.0) face = mix(face, shore_stone * (0.72 + 1.5 * dot(face, vec3(0.30, 0.59, 0.11))), stony);
			face = mix(face, shore_wet, smoothstep(0.090, 0.030, over_sea + fray * 0.05) * 0.85);
			c = mix(c, face, shore);
		}
		if (coast.b > 0.25) {
			vec3 dirt_dark = regional(R_DIRT_DARK, c_dirt_dark, row);
			vec3 cliff_dark = regional(R_CLIFF_DARK, c_cliff_dark, row);
			vec3 shore_wet = regional(R_SHORE_WET, c_shore_wet, row);
			float bank = smoothstep(0.30, 0.52, coast.b + wobble(p) * 0.05);
			c = mix(c, mix(dirt_dark, cliff_dark, 0.35), bank * 0.85);
			c = mix(c, shore_wet, smoothstep(0.045, 0.005, v_world.y + fray * 0.03) * bank * 0.6);
		}
	}

	// Trodden earth is shared by yards, roads and the edge of paving.
	float edging = paving * smoothstep(0.46, 0.56, u.r + fray * 0.14);
	vec3 earth = plaza < 1.0 && max(max(yard, trodden), edging) > 0.0 ? bare_earth(p, px) : vec3(0.0);
	c = mix(c, earth, yard * 0.62);
	if (field > 0.0) {
		float furrow = sin(p.x * 6.2832 * 3.0 + sin(p.y * 1.7) * 0.5);
		c = mix(c, regional(R_SOIL, c_soil, row) * (0.86 + 0.30 * fbm(p * 2.0)) * (1.0 + furrow * 0.17 * resolved(px, 0.33)), field);
	}
	c = mix(c, c * 0.80, smoothstep(0.42, 0.56, road) * 0.6);
	c = mix(c, earth, trodden);
	if (edging > 0.0) {
		c = mix(c, earth * 0.82, edging);
		if (plaza < 1.0) {
			// Whole stones are there or missing, so the paving ends stone by stone in the grass and not along a line.
			vec2 middle;
			vec2 stone = cobble_at(p, middle);
			vec2 there = textureLod(usage_map, tile_uv((p + middle + ragged * 0.08) / map_size, map_size), 0.0).rg;
			float whole = step(0.50 + (stone.y - 0.5) * 0.24, there.r) * step(0.55 + (stone.y - 0.5) * 0.08, there.g / max(there.r, 0.01));
			float edge = smoothstep(0.95, 0.60, there.r);
			vec3 rock = mix(c_paved, c_paving_warm, smoothstep(0.55, 0.95, stone.y) * 0.55);
			rock = mix(rock, c_paving_dark, step(stone.y, 0.14) * 0.45);
			rock *= 0.90 + 0.20 * vnoise(p * 0.8 + 13.0);
			rock = mix(rock, earth, edge * 0.22);
			float show = resolved(px, 0.15);
			whole *= mix(1.0, smoothstep(0.0, 0.018 + px * 0.6, stone.x), edge); // grass and earth reach between the outer stones
			c = mix(c, cobbles(rock, stone, middle, max(moss_at(p), edge * 0.8), px), mix(paved, whole, show));
		}
	}
	if (plaza > 0.0) {
		float moss = max(moss_at(p) * 0.8, smoothstep(0.16, 0.0, border) * 0.5);
		c = mix(c, laid_floor(finish, p, from_middle, border, across, moss, px), plaza);
		// Tufts of grass grow over the border where the land is open.
		if (wild > 0 && border < 0.16) {
			vec2 f = fract(p);
			float side_x = min((wild & 1) != 0 ? f.x : 9.0, (wild & 2) != 0 ? 1.0 - f.x : 9.0);
			float side_z = min((wild & 4) != 0 ? f.y : 9.0, (wild & 8) != 0 ? 1.0 - f.y : 9.0);
			float side = max(side_x, side_z) < 0.20 ? border : min(side_x, side_z);
			float reach = smoothstep(0.40, 0.75, vnoise(p * 2.6 + 5.0)) * 0.065 * (0.35 + 1.1 * vnoise(p * 12.0));
			float tuft = smoothstep(0.022, -0.014, side - reach);
			if (tuft > 0.0) c = mix(c, meadow(p, px) * 0.94, tuft);
		}
	}

	// Tile grid: soft brush lines and a hint of a checker, so tiles can be counted while building.
	if (grid_shown > 0.0) {
		float used = smoothstep(0.42, 0.60, road);
		float free = (1.0 - used * 0.65) * (1.0 - yard * 0.5) * (1.0 - step(0.5, u.b)) * smoothstep(0.02, 0.07, over_sea) * (1.0 - steep * shore * 0.7);
		vec2 edge = abs(fract(p + ragged.yx * 0.05 + fray * 0.02) - 0.5);
		float width = max(0.022, px * 0.8);
		float line = smoothstep(width * 1.7, width * 0.5, 0.5 - max(edge.x, edge.y));
		line *= mix(0.55, 1.0, smoothstep(0.25, 0.60, vnoise(p * 2.6 + 9.0))) * smoothstep(0.13, 0.045, px);
		float checker = mod(floor(p.x) + floor(p.y), 2.0) - 0.5;
		c *= 1.0 + grid_shown * free * (checker * 0.035 - line * grid_strength) * (1.0 + air_night * 1.3);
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
		float hollow = max(max(trodden * (1.0 - plaza * 0.35), paved * 0.85), max(yard * 0.8, 0.30)) * (1.0 - field) * (1.0 - smoothstep(0.02, 0.10, slope));
		float water = air_puddles < 0.5 ? 0.0 : smoothstep(0.02, 0.09, soft_noise(p * 1.05 + 7.0) - 1.06 + hollow * 0.50 * air_wet);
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
