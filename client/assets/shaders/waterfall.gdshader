// Falling water of all waterfalls (WaterfallMeshes.cs): a clear stream above the lip that tears into white strands on its way down, and the
// churned water at the foot of a mountain fall. UV = place on the sheet in tiles (across, down from the lip), UV2 = share of the way down and
// seed, COLOR.r = distance from the middle (1 = edge), COLOR.g = 1 for the churned water.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, specular_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

uniform vec2 map_size = vec2(1.0);
uniform vec3 c_river : source_color;
uniform vec3 c_river_regions[4] : source_color;
uniform vec3 c_stroke : source_color;
uniform vec3 c_foam : source_color;

varying vec3 v_world;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	// Mostly light from above, like the water around it: a steep sheet on the shady side would be grey.
	NORMAL = normalize(mix(NORMAL, vec3(0.0, 1.0, 0.0), mix(0.70, 1.0, smoothstep(0.5, 1.0, UV2.x))));
}

void fragment() {
	float seed = UV2.y;
	float px = max(length(dFdx(UV)), length(dFdy(UV)));
	vec3 body = in_region(c_river, c_river_regions, region_water(v_world.xz, map_size));
	vec3 c = body;
	float alpha;
	float foamy = 0.0;
	if (COLOR.g > 0.5) {
		// Churned water: it boils where the fall lands, torn patches drift away with the river and melt.
		vec2 q = UV;
		float far = length(vec2(q.x * 1.25, max(q.y, 0.0) * 0.72));
		float boil = vnoise(vec2(q.x * 9.0 + seed, q.y * 9.0 - TIME * 1.7)) * 0.55 + vnoise(vec2(q.x * 17.0 - TIME * 0.6, q.y * 15.0 - TIME * 2.6 + seed)) * 0.45;
		float torn = vnoise(vec2(q.x * 7.5 + seed * 1.7, q.y * 3.1 - TIME * 0.95)) * 0.6 + vnoise(vec2(q.x * 15.0, q.y * 6.5 - TIME * 1.35 + seed)) * 0.4;
		float dense = 1.0 - smoothstep(0.10, 0.80, far);
		float foam = smoothstep(0.52, 0.64, mix(torn, boil, smoothstep(0.30, 0.05, far)) + dense * 0.62 - 0.22);
		// Rings run out from the foot, in pieces.
		float run = far * 5.5 - TIME * 0.9 + (torn - 0.5) * 0.8;
		float ring = smoothstep(0.20, 0.06, abs(fract(run) - 0.5)) * smoothstep(0.40, 0.62, boil * 0.4 + torn * 0.6) * resolved(px, 0.18);
		float fade = smoothstep(0.92, 0.45, far) * smoothstep(-0.14, -0.02, q.y + (boil - 0.5) * 0.08) * smoothstep(0.54, 0.40, abs(q.x) + (torn - 0.5) * 0.12);
		c = mix(c_stroke, c_foam, foam);
		alpha = max(foam * 0.95, ring * 0.55) * fade;
	} else {
		float t = UV2.x;
		float down = UV.y;
		float fall = max(down, 0.0);
		// Falling water gets faster, so the strands stretch on their way: equal times lie farther and farther apart.
		float run = down < 0.0 ? down * 2.2 : sqrt(fall * 2.4 + 0.30) * 2.0 - 1.095;
		float v = run - TIME * 1.55;
		float sway = (vnoise(vec2(run * 0.9 - TIME * 0.5, seed)) - 0.5) * 0.06 * min(fall * 2.0, 1.0);
		float u = UV.x + sway;
		float broad = vnoise(vec2(u * 7.0 + seed, v * 0.95));
		float strand = vnoise(vec2(u * 17.0 + seed * 3.1, v * 1.5 + 5.0));
		float fine = vnoise(vec2(u * 38.0 + seed * 1.3, v * 2.1 + 11.0));
		float near = resolved(px, 0.06);
		float close = resolved(px, 0.027);
		float n = mix(broad, broad * 0.48 + strand * 0.52, near);
		n = mix(n, n * 0.74 + fine * 0.26, close);
		// Three tones like dabs of a brush: dark gaps, light water, white strands. Farther down more and more of it is white.
		float white = smoothstep(0.0, 0.75, t);
		float foot = smoothstep(0.74, 1.0, t + (strand - 0.5) * 0.22);
		foamy = smoothstep(0.52, 0.66, n + white * 0.24 - 0.04);
		float light = smoothstep(0.30, 0.52, n + white * 0.34 - 0.06);
		c = mix(body * mix(1.0, 0.92, white), c_stroke, light * mix(0.35, 0.95, white));
		c = mix(c, c_foam, max(foamy * mix(0.60, 1.0, white), foot));
		// Torn edges, and gaps beside the strands.
		float edge = COLOR.r + (strand - 0.5) * 0.40 * (0.35 + white) + (broad - 0.5) * 0.20;
		alpha = 1.0 - smoothstep(0.86, 0.98, edge + 0.9 * smoothstep(0.90, 1.0, t) * COLOR.r * COLOR.r);
		alpha *= mix(0.94, 1.0, foamy);
		alpha *= (1.0 - smoothstep(0.90, 1.0, COLOR.r)) * smoothstep(-1.0, -0.15, t);
	}
	if (alpha < 0.01) discard;
	// The same glaze of sky as on the river, until the water breaks.
	if (air_sky > 0.0) {
		float share = clamp(air_sky * 0.8, 0.0, 0.8) * (1.0 - smoothstep(0.0, 0.5, UV2.x)) * (1.0 - 0.75 * foamy);
		EMISSION = sky_at(v_world.xz) * share;
		c *= 1.0 - share;
	}
	ALBEDO = c;
	ROUGHNESS = 1.0;
	ALPHA = alpha;
}

void light() {
	DIFFUSE_LIGHT += clamp(dot(NORMAL, LIGHT), 0.0, 1.0) * mix(0.45, 1.0, ATTENUATION) * LIGHT_COLOR / PI;
}
