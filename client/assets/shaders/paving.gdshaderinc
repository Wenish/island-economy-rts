// Paving of roads, plazas and the marketplace, painted stone by stone in world coordinates. Used by the terrain shader for the ground
// and by the painted shader for bridge decks and yards. Include painterly.gdshaderinc first.

uniform vec3 c_paved : source_color = vec3(0.66, 0.63, 0.58);
uniform vec3 c_paving_light : source_color = vec3(0.80, 0.75, 0.66);
uniform vec3 c_paving_warm : source_color = vec3(0.70, 0.60, 0.46);
uniform vec3 c_paving_dark : source_color = vec3(0.50, 0.46, 0.42);
uniform vec3 c_paving_brick : source_color = vec3(0.68, 0.42, 0.29);

const float KERB = 0.115; // width of the border stones in tiles
const float COBBLES = 6.6; // cobbles per tile

// Moss and earth between the stones: moss 0 to 1.
vec3 joint_colour(float moss) {
	return mix(c_dirt_dark * 0.74, c_grass_shade * 0.88, moss);
}

// Moss grows in patches, most of it where nobody walks.
float moss_at(vec2 p) {
	return smoothstep(0.56, 0.80, vnoise(p * 1.3 + 40.0)) * 0.75;
}

// One stone with a soft edge that catches the light. gap = distance to its edge in tiles, away = -1 to 1 from its middle to its edge,
// size = its shorter side in tiles.
vec3 one_stone(vec3 c, float gap, vec2 away, float id, float size, float moss, float px) {
	float show = resolved(px, size);
	c *= 1.0 + (id - 0.5) * 0.20 * mix(0.35, 1.0, show);
	vec2 light = air_to_light.xz / max(length(air_to_light.xz), 0.001);
	float rim = 1.0 - smoothstep(0.0, size * 0.30, gap);
	c *= 1.0 + clamp(dot(away, light), -1.0, 1.0) * rim * 0.24 * show;
	c *= 1.0 - rim * 0.10 * show;
	float joint = smoothstep(-0.002, 0.014 + px * 0.6, gap);
	vec3 between = mix(c * 0.58, joint_colour(moss), 0.30 + 0.45 * moss);
	return mix(between, c, mix(0.88, joint, show));
}

// Rectangular stone: q = place in the stone, size = its size, both in tiles.
vec3 slab(vec3 c, vec2 q, vec2 size, float id, float moss, float px) {
	vec2 e = min(q, size - q);
	vec2 away = q / size * 2.0 - 1.0;
	return one_stone(c, min(e.x, e.y), away * abs(away), id, min(size.x, size.y), moss, px);
}

// Round field stones in loose rows. x = distance to the edge of the stone in tiles, y = random value, middle = from p to its middle.
vec2 cobble_at(vec2 p, out vec2 middle) {
	vec2 q = p * COBBLES;
	ivec2 i = ivec2(floor(q));
	vec2 f = q - vec2(i);
	float best = 9.0;
	float next = 9.0;
	vec2 a = vec2(0.0);
	vec2 b = vec2(1.0);
	float id = 0.0;
	for (int y = -1; y <= 1; y++) {
		for (int x = -1; x <= 1; x++) {
			ivec2 g = ivec2(x, y);
			vec2 h = lattice_pair(i + g);
			vec2 r = vec2(g) + 0.5 + (h - 0.5) * 0.62 - f;
			float d = dot(r, r);
			if (d < best) {
				next = best;
				b = a;
				best = d;
				a = r;
				id = fract(h.x * 7.3 + h.y * 3.1);
			} else if (d < next) {
				next = d;
				b = r;
			}
		}
	}
	middle = a / COBBLES;
	// Worn round: the corners between three stones stay open.
	float edge = dot(0.5 * (a + b), normalize(b - a));
	float round_edge = 0.60 + 0.08 * id - length(a);
	return vec2(min(edge, round_edge) / COBBLES, id);
}

vec3 cobbles(vec3 c, vec2 stone, vec2 middle, float moss, float px) {
	return one_stone(c, stone.x, -middle * COBBLES * 1.7, stone.y, 0.15, moss, px);
}

// Colour of a cobbled face, for decks and yards of models.
vec3 cobbled(vec3 c, vec2 p, float px) {
	vec2 middle;
	vec2 stone = cobble_at(p, middle);
	return cobbles(c, stone, middle, moss_at(p) * 0.6, px);
}

