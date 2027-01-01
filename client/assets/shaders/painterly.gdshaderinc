// Shared brush functions of the world shaders. Guide: docs/art-direction/technical-art-guide.md
// All patterns are procedural and fade out with the pixel footprint, so nothing shimmers when zoomed out.

// Time of day and weather (DD-117), set by Atmosphere.cs. The values in project.godot are the clear afternoon, where none of this shows.
global uniform float air_night; // 0 day, 1 night
global uniform float air_lamps; // brightness of lanterns and the light around houses
global uniform vec2 air_windows; // shares of lit windows: people still awake, people already up
global uniform float air_wet; // wet ground and roofs
global uniform float air_rain; // falling rain
global uniform float air_sea; // roughness of the sea
global uniform float air_wind; // 1 = the usual breeze
// Clocks for wind and waves. They run faster in a storm; TIME times a factor would jump whenever the factor changes.
global uniform float air_wind_time;
global uniform float air_sea_time;
global uniform float air_flash; // lightning
global uniform vec3 air_tint; // light on unlit things in the air and on the water
global uniform vec3 air_sky_near; // sky towards the light
global uniform vec3 air_sky_far; // sky on the other side
global uniform float air_sky; // share of the sky in the sea
global uniform vec4 air_glint; // light strokes on the water: colour, strength
global uniform vec3 air_to_light;
global uniform vec2 air_sky_dir; // on the ground, towards the bright side of the sky
global uniform vec4 air_view; // focus of the camera (x, z), yaw, visible tiles

#include "res://assets/shaders/sky.gdshaderinc"

// Warm light around houses at night (LightMap.cs) and the colour of lamps and windows.
global uniform sampler2D air_lights : filter_linear, repeat_disable;
global uniform sampler2D air_noise : filter_linear, repeat_enable; // AirNoise.cs
global uniform vec2 air_map_size;
global uniform vec3 air_lamp_colour;
global uniform float air_puddles; // 0 on low effects

// Regional colours (DD-167), set by RegionLook.cs: a palette of its own for every island and a gradient over the whole sea. They belong to the
// material of the landscape. Light, air and camera must never depend on them.
global uniform float region_on; // 0 = default palette everywhere (menus, comparisons)
global uniform float region_sea_strength;
global uniform sampler2D region_rows : filter_nearest, repeat_disable; // island of a place, one texel per ROW_TILES
global uniform sampler2D region_palette : filter_nearest, repeat_disable; // one row per island, one column per R_*
global uniform sampler2D region_sea : filter_linear, repeat_disable; // weights of north, east, south, west

uniform vec3 c_grass_sun : source_color = vec3(0.65, 0.70, 0.28);
uniform vec3 c_grass : source_color = vec3(0.53, 0.62, 0.24);
uniform vec3 c_grass_shade : source_color = vec3(0.40, 0.53, 0.21);
uniform vec3 c_dirt : source_color = vec3(0.76, 0.62, 0.42);
uniform vec3 c_dirt_dark : source_color = vec3(0.59, 0.45, 0.29);
uniform vec3 c_timber : source_color = vec3(0.36, 0.23, 0.15);

float hash12(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * 0.1031);
	p3 += dot(p3, p3.yzx + 33.33);
	return fract((p3.x + p3.y) * p3.z);
}

vec2 hash22(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
	p3 += dot(p3, p3.yzx + 33.33);
	return fract((p3.xx + p3.yz) * p3.zy);
}

// Random values for lattice points, which several cells work out on their own. They count in integers: the compiler rounds the float
// hashes above differently for each corner, now and then that turns 0 into 1, and the pattern gets a hard edge between two cells.
// Use the float hashes only for values that stay within one cell.
uint lattice_bits(uint h) {
	h = (h ^ (h >> 16u)) * 0x7feb352du;
	h = (h ^ (h >> 15u)) * 0x846ca68bu;
	return h ^ (h >> 16u);
}

