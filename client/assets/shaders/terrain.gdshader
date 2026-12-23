// Ground of the islands: meadow, forest floor, dry soil, steep coast, rock, roads, fields and yards, blended per pixel from
// tile maps (TerrainMaps.cs) with painted edges close to the tiles.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, specular_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

uniform vec2 map_size = vec2(1.0);
// R land, G distance to land / 12, B river or lake, A ore in the rock (0.5 iron, 1 gold)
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
uniform vec3 c_rock_light : source_color;
uniform vec3 c_rock : source_color;
uniform vec3 c_rock_dark : source_color;
uniform vec3 c_iron : source_color;
uniform vec3 c_gold : source_color;
uniform vec3 c_paved : source_color;
uniform vec3 c_seafloor : source_color;
uniform float land_level = 0.62;
uniform float sea_level = -0.45;
uniform float grid_strength = 0.2;
// 0 hidden, 1 shown (TerrainRenderer: while building, or always by setting).
uniform float grid_shown = 0.0;

varying vec3 v_world;
varying vec3 v_normal;
varying float v_rock;
varying vec3 v_smooth;

void vertex() {
	v_world = VERTEX;
	v_normal = NORMAL;
}

// Hewn faces of the rock: irregular planes, each leaning its own way. The edges are straight and sharp at any angle, because
// they do not depend on the mesh. xy lean, z brightness of the plane. width: softening of the edges, about a pixel.
vec3 facets(vec2 p, float width) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	float best = 8.0;
	float second = 8.0;
	vec2 a = i;
	vec2 b = i;
	vec2 ra = vec2(0.0);
	vec2 rb = vec2(0.0);
	for (int y = -1; y <= 1; y++) {
		for (int x = -1; x <= 1; x++) {
			vec2 g = vec2(float(x), float(y));
			vec2 r = g + hash22(i + g) * 0.8 + 0.1 - f;
			float d = dot(r, r);
			if (d < best) { second = best; b = a; rb = ra; best = d; a = i + g; ra = r; }
			else if (d < second) { second = d; b = i + g; rb = r; }
		}
	}
	// Distance to the edge between the two nearest planes.
	float gap = (second - best) / max(2.0 * length(rb - ra), 0.001);
	vec3 one = vec3(hash22(a + 3.3) - 0.5, hash12(a + 5.1) - 0.5);
	vec3 two = vec3(hash22(b + 3.3) - 0.5, hash12(b + 5.1) - 0.5);
	return mix(two, one, 0.5 + 0.5 * clamp(gap / width, 0.0, 1.0));
}