// Plaza I: small setts in arches, one arch per tile.
vec3 arched_setts(vec2 p, float moss, float px) {
	const float radius = 1.45;
	const float row = 0.115;
	float x = fract(p.x) - 0.5;
	float v = p.y - sqrt(radius * radius - x * x);
	float j = floor(v / row);
	float across = asin(x / radius) * radius;
	float n = 0.128;
	float u = across / n + mod(j, 2.0) * 0.5;
	float i = floor(u);
	float id = hash12(vec2(i + floor(p.x) * 17.0, j));
	vec3 c = mix(c_paving_warm, mix(c_paved, c_paving_light, 0.30), smoothstep(0.0, 0.50, id) * 0.85);
	c = mix(c, c_paving_dark, step(0.88, id) * 0.45);
	return slab(c, vec2(fract(u) * n, fract(v / row) * row), vec2(n, row), fract(id * 7.0), moss, px);
}

// Plaza II and stone decks: large flags of mixed size.
vec3 flagstones(vec3 c, vec2 p, float moss, float px) {
	vec2 cell = floor(p * 2.0);
	vec2 q = p - cell * 0.5;
	vec2 size = vec2(0.5);
	float cut = hash12(cell + 5.0);
	if (cut < 0.30) size.x = 0.25;
	else if (cut < 0.60) size.y = 0.25;
	else if (cut < 0.78) size = vec2(0.25);
	vec2 part = floor(q / size);
	float id = hash12(cell * 2.0 + part + 23.0);
	c = mix(c, c_paving_warm, step(0.80, id) * 0.45);
	c = mix(c, c_paved, step(id, 0.24) * 0.60);
	c *= 0.95 + 0.10 * vnoise(p * 5.0 + id * 9.0);
	return slab(c, q - part * size, size, fract(id * 5.0), moss, px);
}

// Bricks in herringbone, eight wide per tile.
vec3 herringbone(vec2 p, float moss, float px) {
	const float w = 0.125;
	vec2 q = p / w;
	vec2 cell = floor(q);
	float k = mod(cell.x - cell.y, 4.0);
	vec2 from = cell;
	vec2 size = vec2(2.0, 1.0);
	if (k > 0.5 && k < 1.5) from.x -= 1.0;
	if (k > 1.5) {
		size = vec2(1.0, 2.0);
		if (k < 2.5) from.y -= 1.0;
	}
	float id = hash12(from + 3.0);
	vec3 c = mix(c_paving_brick, c_paving_warm, 0.22 + step(0.70, id) * 0.38);
	c = mix(c, c_paving_dark, step(id, 0.18) * 0.30);
	return slab(c, (q - from) * w, size * w, fract(id * 9.0), moss, px);
}

// Ring of wedge stones around a middle, from radius r0 to r1 with n stones.
vec3 ring(vec3 c, float r, float angle, float r0, float r1, float n, float moss, float px) {
	float u = angle / 6.2831853 * n;
	float id = hash12(vec2(floor(u), n + 1.0));
	float wide = 6.2831853 * r / n;
	return slab(c, vec2(fract(u) * wide, r - r0), vec2(wide, r1 - r0), id, moss, px);
}

// Star with n points: 1 inside, 0 outside. The points reach r1, the hollows r0.
float star(vec2 q, float n, float r0, float r1, float px) {
	float a = atan(q.y, q.x) / 6.2831853 * n;
	float t = abs(fract(a) - 0.5) * 2.0; // 0 in the hollow, 1 at the point
	float r = length(q);
	float edge = r0 * r1 / mix(r1, r0, t);
	return smoothstep(px * 0.7 + 0.004, -px * 0.7 - 0.004, r - edge);
}

// Plaza III: a lattice of light stone with a star on every crossing, brick in the fields between.
vec3 ornament(vec2 p, float moss, float px) {
	vec2 tile = floor(p);
	vec2 q = p - tile - 0.5;
	vec3 c = herringbone(p, moss, px);
	if (mod(tile.x + tile.y, 2.0) < 0.5) {
		float r = length(q);
		float band = abs(abs(q.x) - abs(q.y)) * 0.7071;
		if (r >= 0.335) {
			if (band < 0.045) {
				float along = (abs(q.x) + abs(q.y)) * 0.7071;
				const float n = 0.1862; // two stones from the ring to the corner
				c = slab(c_paving_light, vec2(fract((along - 0.335) / n) * n, 0.045 + (abs(q.x) - abs(q.y)) * 0.7071), vec2(n, 0.09), hash12(tile + floor((along - 0.335) / n) + sign(q) * 0.3), moss, px);
			}
		} else {
			float a = atan(q.y, q.x) + 3.1415927;
			if (r > 0.265) c = ring(c_paving_light, r, a, 0.265, 0.335, 16.0, moss, px);
			else {
				c = c_paving_dark * (0.94 + 0.12 * vnoise(p * 9.0));
				c = mix(c, c_paving_light, star(q, 8.0, 0.105, 0.250, px));
				c = mix(c, c_paving_brick, smoothstep(0.062 + px, 0.056, r));
				c *= 1.0 - smoothstep(0.250, 0.265, r) * 0.35;
			}
		}
	} else {
		float mark = star(q, 4.0, 0.045, 0.200, px);
		c = mix(c, c_paving_light * (0.94 + 0.12 * vnoise(p * 9.0)), mark);
	}
	return c;
}