float lattice(ivec2 i) {
	return float(lattice_bits(uint(i.x) * 73856093u ^ uint(i.y) * 19349663u) >> 8u) / 16777216.0;
}

float lattice3(ivec3 i) {
	return float(lattice_bits(uint(i.x) * 73856093u ^ uint(i.y) * 19349663u ^ uint(i.z) * 83492791u) >> 8u) / 16777216.0;
}

vec2 lattice_pair(ivec2 i) {
	uint h = lattice_bits(uint(i.x) * 73856093u ^ uint(i.y) * 19349663u);
	return vec2(uvec2(h & 0xffffu, h >> 16u)) / 65536.0;
}

float vnoise(vec2 p) {
	ivec2 i = ivec2(floor(p));
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(lattice(i), lattice(i + ivec2(1, 0)), f.x),
		mix(lattice(i + ivec2(0, 1)), lattice(i + ivec2(1, 1)), f.x), f.y);
}

float vnoise3(vec3 p) {
	ivec3 i = ivec3(floor(p));
	vec3 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(
		mix(mix(lattice3(i), lattice3(i + ivec3(1, 0, 0)), f.x), mix(lattice3(i + ivec3(0, 1, 0)), lattice3(i + ivec3(1, 1, 0)), f.x), f.y),
		mix(mix(lattice3(i + ivec3(0, 0, 1)), lattice3(i + ivec3(1, 0, 1)), f.x), mix(lattice3(i + ivec3(0, 1, 1)), lattice3(i + ivec3(1, 1, 1)), f.x), f.y), f.z);
}

float fbm(vec2 p) {
	return vnoise(p) * 0.55 + vnoise(p * 2.13 + 17.3) * 0.29 + vnoise(p * 4.41 + 5.1) * 0.16;
}

// Distance to the nearest cell point (x) and a random value of that cell (y).
vec2 cells(vec2 p) {
	ivec2 i = ivec2(floor(p));
	vec2 f = fract(p);
	float best = 8.0;
	float id = 0.0;
	for (int y = -1; y <= 1; y++) {
		for (int x = -1; x <= 1; x++) {
			ivec2 g = ivec2(x, y);
			vec2 r = vec2(g) + lattice_pair(i + g) * 0.8 + 0.1 - f;
			float d = dot(r, r);
			if (d < best) { best = d; id = lattice(i + g + ivec2(7919, 0)); }
		}
	}
	return vec2(sqrt(best), id);
}

// 1 while a pattern of the given period (same unit as the footprint) is resolved, 0 when it would alias.
float resolved(float footprint, float period) {
	return 1.0 - smoothstep(0.22, 0.55, footprint / period);
}

// Size of a small thing that shrinks away while zooming out: rank 0 goes first, rank 1 last. Must equal ViewDetail.Fade.Size in C#.
float kept(float shrink, float rank) {
	return 1.0 - smoothstep(rank * 0.7, rank * 0.7 + 0.3, shrink);
}

// Offset of coast and river edges. Must equal TerrainField.Wobble in C#.
float wobble(vec2 p) {
	return 0.5 * sin(p.x * 1.13 + 1.7 * sin(p.y * 0.71)) + 0.5 * sin(p.y * 1.37 + 1.3 * sin(p.x * 0.83) + 2.0);
}

// Cubic B-spline lookup with 4 bilinear taps. Must equal TerrainField.Cubic in C#.
vec4 texture_cubic(sampler2D tex, vec2 uv, vec2 size) {
	vec2 p = uv * size - 0.5;
	vec2 f = fract(p);
	p -= f;
	vec2 f2 = f * f;
	vec2 f3 = f2 * f;
	vec2 w0 = (1.0 - f) * (1.0 - f) * (1.0 - f) / 6.0;
	vec2 w1 = (4.0 - 6.0 * f2 + 3.0 * f3) / 6.0;
	vec2 w3 = f3 / 6.0;
	vec2 w2 = 1.0 - w0 - w1 - w3;
	vec2 g0 = w0 + w1;
	vec2 g1 = w2 + w3;
	vec2 h0 = (p - 0.5 + w1 / g0) / size;
	vec2 h1 = (p + 1.5 + w3 / g1) / size;
	return (textureLod(tex, h0, 0.0) * g0.x + textureLod(tex, vec2(h1.x, h0.y), 0.0) * g1.x) * g0.y
		+ (textureLod(tex, vec2(h0.x, h1.y), 0.0) * g0.x + textureLod(tex, h1, 0.0) * g1.x) * g1.y;
}

