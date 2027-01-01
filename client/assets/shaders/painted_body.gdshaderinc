// Shared code of painted.gdshader and painted_construction.gdshader.
#include "res://assets/shaders/painterly.gdshaderinc"
#include "res://assets/shaders/paving.gdshaderinc"

// Accent surfaces (flags, awnings, sails) are white in the mesh and tinted with the owner colour.
uniform vec4 tint : source_color = vec4(1.0);
uniform float dim = 1.0;
// 1 = things that stand still get their brush pattern from their place. 0 = things that move keep one pattern.
uniform float placed = 1.0;
#ifdef SHRINKING
// Progress of shrinking away while zooming out (ViewDetail.cs); INSTANCE_CUSTOM.a = rank of the thing.
uniform float shrink = -1.0;
varying float v_foot; // height in the mesh
#endif

#ifdef UNDER_CONSTRUCTION
// Height in the model up to which the building stands.
instance uniform float built = 1000.0;
#endif

#ifdef WATER_WHEEL
// Angle of the wheel in radians, set by MillWheel.cs: it turns only while the mill grinds (DD-175).
instance uniform float wheel = 0.0;
#endif

#ifdef SAILING
// Set by ShipRenderer.cs: angle in radians to which the crew has hauled the yards, and the side of the mast (-1 to 1) on which
// the triangular sails hang.
instance uniform vec2 trim = vec2(0.0, 1.0);
// Set by ShipFigure.SetDamage: share of the health that is lost, and a random number of the ship (DD-157).
instance uniform vec2 damage = vec2(0.0);
varying vec3 v_body; // place on the ship, before yards turn
varying flat float v_sail;

// Shot through and torn: more than 1 = a hole, just below 1 = its burnt edge. The pattern belongs to the cloth, so marks on a sail
// have the same holes.
float torn(vec2 uv, vec2 size, float cloth) {
	vec2 q = uv + vec2(damage.y * 71.0, cloth * 53.0);
	// Round holes of balls, one after the other.
	vec2 shot = cells(q * 2.6);
	float ball = step(shot.y, damage.x * 1.05 - 0.18) * (1.0 + (0.17 + 0.11 * fract(shot.y * 7.0) - shot.x) * 4.0);
	// Rags: long tears down the cloth, most at the loose foot.
	float rag = vnoise(q * vec2(9.0, 3.4)) * 0.62 + vnoise(q * vec2(19.0, 8.0)) * 0.38;
	float foot = 1.0 - smoothstep(0.0, 0.55, uv.y / max(size.y, 0.01));
	float worn = smoothstep(0.35, 1.0, damage.x);
	return max(ball, rag + worn * (0.15 + 0.25 * foot) + 0.10);
}
#endif

const int S_PLASTER = 1;
const int S_ROOF = 2;
const int S_SLATE = 3;
const int S_THATCH = 4;
const int S_WOOD = 5;
const int S_MASONRY = 6;
const int S_ROCK = 7;
const int S_FOLIAGE = 8;
const int S_CLOTH = 9;
const int S_STRIPED = 10;
const int S_SOIL = 11;
const int S_COBBLE = 12;
const int S_METAL = 13;
const int S_GLOW = 14;
const int S_BRICK = 15;
const int S_BASIN = 16;
const int S_WINDOW = 17;
const int S_TIMBERED = 18;
const int S_INSTANCE_FOLIAGE = 19;
const int S_ROTOR = 20;
const int S_LAWN = 21;
const int S_FLEECE = 23;
const int S_INSTANCE_PLAIN = 24;
const int S_FLAGSTONES = 25;
const int S_INSTANCE_ROCK = 26;

varying flat int v_kind;
varying flat float v_seed;
varying vec3 v_world;
varying vec3 v_local;
varying vec3 v_normal;
varying vec3 v_color;
// Two random numbers of a window (0 to 1): how late the light goes out in the evening, how early it goes on in the morning.
varying flat vec2 v_room;

