// Water around a hull (DD-128): a dark edge where the ship lies in the sea and, while it rests, a broken seam of foam and faint rings
// that run outwards in time with its bobbing. The mesh follows the waterline of the ship type (ShipHull.Skirt), HullWaterRenderer.cs
// places it. UV.x = distance to the hull in tiles; instance custom data = ring phase in turns, rest, contact, seed.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded, shadows_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

uniform vec3 c_foam : source_color;
uniform vec3 c_ripple : source_color;
uniform vec3 c_shade : source_color;
uniform float reach = 0.9; // outer edge of the mesh, set from ShipHull.SkirtReach

const float SPACING = 0.40; // tiles between two rings

varying vec2 v_ground;
varying flat vec4 v_state;

void vertex() {
	v_ground = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
	v_state = INSTANCE_CUSTOM;
}

void fragment() {
	float d = UV.x;
	float rest = v_state.y;
	float px = max(length(dFdx(v_ground)), length(dFdy(v_ground)));

	float shade = exp(-max(d, 0.0) * 7.0) * smoothstep(reach, reach * 0.4, d) * 0.62 * v_state.z;

	float seam = 0.0;
	float ring = 0.0;
	if (rest > 0.0) {
		float time = air_sea_time;
		vec2 p = v_ground + v_state.w * 17.0;
		float swing = sin(v_state.x * TAU);
		// The seam is as uneven as the foam at the coast, and laps up and down a little.
		float ragged = vnoise(p * 6.5 + time * 0.16) - 0.5;
		float edge = 0.034 + 0.012 * swing + ragged * 0.060;
		float open = smoothstep(0.34, 0.62, vnoise(p * 2.3 - time * 0.07));
		seam = smoothstep(edge + 0.022 + px * 0.5, edge - px * 0.5, d) * open * 0.62;
		// Never a closed line, or it would look like the ring of a selected ship.
		float show = resolved(px, SPACING) * (1.0 - 0.8 * air_sea);
		if (show > 0.0) {
			float bent = d + (vnoise(p * 1.5 + time * 0.10) - 0.5) * 0.20;
			float wave = cos((bent / SPACING - v_state.x) * TAU);
			float torn = smoothstep(0.36, 0.66, vnoise(p * 1.9 + vec2(time * 0.09, -time * 0.06)));
			ring = smoothstep(0.70, 1.0, wave) * torn * smoothstep(0.06, 0.22, d) * smoothstep(reach * 0.98, reach * 0.35, d) * 0.42 * show;
		}
	}
	seam *= rest;
	ring *= rest;
	float light = max(seam, ring);
	float dark = shade * (1.0 - light);
	ALPHA = clamp(light + dark, 0.0, 1.0);
	ALBEDO = mix(c_shade, mix(c_ripple, c_foam, seam / max(seam + ring, 0.001)), light / max(light + dark, 0.001)) * air_tint;
}