// How much shapes follow the tiles: 0 = flowing curves, 1 = tiles with slightly rounded corners. Players must read from the
// ground where they can build. TILE_SHAPE and TILE_EDGE must equal TerrainField.TileShape and TileEdge in C#.
const float TILE_SHAPE = 0.70;
const float TILE_EDGE = 2.0;

// Lookup position for a bilinear tap whose blend between two tiles is squeezed to 1 / TILE_EDGE of a tile.
vec2 tile_uv(vec2 uv, vec2 size) {
	vec2 p = uv * size - 0.5;
	vec2 f = fract(p);
	return (p - f + clamp((f - 0.5) * TILE_EDGE + 0.5, 0.0, 1.0) + 0.5) / size;
}

// Tile mask with straight edges and soft corners. Must equal TerrainField.Tiles in C#.
vec4 texture_tiles(sampler2D tex, vec2 uv, vec2 size) {
	return mix(texture_cubic(tex, uv, size), textureLod(tex, tile_uv(uv, size), 0.0), TILE_SHAPE);
}

// Columns of the palette. Must equal RegionColour in C#.
const int R_GRASS_SUN = 0;
const int R_GRASS = 1;
const int R_GRASS_SHADE = 2;
const int R_FOREST = 3;
const int R_DRY = 4;
const int R_SOIL = 5;
const int R_DIRT = 6;
const int R_DIRT_DARK = 7;
const int R_CLIFF_LIGHT = 8;
const int R_CLIFF = 9;
const int R_CLIFF_DARK = 10;
const int R_SHORE = 11;
const int R_SHORE_WET = 12;
const int R_ROCK_LIGHT = 13;
const int R_ROCK = 14;
const int R_ROCK_DARK = 15;
const float ROW_TILES = 2.0; // RegionField.RowTiles
const float SEA_TEXELS = 128.0; // RegionLook.SeaTexels

// Palette row of the island at p.
int region_row(vec2 p) {
	if (region_on <= 0.0) return 0;
	return int(texelFetch(region_rows, clamp(ivec2(p / ROW_TILES), ivec2(0), textureSize(region_rows, 0) - 1), 0).r * 255.0 + 0.5);
}

// Colour of the landscape on that island; own = the default palette.
vec3 regional(int colour, vec3 own, int row) {
	return region_on > 0.0 ? texelFetch(region_palette, ivec2(colour, row), 0).rgb : own;
}

// Share of each region in the water at p. Cubic, because a slope this long shows every crease of a plain filter.
vec4 region_water(vec2 p, vec2 map) {
	return region_sea_strength > 0.0 ? texture_cubic(region_sea, p / map, vec2(SEA_TEXELS)) * region_sea_strength : vec4(0.0);
}

vec3 in_region(vec3 own, vec3 regions[4], vec4 share) {
	return own * (1.0 - dot(share, vec4(1.0))) + regions[0] * share.x + regions[1] * share.y + regions[2] * share.z + regions[3] * share.w;
}