// Every player must see the same windows, so this counts in integers. Float hashes round differently on every GPU.
vec2 room_of(ivec2 place, int face) {
	uint h = uint(place.x) * 73856093u ^ uint(place.y) * 19349663u ^ uint(face) * 83492791u;
	h = (h ^ (h >> 16u)) * 0x7feb352du;
	h = (h ^ (h >> 15u)) * 0x846ca68bu;
	h ^= h >> 16u;
	return vec2(uvec2(h & 0xffffu, h >> 16u)) / 65536.0;
}

void vertex() {
#ifdef SHRINKING
	v_foot = VERTEX.y;
	VERTEX *= kept(shrink, INSTANCE_CUSTOM.a);
#endif
	v_kind = int(CUSTOM0.r * 255.0 + 0.5);
	v_seed = CUSTOM0.g;
	vec3 origin = MODEL_MATRIX[3].xyz;
	v_seed = fract(v_seed + placed * hash12(floor(origin.xz * 4.0)));
	v_color = COLOR.rgb;
	v_room = vec2(1.0);
	// Buildings stand on whole or half tiles.
	if (v_kind == S_WINDOW) v_room = room_of(placed > 0.5 ? ivec2(round(origin.xz * 2.0)) : ivec2(0), int(CUSTOM0.g * 255.0 + 0.5));
	if (v_kind == S_ROTOR) {
		// CUSTOM0.g = 1: turns the other way round (MeshKit.RotorBar).
#ifdef WATER_WHEEL
		float a = CUSTOM0.g > 0.5 ? -wheel : wheel;
#elif defined(UNDER_CONSTRUCTION)
		float a = 0.0;
#else
		float a = TIME * (CUSTOM0.g > 0.5 ? -0.7 : 0.7) + (placed > 0.5 ? v_seed * 0.01 : 0.0);
#endif
		mat2 r = mat2(vec2(cos(a), sin(a)), vec2(-sin(a), cos(a)));
		VERTEX.xy = r * (VERTEX.xy - UV2) + UV2;
		NORMAL.xy = r * NORMAL.xy;
	}
#ifdef SAILING
	v_body = VERTEX;
	v_sail = CUSTOM0.b > 0.1 && CUSTOM0.b < 0.5 ? 1.0 : 0.0;
	// Vertex alpha below 1 = place of the mast around which this vertex turns (MeshKit.Pivot).
	if (COLOR.a < 0.01) {
		// The belly turns inside out, a spar just moves over (0.06 = ShipKit.Beside).
		if (CUSTOM0.b > 0.1) {
			VERTEX.z *= trim.y;
			NORMAL = normalize(vec3(NORMAL.xy * trim.y, NORMAL.z));
		} else VERTEX.z += 0.06 * (trim.y - 1.0);
	} else if (COLOR.a < 0.99) {
		float mast = (COLOR.a - 0.5) * 6.0;
		mat2 r = mat2(vec2(cos(trim.x), -sin(trim.x)), vec2(sin(trim.x), cos(trim.x)));
		VERTEX.xz = r * (VERTEX.xz - vec2(mast, 0.0)) + vec2(mast, 0.0);
		NORMAL.xz = r * NORMAL.xz;
	}
	// Marks lie a bit above the cloth, on both sides.
	if (CUSTOM0.b > 0.1 && CUSTOM0.b < 0.5) VERTEX += NORMAL * (CUSTOM0.b * 255.0 - 64.0) * 0.001;
#endif
	v_local = VERTEX;
	vec3 world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	if (v_kind == S_INSTANCE_FOLIAGE || v_kind == S_INSTANCE_PLAIN || v_kind == S_INSTANCE_ROCK) {
		v_color *= INSTANCE_CUSTOM.rgb;
	}
	if (v_kind == S_INSTANCE_FOLIAGE || v_kind == S_FOLIAGE) {
		float sway = (sin(air_wind_time * 1.1 + world.x * 0.7 + world.z * 0.5) + (air_wind - 1.0) * 0.55) * 0.018 * mix(1.0, air_wind, 0.7) * clamp(VERTEX.y, 0.0, 1.5);
		VERTEX.xz += vec2(sway, sway * 0.6);
	}
	if ((v_kind == S_CLOTH || v_kind == S_STRIPED) && CUSTOM0.b > 0.5) {
		// Flags: free end waves.
		float free = UV.x / max(UV2.x, 0.01);
		VERTEX += NORMAL * (CUSTOM0.a > 0.5 ? -1.0 : 1.0) * sin(air_wind_time * 4.0 - UV.x * 14.0 + v_seed * 6.0) * 0.035 * mix(1.0, air_wind, 0.25) * free;
	}
	if (v_kind == S_CLOTH && CUSTOM0.b > 0.1 && CUSTOM0.b < 0.5) {
		// Sails breathe in the wind, most in the middle. Neighbouring ships are out of step.
		vec2 q = sin(PI * clamp(UV / max(UV2, vec2(0.01)), 0.0, 1.0));
		float wave = sin(air_wind_time * 1.6 + origin.x * 0.9 + origin.z * 0.6 + CUSTOM0.g * 9.0) + 0.5 * sin(air_wind_time * 3.7 + UV.y * 5.0);
		VERTEX += NORMAL * (CUSTOM0.a > 0.5 ? -1.0 : 1.0) * wave * 0.014 * mix(1.0, air_wind, 0.5) * q.x * q.y;
	}
	v_world = world;
	v_normal = normalize(mat3(MODEL_MATRIX) * NORMAL);
}