// Cost: every part first works out its mask from a few lookups, then paints only where the mask shows. A meadow pixel must not
// pay for rock, coast, yards or the grid, and nothing is painted that rock, a field or a road covers completely.
void fragment() {
	vec2 p = v_world.xz;
	float px = max(length(dFdx(v_world)), length(dFdy(v_world)));
	float over_sea = v_world.y - sea_level;
	// Deep sea floor: one colour.
	if (over_sea < -0.30) {
		v_rock = 0.0;
		v_smooth = NORMAL;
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
	float rise = v_world.y - land_level;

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

	float rock = smoothstep(0.42, 0.62, g.b + fray * 0.35 + slope * 0.35);
	rock = max(rock, smoothstep(0.20, 0.38, rise + fray * 0.12));
	// The floor in front of a mine or quarry is trodden earth.
	rock *= 1.0 - yard * smoothstep(0.16, 0.03, rise);

	vec3 c = vec3(0.0);
	if (rock < 1.0) {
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
					float stone = smoothstep(0.44, 0.34, cell.x + (0.75 - cell.y) * 0.25) * step(0.45, cell.y);
					face = mix(face, c_shore * (0.82 + 0.30 * cell.y + 0.25 * (v_normal.y - 0.7)), stone * foot * mix(0.4, 0.9, fine));
				}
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
	}

	// Rock: every mountain face, with grass creeping up its foot.
	vec3 n = v_normal;
	if (rock > 0.0) {
		float hewn = 0.0;
		if (g.b > 0.05) {
			// Bent a little, so no plane is a perfect polygon. Large planes first, chips on them.
			vec2 bent = p + (vec2(vnoise(p * 1.1 + 3.0), vnoise(p * 1.1 + 57.0)) - 0.5) * 0.5;
			vec3 large = facets(bent * 1.25, px * 1.25);
			float small = resolved(px, 0.32);
			vec3 chips = small > 0.0 ? facets(bent * 3.1 + 13.0, px * 3.1) * small : vec3(0.0);
			vec2 lean = large.xy * 1.5 + chips.xy * 0.75;
			hewn = large.z * 0.20 + chips.z * 0.12;
			n = normalize(v_normal + vec3(lean.x, 0.0, lean.y) * smoothstep(0.03, 0.25, slope));
		}
		float bands = vnoise3(v_world * vec3(1.1, 1.6, 1.1));
		float dabs = vnoise3(v_world * 5.0);
		// Cracks run down the faces, wide ones first.
		float crack = vnoise3(v_world * vec3(3.4, 0.55, 3.4) + 7.0);
		vec3 r = mix(c_rock, c_rock_light, smoothstep(0.35, 0.90, n.y + (bands - 0.5) * 0.45) * 0.75);
		r = mix(r, c_rock_dark, smoothstep(0.50, 0.26, crack) * smoothstep(0.10, 0.40, slope) * 0.75);
		float fissured = smoothstep(0.15, 0.45, slope) * 0.45 * resolved(px, 0.14);
		if (fissured > 0.0) r = mix(r, c_rock_dark, smoothstep(0.42, 0.24, vnoise3(v_world * vec3(8.0, 1.1, 8.0) + 19.0)) * fissured);
		// Pale, weathered summits; damp and earthy at the foot.
		r = mix(r, c_rock_light * 1.22, smoothstep(1.4, 4.6, rise + (bands - 0.5) * 1.8 + (crack - 0.5) * 1.2) * 0.80);
		r = mix(r, mix(c_rock_dark, c_dirt_dark, 0.35), smoothstep(0.75, 0.05, rise + (dabs - 0.5) * 0.4) * 0.40);
		r *= 1.0 + hewn + (dabs - 0.5) * 0.14 * resolved(px, 0.2);
		// Ore: thin veins in a few places, with a stained seam around them.
		float ore = texelFetch(coast_map, ivec2(clamp(p, vec2(0.0), map_size - 1.0)), 0).a;
		if (ore > 0.25) {
			// Short streaks and specks in the cracks, so they run down the face like everything else on it.
			float where = smoothstep(0.46, 0.66, vnoise(p * 0.85 + 90.0)) * smoothstep(0.15, 0.50, rise);
			float seam = vnoise3(v_world * vec3(3.4, 0.7, 3.4) + 60.0);
			float streak = vnoise3(v_world * vec3(9.0, 1.6, 9.0) + 23.0);
			vec3 metal = ore > 0.75 ? c_gold : c_iron;
			r = mix(r, r * mix(vec3(1.0), metal * 1.6, 0.6), smoothstep(0.52, 0.76, seam) * where * 0.55);
			r = mix(r, metal * (0.92 + hewn), smoothstep(0.69, 0.75, streak * 0.75 + seam * 0.25 + (dabs - 0.5) * 0.10) * where * resolved(px, 0.10) * 0.85);
		}
		// Grass on ledges and up the gullies, less with height.
		// It lies on the planes that face up and ends in ragged tufts.
		float moss = vnoise(p * 1.3 + 40.0) + (v_normal.y - 0.55) * 0.35 + (n.y - 0.60) * 0.30 + fray * 0.16 - smoothstep(0.5, 2.4, rise) * 0.38;
		moss = smoothstep(0.58, 0.64, moss) * smoothstep(0.32, 0.46, v_normal.y) * smoothstep(-0.25, -0.05, rise); // none at the sea
		if (moss > 0.0) r = mix(r, meadow(p, px) * 0.86, moss * 0.85);
		c = mix(c, r, rock);
		n = normalize(mix(v_normal, n, rock * (1.0 - moss * 0.65)));
	}
	v_rock = rock;
	v_smooth = normalize((VIEW_MATRIX * vec4(v_normal, 0.0)).xyz);
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);

	// Below the water line.
	c = mix(c, c_seafloor, smoothstep(-0.02, -0.30, over_sea));

	ALBEDO = c;
	ROUGHNESS = 1.0;
	}
}

void light() {
	// Rock gets dark before its own shadow begins: that one follows the triangles of the mesh and has jagged edges and stripes.
	float wrap = mix(0.12, -0.04, v_rock);
	float d = clamp((dot(NORMAL, LIGHT) + wrap) / (1.0 + wrap), 0.0, 1.0);
	d *= mix(1.0, smoothstep(0.06, 0.34, dot(v_smooth, LIGHT)), v_rock);
	DIFFUSE_LIGHT += d * ATTENUATION * LIGHT_COLOR / PI;
}