// Meadow colour at a world position: broad sunlit and shaded areas, brush dabs, small blades when close.
vec3 meadow(vec2 p, float footprint) {
	float broad = fbm(p * 0.085 + 3.0);
	float mid = fbm(p * 0.42);
	int row = region_row(p);
	vec3 c = mix(regional(R_GRASS_SHADE, c_grass_shade, row), regional(R_GRASS, c_grass, row), smoothstep(0.30, 0.52, broad * 0.55 + mid * 0.45));
	c = mix(c, regional(R_GRASS_SUN, c_grass_sun, row), smoothstep(0.50, 0.74, broad * 0.62 + mid * 0.38));
	float dab = vnoise(p * vec2(2.6, 3.4) + vnoise(p * 1.1) * 2.0);
	c *= 1.0 + (dab - 0.5) * 0.13 * resolved(footprint, 0.4);
	float near = resolved(footprint, 0.10);
	if (near > 0.01) {
		vec2 b = vec2(p.x + p.y, p.y - p.x) * 0.7071;
		vec2 id = floor(b * vec2(15.0, 6.0));
		vec2 q = fract(b * vec2(15.0, 6.0) + vec2(0.0, hash12(vec2(id.x, 3.0))));
		float blade = step(0.80, hash12(id + 11.0)) * smoothstep(0.5, 0.15, abs(q.x - 0.5)) * smoothstep(0.0, 0.3, q.y) * smoothstep(1.0, 0.6, q.y);
		c *= 1.0 + blade * near * mix(-0.13, 0.15, hash12(id));
	}
	return c;
}

// Broad soft noise of weather and sky, one lookup: like fbm in range and scale, for everything that covers many pixels.
// SOFT_CELLS must equal AirNoise.Cells.
const float SOFT_CELLS = 32.0;
float soft_noise(vec2 p) {
	return textureLod(air_noise, p / SOFT_CELLS, 0.0).r;
}

// Light of lamps and windows on a surface at this place, to be multiplied with its colour. It stays near the ground.
vec3 lamp_light(vec3 world) {
	if (air_lamps <= 0.0) return vec3(0.0);
	float light = textureLod(air_lights, world.xz / air_map_size, 0.0).r;
	light *= 1.0 - smoothstep(0.75, 2.6, world.y);
	return air_lamp_colour * light * air_lamps * mix(0.12, 1.0, max(air_night, air_sea * 0.55)) * 1.4;
}

// Rings that raindrops leave on water and puddles.
float rain_rings(vec2 p, float px) {
	float show = resolved(px, 0.22) * air_rain;
	if (show <= 0.0) return 0.0;
	vec2 q = p * 2.5;
	vec2 id = floor(q);
	float run = TIME * 1.5 + hash12(id + 3.0) * 9.0;
	float drop = floor(run);
	float t = run - drop;
	vec2 at = 0.3 + 0.4 * hash22(id + drop * 7.0);
	float d = abs(length(q - id - at) - t * 0.30);
	return smoothstep(0.055, 0.0, d) * (1.0 - t) * (0.55 + 0.45 * fract(at.x * 57.0)) * show;
}

// Rows of waves that run with the wind over a rough sea: number of the wave (whole part) and place in it (rest). The crest is at
// SWELL_CREST. Shared by the sea and by the foam that these waves throw at a hull.
const float SWELL_SPACING = 2.9; // tiles between two crests
const float SWELL_CREST = 0.68; // the face in front of the crest is short and steep
const vec2 SWELL_RUN = vec2(0.960, 0.280);
float swell_phase(vec2 p, float time) {
	vec2 q = vec2(dot(p, SWELL_RUN), dot(p, vec2(-SWELL_RUN.y, SWELL_RUN.x)));
	return q.x / SWELL_SPACING + (soft_noise(q * vec2(0.11, 0.17)) - 0.5) * 1.9 - time * 0.2;
}

// Wet surface: darker and richer.
vec3 soaked(vec3 c, float amount) {
	float grey = dot(c, vec3(0.30, 0.59, 0.11));
	return max(mix(vec3(grey), c, 1.0 + 0.22 * amount), vec3(0.0)) * (1.0 - 0.34 * amount);
}