vec3 to_linear(vec3 c) {
	return mix(pow((c + 0.055) / 1.055, vec3(2.4)), c / 12.92, lessThan(c, vec3(0.04045)));
}

// Rows of tiles. Returns tone (x), joint darkness (y), tile random (z).
vec3 tile_rows(vec2 uv, vec2 tile, float footprint) {
	float row = floor(uv.y / tile.y);
	float x = uv.x / tile.x + mod(row, 2.0) * 0.5 + hash12(vec2(row, 1.0)) * 0.2;
	float col = floor(x);
	vec2 q = vec2(fract(x), fract(uv.y / tile.y));
	float id = hash12(vec2(col, row) + 3.0);
	float round_edge = 0.16 + 0.55 * (q.x - 0.5) * (q.x - 0.5);
	float joint = smoothstep(round_edge + 0.16, round_edge - 0.06, q.y);
	float side = smoothstep(0.10, 0.0, min(q.x, 1.0 - q.x)) * 0.5;
	return vec3(q.y, max(joint, side), id) * vec3(1.0, resolved(footprint, tile.y), 1.0);
}

void fragment() {
#ifdef UNDER_CONSTRUCTION
	// The top course is uneven, like a wall that is being laid.
	float uneven = v_normal.y > 0.95 ? 0.0 : hash12(floor((v_local.xz + v_local.zx * 0.31) * 7.0)) - 0.5;
	if (v_local.y > built + uneven * 0.12) discard;
#endif
	vec3 c = to_linear(v_color) * tint.rgb;
	vec2 uv = UV;
	vec2 size = UV2;
	float px = max(length(dFdx(v_world)), length(dFdy(v_world)));
	float low = v_kind == S_ROTOR ? 0.5 : vnoise(uv * 2.7 + v_seed * 40.0);
	float rise = size.y > 0.01 ? clamp(uv.y / size.y, 0.0, 1.0) : 0.5;
	float glow = 0.0;
	vec3 shine = vec3(0.0);
	// Distance to the closest face edge; faces without a size have no edges.
	float edge = 10.0;
	if (size.x > 0.01 && size.y > 0.01) edge = min(min(uv.x, size.x - uv.x), min(uv.y, size.y - uv.y));

	if (v_kind == S_PLASTER || v_kind == S_TIMBERED) {
		c *= 0.93 + 0.12 * low;
		c = mix(c, c * vec3(0.86, 0.80, 0.72), smoothstep(0.35, 0.0, uv.y) * 0.65);
		float brush = vnoise(vec2(uv.x * 9.0, uv.y * 24.0) + v_seed * 20.0);
		c *= 1.0 + (brush - 0.5) * 0.09 * resolved(px, 0.07);
		if (v_kind == S_TIMBERED && size.x > 0.1) {
			float beam = 0.050;
			float bays = max(1.0, floor(size.x / 0.40 + 0.5));
			float bay = size.x / bays;
			float bx = mod(uv.x, bay);
			float post = min(bx, bay - bx);
			float rails = min(uv.y, size.y - uv.y);
			vec2 b = vec2(bx / bay, uv.y / size.y);
			float n = floor(uv.x / bay);
			if (mod(n + floor(v_seed * 2.0), 2.0) > 0.5) b.x = 1.0 - b.x;
			float brace = (n < 0.5 || n > bays - 1.5) ? abs(b.y - b.x) * min(bay, size.y) * 0.75 : 1.0;
			float d = min(min(post, rails), brace + 0.008);
			float aa = max(px, 0.004);
			float wood = 1.0 - smoothstep(beam * 0.5 - aa * 0.5, beam * 0.5 + aa, d);
			vec3 timber = c_timber * (0.85 + 0.4 * vnoise(uv * vec2(20.0, 20.0)));
			c = mix(c, timber, wood);
		}
	} else if (v_kind == S_ROOF || v_kind == S_SLATE) {
		vec2 tile = v_kind == S_ROOF ? vec2(0.085, 0.105) : vec2(0.10, 0.085);
		vec3 t = tile_rows(uv + v_seed, tile, px);
		float show = resolved(px, tile.y);
		float amount = v_kind == S_ROOF ? 0.34 : 0.26;
		c *= 1.0 + (t.z - 0.5) * amount * show;
		if (v_kind == S_ROOF) c = mix(c, c * vec3(1.18, 1.32, 1.25), step(0.80, t.z) * 0.55 * show);
		c *= 1.0 + (t.x - 0.4) * 0.16 * show;
		c *= 1.0 - t.y * 0.42;
		c *= 0.86 + 0.22 * low;
		c *= 0.84 + 0.24 * rise;
	} else if (v_kind == S_THATCH) {
		float strand = vnoise(vec2(uv.x * 34.0, uv.y * 5.0) + v_seed * 9.0);
		c *= 1.0 + (strand - 0.5) * 0.42 * resolved(px, 0.05);
		float layer = fract(uv.y / 0.20 + (vnoise(vec2(uv.x * 11.0, 2.0)) - 0.5) * 0.35);
		c *= 1.0 - smoothstep(0.24, 0.0, layer) * 0.32 * resolved(px, 0.14);
		c *= 0.84 + 0.14 * low + 0.12 * rise;
	} else if (v_kind == S_WOOD) {
		bool along_u = size.x >= size.y;
		vec2 g = along_u ? uv : uv.yx;
		float across = along_u ? size.y : size.x;
		float grain = vnoise(vec2(g.x * 5.0, g.y * 46.0) + v_seed * 30.0);
		c *= 1.0 + (grain - 0.5) * 0.24 * resolved(px, 0.05);
		if (across > 0.17) {
			float n = max(2.0, floor(across / 0.10 + 0.5));
			float p = g.y / across * n;
			float gap = min(fract(p), 1.0 - fract(p)) / n * across;
			c *= 0.90 + 0.22 * hash12(vec2(floor(p), floor(v_seed * 50.0)));
			c *= 1.0 - (1.0 - smoothstep(0.004, 0.014 + px * 0.5, gap)) * 0.45 * resolved(px, 0.10);
		}
		c *= 1.0 + smoothstep(0.022, 0.006, edge) * 0.20 * resolved(px, 0.05);
	} else if (v_kind == S_MASONRY || v_kind == S_BRICK) {
		vec2 block = v_kind == S_MASONRY ? vec2(0.20, 0.115) : vec2(0.115, 0.052);
		float show = resolved(px, block.y);
		float row = floor(uv.y / block.y);
		float x = uv.x / block.x + mod(row, 2.0) * 0.5 + hash12(vec2(row, v_seed)) * 0.3;
		vec2 q = vec2(fract(x), fract(uv.y / block.y));
		float id = hash12(vec2(floor(x), row) + v_seed * 13.0);
		vec2 m = min(q, 1.0 - q) * block;
		float joint = 1.0 - smoothstep(0.004, 0.013 + px * 0.4, min(m.x, m.y));
		c *= 1.0 + (id - 0.5) * 0.26 * show;
		c *= mix(vec3(1.0), vec3(1.06, 1.0, 0.92), step(0.7, id) * show);
		c *= 1.0 + (q.y - 0.5) * 0.10 * show;
		c *= 1.0 - joint * 0.34 * show;
		c *= 0.90 + 0.18 * low;
		c = mix(c, c * vec3(0.78, 0.80, 0.70), smoothstep(0.22, 0.0, uv.y) * 0.5);
	} else if (v_kind == S_ROCK || v_kind == S_INSTANCE_ROCK) {
		float bands = vnoise3(v_world * vec3(1.6, 3.6, 1.6));
		float dabs = vnoise3(v_world * 7.0);
		c *= 0.86 + 0.26 * bands;
		c *= 1.0 + (dabs - 0.5) * 0.18 * resolved(px, 0.14);
		c = mix(c, c * vec3(1.16, 1.12, 1.04), smoothstep(0.35, 0.9, v_normal.y) * 0.8);
		float moss = smoothstep(0.55, 0.75, vnoise(v_world.xz * 2.2)) * smoothstep(0.75, 0.95, v_normal.y);
		c = mix(c, c_grass_shade * 1.05, moss * 0.38);
	} else if (v_kind == S_FOLIAGE || v_kind == S_INSTANCE_FOLIAGE) {
		// Leaf dabs in a sheared 3D lattice, light above and cool below.
		vec3 q = v_local * 9.0 + v_seed * 17.0;
		float dab = vnoise3(q) * 0.65 + vnoise3(q * 2.1) * 0.35;
		float show = resolved(px, 0.10);
		c *= 1.0 + (smoothstep(0.35, 0.62, dab) - 0.5) * 0.46 * show;
		float up = v_normal.y * 0.5 + 0.5;
		c *= mix(vec3(0.56, 0.68, 0.78), vec3(1.18, 1.14, 0.92), smoothstep(0.12, 0.92, up));
	} else if (v_kind == S_FLEECE) {
		// Round locks of wool: light in the middle, warm and dark between them.
		vec3 q = v_local * 34.0;
		float lock_ = vnoise3(q) * 0.7 + vnoise3(q * 2.3) * 0.3;
		c *= mix(vec3(1.0), mix(vec3(0.84, 0.79, 0.74), vec3(1.05), smoothstep(0.30, 0.62, lock_)), resolved(px, 0.030));
		c *= mix(vec3(0.70, 0.66, 0.68), vec3(1.05, 1.04, 1.0), smoothstep(0.10, 0.80, v_normal.y * 0.5 + 0.5));
	} else if (v_kind == S_CLOTH || v_kind == S_STRIPED) {
		if (v_kind == S_STRIPED) {
			float along = max(size.x, 0.01);
			float n = max(3.0, floor(along / 0.13 + 0.5));
			n += 1.0 - mod(n, 2.0);
			float s = abs(fract(uv.x / along * n * 0.5) - 0.5) * 2.0;
			float aa = clamp(px * n / along, 0.02, 0.5);
			c = mix(c, vec3(0.90, 0.84, 0.70), smoothstep(0.5 - aa, 0.5 + aa, s));
		}
		c *= 0.90 + 0.16 * vnoise(uv * vec2(7.0, 2.2) + v_seed * 11.0);
		c *= 1.0 - smoothstep(0.02, 0.0, edge) * 0.16 * resolved(px, 0.05);
	} else if (v_kind == S_SOIL) {
		vec2 p = v_world.xz;
		c *= 0.80 + 0.36 * fbm(p * 2.4);
		c *= 1.0 + (vnoise(p * 9.0) - 0.5) * 0.16 * resolved(px, 0.11);
	} else if (v_kind == S_COBBLE) {
		c = cobbled(c, v_world.xz, px);
	} else if (v_kind == S_FLAGSTONES) {
		c = flagstones(c, v_world.xz, moss_at(v_world.xz) * 0.6, px);
	} else if (v_kind == S_METAL) {
		float sheen = smoothstep(0.55, 0.95, v_normal.y * 0.6 + v_normal.x * 0.45 + 0.35);
		c = mix(c * 0.82, c * 1.35 + 0.03, sheen);
		c *= 0.92 + 0.14 * low;
	} else if (v_kind == S_GLOW) {
		glow = 0.95 + 0.18 * sin(TIME * 7.0 + v_seed * 30.0) * sin(TIME * 4.3 + v_seed * 12.0);
	} else if (v_kind == S_BASIN) {
		vec2 p = v_world.xz;
		float ring = vnoise(p * 5.0 + vec2(TIME * 0.25, -TIME * 0.18));
		c *= 0.92 + 0.16 * vnoise(p * 2.0);
		c = mix(c, vec3(0.80, 0.93, 0.95), smoothstep(0.70, 0.80, ring) * 0.55);
		c = mix(c, c * 0.72, smoothstep(0.07, 0.0, edge) * 0.7);
	} else if (v_kind == S_WINDOW) {
#ifdef SAILING
		// Small panes of a stern cabin, warm like old glass.
		float bar = 0.010;
		float frame = 0.016;
#else
		float bar = 0.016;
		float frame = 0.026;
#endif
		float aa = max(px, 0.003);
		vec2 q = vec2(abs(uv.x - size.x * 0.5), abs(uv.y - size.y * 0.56));
		float d = min(edge - frame, min(q.x, q.y) - bar * 0.5);
		float glass = smoothstep(-aa * 0.5, aa, d);
		vec3 pane = mix(vec3(0.050, 0.085, 0.125), vec3(0.165, 0.255, 0.330), smoothstep(0.1, 0.9, rise + (uv.x / size.x - 0.5) * 0.6));
#ifdef SAILING
		pane = mix(vec3(0.200, 0.120, 0.065), vec3(0.660, 0.420, 0.150), smoothstep(0.0, 1.0, rise * 0.8 + fract(v_seed * 7.3) * 0.4));
#else
		pane = mix(pane, vec3(0.62, 0.40, 0.14), step(0.80, fract(v_seed * 7.3)) * 0.65 * (1.0 - air_night));
#endif
		// Lit at night (DD-148): every window at its own moment. The glow is warmer at the edge and flickers a little.
		vec2 on = smoothstep(v_room, v_room + 0.012, air_windows);
		float lit = max(on.x, on.y);
		if (lit > 0.0) {
			float middle = 1.0 - smoothstep(0.0, 0.75, length((uv - size * vec2(0.5, 0.45)) / size));
			vec3 warm = mix(air_lamp_colour, vec3(1.0, 0.76, 0.34), middle) * (0.94 + 0.08 * sin(TIME * 2.3 + v_seed * 50.0));
			shine = warm * glass * lit * mix(0.55, 1.0, air_night);
			pane *= 1.0 - lit;
		}
		c = mix(c * 0.95, pane, glass);
	} else if (v_kind == S_ROTOR) {
		c *= 0.94;
	} else if (v_kind == S_LAWN) {
		c = meadow(v_world.xz, px) * c;
	} else {
		c *= 0.93 + 0.14 * low;
	}

#ifdef SAILING
	if (damage.x > 0.0 && glow == 0.0) {
		if (v_sail > 0.5) {
			float t = torn(uv, size, v_seed);
			if (t > 1.0) discard;
			c *= 1.0 - 0.62 * smoothstep(0.80, 0.98, t);
			c *= mix(vec3(1.0), vec3(0.60, 0.55, 0.52), smoothstep(0.40, 0.75, vnoise(uv * 2.3 + damage.y * 37.0)) * smoothstep(0.1, 0.9, damage.x));
		} else {
			// Soot in dabs that grow and run together.
			vec3 q = v_body + damage.y * 23.0;
			float dab = vnoise3(q * 2.9) * 0.66 + vnoise3(q * 9.0) * 0.34;
			float from = 0.74 - 0.40 * damage.x;
			float soot = smoothstep(from, from + 0.13, dab) * smoothstep(0.0, 0.25, damage.x);
			c *= mix(vec3(1.0), vec3(0.36, 0.32, 0.31), soot * 0.88);
			shine *= 1.0 - soot;
		}
	}
#endif
#ifdef SHRINKING
	// Darker at the foot, where it grows out of the ground (DD-177). Only close up, like the spot below it (contact_shade.gdshader).
	c *= 1.0 - 0.20 * smoothstep(0.050, 0.0, v_foot) * resolved(px, 0.08);
#endif
	if (air_wet > 0.0) c = soaked(c, air_wet * 0.75 * smoothstep(-0.2, 0.5, v_normal.y));
#ifdef UNDER_CONSTRUCTION
	// Floors and the inside of the unfinished walls: raw timber.
	bool attic = (v_kind == S_PLASTER || v_kind == S_TIMBERED || v_kind == S_MASONRY || v_kind == S_BRICK) && v_normal.y > 0.95 && size.x > 0.4 && size.y > 0.4;
	if (attic) {
		float board = uv.y / 0.11;
		c = c_timber * (1.9 + 0.7 * hash12(vec2(floor(board), 3.0)));
		c *= 1.0 - smoothstep(0.42, 0.5, abs(fract(board) - 0.5)) * 0.5 * resolved(px, 0.11);
	} else if (!FRONT_FACING) {
		shine = vec3(0.0);
		c = c_timber * (0.8 + 0.7 * vnoise(vec2(uv.x * 14.0, uv.y * 3.0)));
		glow = 0.0;
	}
#endif
	ALBEDO = c * dim;
	// Walls take less of the lamp light than the ground, so the windows stand out.
	EMISSION = c * dim * lamp_light(v_world) * mix(0.32, 0.80, clamp(v_normal.y, 0.0, 1.0)) + shine;
	if (air_wet > 0.0 && v_normal.y > 0.2) {
		// Rain shines on roofs, in streaks that run down the slope.
		bool roof = v_kind == S_ROOF || v_kind == S_SLATE || v_kind == S_COBBLE || v_kind == S_FLAGSTONES;
		float run = roof ? 0.06 + 0.13 * smoothstep(0.45, 0.75, vnoise(vec2(uv.x * 9.0 + v_seed * 9.0, uv.y * 1.6 - TIME * 0.5 * air_rain))) : 0.03;
		EMISSION += sky_at(v_world.xz) * run * air_wet;
	}
	ROUGHNESS = 1.0;
	if (glow > 0.0) {
		ALBEDO = vec3(0.0);
		EMISSION = c * glow;
	}
}

void light() {
	// Soft terminator, so round shapes read as painted volumes.
	float wrap = v_kind == S_FLEECE ? 0.60 : (v_kind == S_FOLIAGE || v_kind == S_INSTANCE_FOLIAGE) ? 0.45 : 0.15;
	float d = clamp((dot(NORMAL, LIGHT) + wrap) / (1.0 + wrap), 0.0, 1.0);
	DIFFUSE_LIGHT += d * ATTENUATION * LIGHT_COLOR / PI;
}
