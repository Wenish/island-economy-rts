// Body of mountain.gdshader and sea_rock.gdshader. They are two shaders, so the many mountains do not pay for the few rocks in the sea.
// Peaks (DD-097, MountainModel.cs): large flat faces, one calm tone each, light ridges and tops, grass on ledges and at the foot, snow on
// a few summits. COLOR = tone of the face, 1 on ridge lines, grass; UV = tiles above the snow line, share of the height.
#include "res://assets/shaders/painterly.gdshaderinc"

uniform vec2 map_size = vec2(1.0);
// A ore in the rock (0.5 iron, 1 gold)
uniform sampler2D coast_map : filter_linear, repeat_disable, hint_default_black;
uniform vec3 c_rock_light : source_color;
uniform vec3 c_rock : source_color;
uniform vec3 c_rock_dark : source_color;
uniform vec3 c_snow : source_color;
uniform vec3 c_iron : source_color;
uniform vec3 c_gold : source_color;
#ifdef SEA_ROCK
uniform vec3 c_weed : source_color;
uniform vec3 c_lime : source_color;
#endif
uniform float land_level = 0.62;
uniform float sea_level = -0.45;

varying vec3 v_world;
varying vec3 v_normal;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_normal = NORMAL;
}

void fragment() {
	vec2 p = v_world.xz;
	float px = max(length(dFdx(v_world)), length(dFdy(v_world)));
	int row = region_row(p);
	vec3 rock_light = regional(R_ROCK_LIGHT, c_rock_light, row);
	vec3 rock_dark = regional(R_ROCK_DARK, c_rock_dark, row);
	vec3 rock = regional(R_ROCK, c_rock, row);
	vec3 dirt_dark = regional(R_DIRT_DARK, c_dirt_dark, row);
	float rise = v_world.y - land_level;
	float tone = COLOR.r;
	float fray = vnoise3(v_world * vec3(5.5, 4.0, 5.5)) - 0.5;
	float broad = vnoise3(v_world * 0.9 + 11.0);

	// One tone per face. Faces that look up are lighter.
	// Painted light: faces towards the sun warmer, the others deeper, so the ridges read from every side.
	float sun = dot(v_normal.xz, vec2(-0.45, 0.89));
	float light = smoothstep(0.30, 0.90, v_normal.y) * 0.45 + sun * 0.26 + (tone - 0.5) * 0.50 + (broad - 0.5) * 0.22 + UV.y * 0.25;
	vec3 c = mix(rock_dark, rock, smoothstep(-0.30, 0.22, light));
	c = mix(c, rock_light, smoothstep(0.20, 0.75, light));
	// Brush strokes down the slope.
	float stroke = vnoise3(v_world * vec3(4.2, 0.9, 4.2) + 30.0);
	c *= 1.0 + (stroke - 0.5) * 0.30 * resolved(px, 0.24);
	// A second, smaller set of planes: broad dabs with a clear edge, as if laid on with a flat brush.
	float dab = vnoise3(v_world * vec3(2.2, 0.9, 2.2) + 17.0);
	c = mix(c, mix(rock_light, c, 0.35), smoothstep(0.52, 0.74, dab) * 0.22 * resolved(px, 0.35));
	c = mix(c, rock_dark, smoothstep(0.44, 0.24, dab) * 0.20 * resolved(px, 0.35));
	// Light worn edge along the ridges, shade in the gullies.
	c = mix(c, rock_light * 1.10, smoothstep(0.70, 0.98, COLOR.g + fray * 0.08) * 0.32);
	c = mix(c, rock_dark, smoothstep(0.35, 0.0, COLOR.g + fray * 0.12) * 0.30);

	float ore = texelFetch(coast_map, ivec2(clamp(p, vec2(0.0), map_size - 1.0)), 0).a;
	if (ore > 0.25) {
		float where = smoothstep(0.46, 0.66, vnoise(p * 0.85 + 90.0)) * smoothstep(0.15, 0.50, rise);
		float seam = vnoise3(v_world * vec3(3.4, 0.7, 3.4) + 60.0);
		float streak = vnoise3(v_world * vec3(9.0, 1.6, 9.0) + 23.0);
		vec3 metal = ore > 0.75 ? c_gold : c_iron;
		c = mix(c, c * mix(vec3(1.0), metal * 1.6, 0.6), smoothstep(0.52, 0.76, seam) * where * 0.55);
		c = mix(c, metal, smoothstep(0.69, 0.75, streak * 0.75 + seam * 0.25) * where * resolved(px, 0.10) * 0.85);
	}

	// Grass: tongues up from the foot, higher in gullies, and patches on ledges.
#ifndef SEA_ROCK
	if (rise > -0.25) {
		float tongue = 0.05 + (vnoise(p * 1.6 + 5.0) - 0.5) * 0.30 - rise + fray * 0.12;
		// Damp earth where the grass ends.
		c = mix(c, mix(rock_dark, dirt_dark, 0.45), smoothstep(-0.32, 0.0, tongue) * 0.60);
		float ledge = (v_normal.y - 0.86 + COLOR.b * 0.16) * 3.2 + (vnoise(p * 1.1 + 40.0) - 0.5) * 0.7 + fray * 0.45 - smoothstep(1.5, 5.0, rise) * 0.6;
		float grass = max(smoothstep(0.0, 0.06, tongue), smoothstep(0.0, 0.10, ledge)) * step(0.01, COLOR.b); // some rocks are bare
		if (grass > 0.0) c = mix(c, meadow(p, px) * 0.92, grass);
	}
	// At the water: wet and dark.
	c = mix(c, rock_dark * 0.75, smoothstep(0.22, 0.05, v_world.y - sea_level + fray * 0.1) * 0.8);
#else
	float above = v_world.y - sea_level;
	// Layers of stone, slightly tilted, and cracks across them where the face is steep.
	float steep_face = smoothstep(0.75, 0.45, v_normal.y);
	float layer = vnoise(vec2((v_world.y + dot(p, vec2(0.10, -0.07))) * 5.2 + (broad - 0.5) * 1.4, 3.0)) + (stroke - 0.5) * 0.22;
	c = mix(c, rock_dark, smoothstep(0.46, 0.28, layer) * steep_face * 0.42 * resolved(px, 0.20));
	c = mix(c, rock_light * 1.04, smoothstep(0.62, 0.78, layer) * steep_face * 0.30 * resolved(px, 0.20));
	float crack = abs(vnoise(vec2(dot(p, vec2(2.6, 2.1)) + (stroke - 0.5) * 0.5, v_world.y * 0.7 + 50.0)) - 0.5);
	c = mix(c, rock_dark * 0.80, smoothstep(0.045, 0.015, crack) * steep_face * smoothstep(0.45, 0.65, broad) * 0.45 * resolved(px, 0.10));
	// The swell keeps the foot wet and weed grows in a thin line, sea birds whiten the tops.
	c = mix(c, c_lime, smoothstep(0.55, 0.85, UV.y + (broad - 0.5) * 0.35) * smoothstep(0.55, 0.88, v_normal.y + fray * 0.25) * smoothstep(0.35, 0.60, above) * 0.38);
	float cap = smoothstep(0.0, 0.10, (v_normal.y - 0.80) * 3.0 + (vnoise(p * 2.1 + 40.0) - 0.5) * 0.5 + fray * 0.4) * step(0.5, COLOR.b) * smoothstep(0.72, 0.84, UV.y + fray * 0.08);
	if (cap > 0.0) c = mix(c, meadow(p, px) * 0.94, cap);
	float tide = above + fray * 0.14 + (vnoise(p * 1.7 + 71.0) - 0.5) * 0.12 - air_sea * 0.10;
	c = mix(c, mix(c, rock_dark, 0.55) * 0.72, smoothstep(0.36, 0.27, tide) * 0.85);
	c = mix(c, c_weed, smoothstep(0.19, 0.11, tide) * 0.75);
#endif

	// Snow: clear uneven edge, deeper on flat faces and in the gullies.
	float snow = UV.x + (vnoise3(v_world * vec3(2.6, 1.2, 2.6) + 3.0) - 0.5) * 1.1 + (v_normal.y - 0.55) * 0.9 + fray * 0.2;
	c = mix(c, c_snow * (0.94 + 0.08 * tone + (stroke - 0.5) * 0.08), smoothstep(0.0, 0.08, snow));

	if (air_wet > 0.0) c = soaked(c, air_wet * 0.8);
	ALBEDO = c;
	EMISSION = c * lamp_light(v_world) + sky_at(p) * 0.07 * air_wet * smoothstep(0.3, 0.9, v_normal.y);
	ROUGHNESS = 1.0;
}

void light() {
	const float wrap = 0.28;
	float d = clamp((dot(NORMAL, LIGHT) + wrap) / (1.0 + wrap), 0.0, 1.0);
	DIFFUSE_LIGHT += d * ATTENUATION * LIGHT_COLOR / PI;
}
