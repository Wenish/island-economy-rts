// Ground of the islands: meadow, forest floor, dry soil, sand, rock, roads, fields and yards, blended per pixel from
// tile maps (TerrainMaps.cs) with painted edges close to the tiles.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, specular_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

uniform vec2 map_size = vec2(1.0);
// R land, G distance to land / 12, B river or lake, A unused
uniform sampler2D coast_map : filter_linear, repeat_disable, hint_default_black;
// R forest, G beach, B rock, A brown soil
uniform sampler2D ground_map : filter_linear, repeat_disable, hint_default_black;
// R earth road, G paved road, B field, A yard (building tile)
uniform sampler2D usage_map : filter_linear, repeat_disable, hint_default_black;

uniform vec3 c_forest : source_color;
uniform vec3 c_dry : source_color;
uniform vec3 c_soil : source_color;
uniform vec3 c_sand : source_color;
uniform vec3 c_sand_wet : source_color;
uniform vec3 c_rock_light : source_color;
uniform vec3 c_rock : source_color;
uniform vec3 c_rock_dark : source_color;
uniform vec3 c_paved : source_color;
uniform vec3 c_seafloor : source_color;
uniform float land_level = 0.52;
uniform float grid_strength = 0.2;
// 0 hidden, 1 shown (TerrainRenderer: while building, or always by setting).
uniform float grid_shown = 0.0;

varying vec3 v_world;
varying vec3 v_normal;

void vertex() {
	v_world = VERTEX;
	v_normal = NORMAL;
}