// Floor of the marketplace. q = place from its middle, already turned so that its long side lies along x. The rings run around the
// fountain, the rest is a field of setts.
vec3 market_floor(vec2 p, vec2 q, float moss, float px) {
	float r = length(q);
	float a = atan(q.y, q.x) + 3.1415927;
	if (r < 1.30) {
		if (r < 0.46) return ring(c_paving_dark, r, a, 0.36, 0.46, 24.0, moss, px);
		if (r < 0.56) return ring(c_paving_light, r, a, 0.46, 0.56, 24.0, moss, px);
		if (r < 1.12) {
			// Compass: long light rays with darker setts between them.
			float row = floor((r - 0.56) / 0.112);
			float r0 = 0.56 + row * 0.112;
			float n = floor(6.2831853 * (r0 + 0.056) / 0.135);
			float id = hash12(vec2(floor(a / 6.2831853 * n), row + 60.0));
			vec3 field = mix(c_paving_brick, c_paving_warm, 0.25 + 0.55 * id);
			vec3 c = ring(field, r, a, r0, r0 + 0.112, n, moss, px);
			float rays = star(q, 8.0, 0.60, 1.10, px);
			if (rays > 0.0) {
				float half_ray = step(0.5, fract(a / 6.2831853 * 8.0));
				vec3 stone = mix(c_paving_light, c_paved, half_ray * 0.55);
				stone *= 0.95 + 0.10 * vnoise(p * 7.0);
				c = mix(c, stone, rays);
			}
			return c;
		}
		if (r < 1.21) return ring(c_paving_light, r, a, 1.12, 1.21, 48.0, moss, px);
		return ring(c_paving_dark, r, a, 1.21, 1.30, 56.0, moss, px);
	}
	return arched_setts(p, moss, px);
}

// Distance from the edge of a paved area, in tiles. f = place in the tile. open = sides (bits 0 to 3: -x, +x, -z, +z) and inner corners
// (bits 4 to 7: -x-z, +x-z, -x+z, +x+z) where the area ends, written by TerrainMaps.cs. wild = open sides
// towards open land. Corners between two of them are round, corners beside other roads stay square.
float laid_edge(vec2 f, int open, int wild, out bool across) {
	float x = min((open & 1) != 0 ? f.x : 9.0, (open & 2) != 0 ? 1.0 - f.x : 9.0);
	float z = min((open & 4) != 0 ? f.y : 9.0, (open & 8) != 0 ? 1.0 - f.y : 9.0);
	across = x < z;
	float e = min(x, z);
	const float bend = 0.20;
	if (x < bend && z < bend && (wild & (f.x < 0.5 ? 1 : 2)) != 0 && (wild & (f.y < 0.5 ? 4 : 8)) != 0) e = bend - length(vec2(bend) - vec2(x, z));
	if (open > 15) {
		if ((open & 16) != 0) e = min(e, max(f.x, f.y));
		if ((open & 32) != 0) e = min(e, max(1.0 - f.x, f.y));
		if ((open & 64) != 0) e = min(e, max(f.x, 1.0 - f.y));
		if ((open & 128) != 0) e = min(e, max(1.0 - f.x, 1.0 - f.y));
	}
	return e;
}

// Border stones along the edge, three per tile.
vec3 kerb_stones(vec3 c, vec2 p, float e, bool across, float moss, float px) {
	float along = (across ? p.y : p.x) * 3.0;
	float id = hash12(vec2(floor(along), floor((across ? p.x : p.y) + 0.5) + (across ? 0.0 : 77.0)));
	return slab(c, vec2(fract(along) / 3.0, e), vec2(1.0 / 3.0, KERB), id, moss, px);
}

// Whole floor of a finish: 2 to 4 = Plaza I to III, 5 = marketplace.
vec3 laid_floor(int finish, vec2 p, vec2 from_middle, float e, bool across, float moss, float px) {
	vec3 c;
	if (e < KERB) c = kerb_stones(finish == 2 ? c_paved * 0.90 : c_paving_light, p, e, across, moss, px);
	else if (finish == 2) c = arched_setts(p, moss, px);
	else if (finish == 3) c = flagstones(c_paving_light * 0.95, p, moss, px);
	else if (finish == 4) c = ornament(p, moss, px);
	else c = market_floor(p, from_middle, moss, px);
	// Dust and wear in broad patches, a little shade along the border.
	c *= 0.90 + 0.20 * vnoise(p * 0.8 + 13.0);
	c = mix(c, c * vec3(1.05, 0.99, 0.88), smoothstep(0.45, 0.75, vnoise(p * 1.9 + 3.0)) * 0.6);
	return c;
}
