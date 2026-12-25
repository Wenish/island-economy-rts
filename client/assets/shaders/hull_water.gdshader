// Water around a hull (DD-128): a dark edge where the ship lies in the sea and, where it rests, a broken seam of foam and faint rings
// that run outwards in time with its bobbing. The weather changes it: wide clear rings on still water, none on a rough sea. There the
// swell of water.gdshader breaks at the side it runs against, and foam drifts away from the sheltered side.
// The mesh follows the waterline of the ship type (ShipHull.Skirt), HullWaterRenderer.cs places it. UV.x = distance to the hull in
// tiles, UV2 = direction away from the hull; instance custom data = ring phase in turns, strength of seam and rings, contact, seed.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded, shadows_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

uniform vec3 c_foam : source_color;
uniform vec3 c_ripple : source_color;
uniform vec3 c_shade : source_color;
uniform float reach = 0.9; // outer edge of the mesh, set from ShipHull.SkirtReach

const float SPACING = 0.40; // tiles between two rings

varying vec2 v_ground;
varying vec2 v_out;
varying flat vec4 v_state;

void vertex() {
	v_ground = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
	v_out = (MODEL_MATRIX * vec4(UV2.x, 0.0, UV2.y, 0.0)).xz;
	v_state = INSTANCE_CUSTOM;
}

void fragment() {
	float d = UV.x;
	float rest = v_state.y;
	float px = max(length(dFdx(v_ground)), length(dFdy(v_ground)));

	float shade = exp(-max(d, 0.0) * mix(7.0, 4.5, air_sea)) * smoothstep(reach, reach * 0.4, d) * 0.62 * v_state.z;

	float seam = 0.0;
	float ring = 0.0;
	if (rest > 0.0) {
		float time = air_sea_time;
		vec2 p = v_ground + v_state.w * 17.0;
		// Seam and rings tear apart as they dissolve. The seam goes first: it would show the outline of a ship that has left.
		float tear = (1.0 - rest) * 0.30;
		float whole = smoothstep(0.55, 0.98, rest);
		float rough = smoothstep(0.12, 0.70, air_sea);
		float still = smoothstep(0.95, 0.45, air_wind) * (1.0 - rough);

		// The seam is as uneven as the foam at the coast, and laps up and down a little.
		float ragged = vnoise(p * 6.5 + time * 0.16) - 0.5;
		float edge = 0.034 + 0.012 * sin(v_state.x * TAU) + ragged * 0.060;
		float open = smoothstep(0.34, 0.62, vnoise(p * 2.3 - time * 0.07) - tear);
		if (rough > 0.0) {
			// Foam piles up when a crest reaches the hull, and runs off again behind it.
			float side = dot(normalize(v_out), SWELL_RUN); // -1 = the waves run against it, 1 = sheltered
			float since = fract(SWELL_CREST - swell_phase(v_ground, time));
			float slap = smoothstep(0.0, 0.05, since) * exp(-since * 4.5) * smoothstep(0.25, -0.65, side) * rough;
			edge += slap * (0.17 + ragged * 0.34);
			open = max(open, smoothstep(0.05, 0.40, slap));
			// Streaks along the wind on the other side.
			vec2 q = vec2(dot(v_ground, SWELL_RUN), dot(v_ground, vec2(-SWELL_RUN.y, SWELL_RUN.x)));
			float streak = vnoise(vec2(q.x * 0.9 - time * 0.35, q.y * 6.5)) * 0.7 + vnoise(vec2(q.x * 2.6 - time * 0.6, q.y * 11.0)) * 0.3;
			ring = smoothstep(0.52, 0.74, streak - tear) * smoothstep(0.0, 0.8, side) * smoothstep(0.02, 0.15, d) * smoothstep(reach, 0.25, d) * 0.45 * rough * resolved(px, 0.16);
		}
		seam = smoothstep(edge + 0.022 + px * 0.5, edge - px * 0.5, d) * open * mix(0.62, 0.78, rough) * whole;

		// Never a closed line, or it would look like the ring of a selected ship.
		float show = resolved(px, SPACING) * (1.0 - smoothstep(0.08, 0.50, air_sea)) * smoothstep(0.0, 0.5, rest);
		if (show > 0.0) {
			float bent = d + (vnoise(p * 1.5 + time * 0.10) - 0.5) * mix(0.20, 0.10, still);
			float wave = cos((bent / SPACING - v_state.x) * TAU);
			float torn = smoothstep(0.36, 0.66, vnoise(p * 1.9 + vec2(time * 0.09, -time * 0.06)) + 0.10 * still - tear);
			float fade = smoothstep(0.06, 0.22, d) * smoothstep(reach * 0.98, reach * mix(0.35, 0.70, still), d);
			ring = max(ring, smoothstep(0.70, 1.0, wave) * torn * fade * mix(0.42, 0.50, still) * show);
		}
	}
	// Below the hull there is only something to hide while the hull is there.
	if (v_state.z <= 0.0) seam *= smoothstep(-px, px, d);
	float light = max(seam, ring);
	float dark = shade * (1.0 - light);
	ALPHA = clamp(light + dark, 0.0, 1.0);
	ALBEDO = mix(c_shade, mix(c_ripple, c_foam, seam / max(seam + ring, 0.001)), light / max(light + dark, 0.001)) * air_tint;
}