void fragment() {
	vec2 p = v_world.xz;
	float px = max(length(dFdx(v_world)), length(dFdy(v_world)));
	// Ragged edges: large bends plus small brush breaks.
	vec2 ragged = vec2(vnoise(p * 1.7), vnoise(p * 1.7 + 31.0)) - 0.5;
	float fray = vnoise(p * 7.5) - 0.5;
	vec2 uv = (p + ragged * 0.16) / map_size;
	vec4 g = texture_tiles(ground_map, uv, map_size);
	vec4 coast = texture_tiles(coast_map, p / map_size, map_size);

	vec3 c = meadow(p, px);
	float dry = smoothstep(0.35, 0.65, g.a + fray * 0.25);
	vec3 dry_c = c_dry * (0.86 + 0.28 * fbm(p * 0.6 + 4.0));
	c = mix(c, mix(dry_c, c, 0.22), dry * 0.88);
	float forest = smoothstep(0.30, 0.70, g.r + fray * 0.3);
	c = mix(c, c_forest * (0.82 + 0.36 * fbm(p * 1.1)), forest * 0.80);

	// Shore: dry sand, then a dark wet band at the water line.
	float beach = smoothstep(0.30, 0.42, g.g + fray * 0.14);
	vec3 sand = c_sand * (0.92 + 0.14 * fbm(p * 0.8)) * (1.0 + (vnoise(p * 11.0) - 0.5) * 0.06 * resolved(px, 0.1));
	c = mix(c, sand, beach);
	// Bank between beach and plateau: earth under the turf, shaded sand on the slope.
	float steep = smoothstep(0.04, 0.22, 1.0 - v_normal.y);
	c = mix(c, c_sand_wet, steep * beach * 0.35);
	float height = v_world.y / land_level + fray * 0.10;
	float bank_face = smoothstep(0.02, 0.10, g.g) * smoothstep(0.50, 0.66, height) * smoothstep(0.97, 0.88, height);
	vec3 earth = mix(c_dirt_dark, c_dirt, smoothstep(0.55, 0.85, height + (vnoise(p * 9.0) - 0.5) * 0.25));
	c = mix(c, earth, bank_face);
	float bank = smoothstep(0.30, 0.52, coast.b + wobble(p) * 0.05);
	c = mix(c, mix(c_dirt_dark, c_sand_wet, 0.45), bank * 0.85);
	c = mix(c, c_sand_wet, smoothstep(0.045, 0.005, v_world.y + fray * 0.03) * max(beach, bank));

	// Use: yards, fields, roads.
	vec2 uv_use = tile_uv((p + ragged * 0.12) / map_size, map_size);
	vec4 u = textureLod(usage_map, uv_use, 0.0);
	float yard = smoothstep(0.38, 0.80, u.a + (fbm(p * 1.6 + 2.0) - 0.5) * 0.9);
	c = mix(c, bare_earth(p, px), yard * 0.62);
	if (u.b > 0.01) {
		float field = smoothstep(0.44, 0.56, textureLod(usage_map, (p + ragged * 0.10) / map_size, 0.0).b + fray * 0.08);
		float furrow = sin(p.x * 6.2832 * 3.0 + sin(p.y * 1.7) * 0.5);
		vec3 soil = c_soil * (0.86 + 0.30 * fbm(p * 2.0)) * (1.0 + furrow * 0.17 * resolved(px, 0.33));
		c = mix(c, soil, field);
	}
	float road = u.r + fray * 0.16;
	c = mix(c, c * 0.80, smoothstep(0.42, 0.56, road) * 0.6);
	c = mix(c, bare_earth(p, px), smoothstep(0.52, 0.64, road));
	if (u.g > 0.01) {
		float pav = u.g + fray * 0.10;
		vec2 cell = cells(p * 5.5);
		float show = resolved(px, 0.18);
		vec3 stone = c_paved * (1.0 + (cell.y - 0.5) * 0.26 * show) * (1.0 - smoothstep(0.34, 0.62, cell.x) * 0.45 * show);
		stone *= 0.92 + 0.16 * fbm(p);
		c = mix(c, bare_earth(p, px) * 0.85, smoothstep(0.42, 0.52, pav));
		c = mix(c, stone, smoothstep(0.50, 0.58, pav));
	}

	// Tile grid: soft brush lines and a hint of a checker, so tiles can be counted while building.
	float laid = max(smoothstep(0.42, 0.60, road), smoothstep(0.42, 0.58, u.g));
	float free = (1.0 - laid * 0.65) * (1.0 - yard * 0.5) * (1.0 - step(0.5, u.b)) * smoothstep(0.0, 0.05, v_world.y);
	vec2 edge = abs(fract(p + ragged.yx * 0.05 + fray * 0.02) - 0.5);
	float width = max(0.022, px * 0.8);
	float line = smoothstep(width * 1.7, width * 0.5, 0.5 - max(edge.x, edge.y));
	line *= mix(0.55, 1.0, smoothstep(0.25, 0.60, vnoise(p * 2.6 + 9.0))) * smoothstep(0.13, 0.045, px);
	float checker = mod(floor(p.x) + floor(p.y), 2.0) - 0.5;
	c *= 1.0 + grid_shown * free * (checker * 0.035 - line * grid_strength * mix(1.0, 0.75, beach));

	// Rock: every mountain face, with grass creeping up its foot.
	float slope = 1.0 - v_normal.y;
	float rock = smoothstep(0.42, 0.62, g.b + fray * 0.35 + slope * 0.35);
	rock = max(rock, smoothstep(0.20, 0.38, v_world.y - land_level + fray * 0.12));
	float bands = vnoise3(v_world * vec3(1.1, 2.6, 1.1));
	float dabs = vnoise3(v_world * 5.0);
	vec3 r = mix(c_rock_dark, c_rock, smoothstep(0.10, 0.55, v_normal.y + (bands - 0.5) * 0.45));
	r = mix(r, c_rock_light, smoothstep(0.62, 0.95, v_normal.y + (bands - 0.5) * 0.35));
	r *= 1.0 + (dabs - 0.5) * 0.16 * resolved(px, 0.2);
	float moss = smoothstep(0.58, 0.72, vnoise(p * 1.3 + 40.0)) * smoothstep(0.55, 0.85, v_normal.y) * smoothstep(2.0, 0.6, v_world.y - land_level);
	r = mix(r, meadow(p, px) * 0.92, moss * 0.65);
	c = mix(c, r, rock);

	// Below the water line.
	c = mix(c, c_seafloor, smoothstep(-0.02, -0.30, v_world.y));

	ALBEDO = c;
	ROUGHNESS = 1.0;
}

void light() {
	float d = clamp((dot(NORMAL, LIGHT) + 0.12) / 1.12, 0.0, 1.0);
	DIFFUSE_LIGHT += d * ATTENUATION * LIGHT_COLOR / PI;
}