// Sky as the water at p shows it: bright towards the light. The camera is orthographic and would see the same sky everywhere, so the
// colours run over the picture instead.
vec3 sky_at(vec2 p) {
	if (air_eye.w > 0.5) return sky_mirror(eye_to(p, 0.0), soft_noise(p * 0.05) - 0.5) * (1.0 + air_flash * 0.8);
	float along = dot(p - air_view.xy, air_sky_dir) / air_view.w;
	return mix(air_sky_far, air_sky_near, smoothstep(-0.75, 1.05, along + (soft_noise(p * 0.05) - 0.5) * 0.5)) * (1.0 + air_flash * 1.5);
}

// Path of light below the sun or moon, seen from an eye in front of the picture: 1 in the middle of the path, 0 beside it.
float light_path(vec2 p) {
	if (air_eye.w > 0.5) return eye_light_path(eye_to(p, 0.0));
	vec2 eye = air_view.xy + vec2(sin(air_view.z), cos(air_view.z)) * air_view.w * 1.15;
	vec2 to = normalize(air_to_light.xz + vec2(0.0001, 0.0));
	vec2 d = (p - eye) / air_view.w;
	float ahead = dot(d, to);
	float aside = dot(d, vec2(-to.y, to.x)) / max(ahead * 0.135 + 0.05, 0.001);
	return exp(-aside * aside) * smoothstep(0.35, 1.25, ahead);
}

// Short strokes of light across the direction to.
float strokes_across(vec2 p, vec2 to, float path, float px) {
	vec2 q = vec2(dot(p, vec2(-to.y, to.x)), dot(p, to));
	float bend = (vnoise(q * 0.7) - 0.5) * 0.7;
	float fine = vnoise(vec2(q.x * 1.5 + air_sea_time * 0.35, q.y * 6.5 + bend * 5.0 - air_sea_time * 0.55));
	float wide = vnoise(vec2(q.x * 0.55 - air_sea_time * 0.12, q.y * 2.3 + bend * 2.0 - air_sea_time * 0.25));
	float show = resolved(px, 0.28);
	float n = mix(wide, fine * 0.65 + wide * 0.35, show);
	float close = resolved(px, 0.11);
	if (close > 0.0) n = mix(n, n * 0.55 + 0.45 * vnoise(vec2(q.x * 3.1 - air_sea_time * 0.5, q.y * 14.0 + bend * 9.0 - air_sea_time * 0.9)), close);
	float from = mix(0.94, 0.55, path); // water stays visible between the strokes even in the middle of the path
	return smoothstep(from, from + 0.09, n) * smoothstep(0.02, 0.25, path);
}

// Short strokes of light across the path. The light turns all the time, and a pattern that turned with it would swing around the corner of
// the map: far from there the strokes jump. So they lie still in one of a few fixed directions and fade over to the next one.
const float STROKE_TURN = 0.2617994; // 15 degrees
float light_strokes(vec2 p, float path, float px) {
	float turn = atan(air_to_light.z, air_to_light.x + 0.0001) / STROKE_TURN;
	float side = floor(turn);
	float next = smoothstep(0.25, 0.75, turn - side);
	float a = side * STROKE_TURN;
	float b = a + STROKE_TURN;
	float light = 0.0;
	if (next < 1.0) light += strokes_across(p, vec2(cos(a), sin(a)), path, px) * (1.0 - next);
	if (next > 0.0) light += strokes_across(p, vec2(cos(b), sin(b)), path, px) * next;
	return light;
}

// Trodden earth with a few pebbles.
vec3 bare_earth(vec2 p, float footprint) {
	float n = fbm(p * 1.3 + 9.0);
	int row = region_row(p);
	vec3 c = mix(regional(R_DIRT_DARK, c_dirt_dark, row), regional(R_DIRT, c_dirt, row), smoothstep(0.18, 0.55, n));
	c *= 1.0 + (vnoise(p * 6.0) - 0.5) * 0.12 * resolved(footprint, 0.17);
	vec2 cell = cells(p * 5.0);
	float pebble = smoothstep(0.20, 0.13, cell.x) * step(0.80, cell.y) * resolved(footprint, 0.12);
	return mix(c, vec3(0.70, 0.62, 0.50), pebble * 0.30);
}
