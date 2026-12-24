// Rivers and lakes: a calm surface just below the banks that falls to the sea in white rapids at the mouth (DD-089).
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, specular_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

uniform vec2 map_size = vec2(1.0);
uniform sampler2D coast_map : filter_linear, repeat_disable, hint_default_black;
uniform float sea_level = -0.45;
uniform float surface_level = 0.0;
uniform vec3 c_river : source_color;
uniform vec3 c_stroke : source_color;
uniform vec3 c_foam : source_color;

varying vec3 v_world;

void vertex() {
	v_world = VERTEX;
}

void fragment() {
	vec2 p = v_world.xz;
	float px = max(length(dFdx(p)), length(dFdy(p)));
	float wob = wobble(p);
	float inland = texture_tiles(coast_map, p / map_size, map_size).b;
	// The bank starts at 0.36 in TerrainField.Height. Beside it the surface must not cover lower ground at the coast.
	if (inland + wob * 0.05 < 0.38) discard;

	vec3 c = c_river * (0.92 + 0.18 * vnoise(p * 1.6 + vec2(TIME * 0.12, TIME * 0.09)));
	float ripple = smoothstep(0.86, 0.95, vnoise(p * vec2(2.2, 5.0) + vec2(TIME * 0.10, TIME * 0.22)));
	c = mix(c, c_stroke, ripple * 0.30 * resolved(px, 0.25));
	float ragged = (vnoise(p * 4.3 + TIME * 0.15) - 0.5) * 0.12;
	c = mix(c, c_foam, smoothstep(0.62, 0.55, inland + wob * 0.05 + ragged * 0.6) * 0.45);

	if (air_rain > 0.0) c = mix(c, c_stroke, rain_rings(p, px) * 0.55);

	// Rapids: white water that tumbles down to the sea.
	float drop = (surface_level - v_world.y) / (surface_level - sea_level);
	if (drop > 0.985) discard; // the sea takes over
	if (drop > 0.01) {
		float tumble = vnoise3(vec3(p * 4.6, drop * 3.5 - TIME * 1.3)) * 0.62 + vnoise3(vec3(p * 10.0, drop * 7.0 - TIME * 2.2)) * 0.38;
		c = mix(c, c_foam, smoothstep(0.60, 0.46, tumble + (0.45 - drop) * 0.35) * smoothstep(0.02, 0.30, drop) * 0.88);
	}

	if (air_sky > 0.0 && drop <= 0.01) {
		float share = clamp(air_sky * 0.8, 0.0, 0.8) * smoothstep(0.40, 0.75, inland);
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
