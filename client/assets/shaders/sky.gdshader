// Painted sky of the photo mode (DD-170): one quad behind everything. No Godot sky on purpose, that would change the ambient light of the
// world and cost a radiance map. Clouds belong to the sky, not to the screen.
shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

uniform sampler2D heaps : filter_linear_mipmap, repeat_enable; // SkyPainter.cs
uniform sampler2D banks : filter_linear_mipmap, repeat_enable;
uniform vec3 c_lit = vec3(1.0);
uniform vec3 c_body = vec3(0.8);
uniform vec3 c_shade = vec3(0.5);
uniform vec3 c_deck_lit = vec3(0.6);
uniform vec3 c_deck_body = vec3(0.3);
uniform vec3 c_deck_shade = vec3(0.1);
uniform float deck = 0.0;
uniform float heap = 1.0;
uniform float veil = 1.0;
uniform float stars = 0.0;
uniform float disc = 1.0;
uniform float moon = 0.0;
uniform vec3 bolt_at = vec3(0.0, 0.0, 1.0); // direction of the last lightning

varying vec3 v_far;

void vertex() {
	// On the far plane: everything else covers it.
	POSITION = vec4(VERTEX.xy * 2.0, 0.0, 1.0);
	vec4 view = INV_PROJECTION_MATRIX * vec4(VERTEX.xy * 2.0, 0.5, 1.0);
	v_far = mat3(INV_VIEW_MATRIX) * (view.xyz / view.w);
}

vec3 night_lights(vec3 dir, float px) {
	vec3 c = vec3(0.0);
	for (int layer = 0; layer < 2; layer++) {
		float size = layer == 0 ? 46.0 : 90.0;
		vec3 q = dir * size;
		ivec3 cell = ivec3(floor(q));
		float lucky = lattice3(cell + ivec3(layer * 977));
		if (lucky < (layer == 0 ? 0.972 : 0.955)) continue;
		vec3 at = (vec3(cell) + 0.3 + 0.4 * vec3(lattice3(cell + ivec3(31, 0, 0)), lattice3(cell + ivec3(0, 57, 0)), lattice3(cell + ivec3(0, 0, 83)))) / size;
		float away = length(cross(dir, normalize(at)));
		float bright = lattice3(cell + ivec3(5, 9, 13));
		float radius = max(mix(0.0006, 0.0017, bright * bright) * (layer == 0 ? 1.25 : 0.8), px * 0.8);
		float twinkle = 0.82 + 0.18 * sin(TIME * (0.6 + bright * 1.5) + lucky * 400.0);
		c += mix(vec3(0.62, 0.78, 1.0), vec3(1.0, 0.95, 0.86), bright) * smoothstep(radius, radius * 0.25, away) * twinkle * mix(0.35, 1.0, bright);
	}
	return c;
}

void fragment() {
	vec3 dir = normalize(v_far);
	float px = length(fwidth(dir));
	vec3 c = sky_gradient(dir);
	float e = dir.y;
	float high = asin(clamp(e, -1.0, 1.0));
	float turn = atan(dir.x, dir.z);
	float drift = air_wind_time * 0.00006;
	// Noise reads the direction, never the angle: that one jumps behind the viewer.
	vec2 flat_dir = normalize(dir.xz + vec2(0.0001, 0.0));
	// Broad brush strokes keep the gradient alive.
	c *= 1.0 + (soft_noise(flat_dir * 5.0 + vec2(high * 9.0, high * 14.0)) - 0.5) * 0.045;

	if (e > -0.02) {
		float clear = 1.0 - deck;
		if (stars > 0.0) c += night_lights(dir, px) * stars * smoothstep(0.03, 0.30, e);

		// Sun or moon.
		float away = acos(clamp(dot(dir, sky_light.xyz), -1.0, 1.0));
		float over = smoothstep(-0.004, 0.004, e);
		if (moon < 0.5) {
			float face = smoothstep(0.034 + px, 0.034 - px, away);
			vec3 hot = mix(sky_glow.rgb * 1.15, vec3(1.15, 1.08, 0.90), 0.45 + 0.35 * smoothstep(0.05, 0.4, sky_light.y));
			c = mix(c, hot, face * disc * over);
		} else {
			vec3 side = normalize(cross(vec3(0.0, 1.0, 0.0), sky_light.xyz));
			vec3 top = cross(sky_light.xyz, side);
			vec2 m = vec2(dot(dir, side), dot(dir, top)) / 0.030;
			float full = smoothstep(1.0 + px * 33.0, 1.0 - px * 33.0, length(m));
			float bite = smoothstep(0.90 - px * 33.0, 0.90 + px * 33.0, length(m - vec2(-0.46, 0.26)));
			c = mix(c, vec3(1.05, 1.03, 0.94), full * bite * disc * step(0.0, dot(dir, sky_light.xyz)));
		}

		// Thin veils high up, drawn out by the wind.
		if (veil > 0.0 && e > 0.03) {
			vec2 p = dir.xz / (e + 0.16);
			p = mat2(vec2(0.88, 0.47), vec2(-0.47, 0.88)) * p + vec2(drift * 30.0, 0.0);
			float bend = soft_noise(p * 1.1) * 1.4;
			float n = vnoise(vec2(p.x * 1.1, p.y * 9.0 + bend * 3.0) + 4.0) * 0.62 + vnoise(vec2(p.x * 3.2, p.y * 26.0 + bend * 8.0)) * 0.38;
			float group = smoothstep(0.50, 0.68, soft_noise(p * vec2(0.9, 1.5) + 21.0));
			float a = smoothstep(0.56, 0.74, n) * group * smoothstep(0.05, 0.20, e) * 0.62 * veil;
			c = mix(c, mix(c_lit, c, 0.22), a);
		}

		// Heaped clouds.
		if (heap > 0.0 && high < 0.78) {
			vec2 uv = vec2(turn / PI + drift, 1.0 - high / (PI * 0.25));
			vec2 ragged = vec2(vnoise3(dir * 95.0), vnoise3(dir * 95.0 + 40.0)) - 0.5;
			uv += ragged * vec2(0.0005, 0.0020);
			float lod = max(log2(px * 4096.0 / PI), 0.0);
			vec4 t = textureLod(heaps, uv, lod);
			if (t.a > 0.004 && high > 0.0) {
				vec2 slope = t.rg * 2.0 - 1.0;
				vec3 n = vec3(slope, sqrt(max(0.0, 1.0 - dot(slope, slope))));
				// The light as the cloud sees it: to the side, from above, from the viewer.
				vec3 lamp = normalize(vec3(sky_light.x, max(sky_light.y, 0.0) + 0.42, sky_light.z));
				vec3 local = vec3(dot(lamp, vec3(cos(turn), 0.0, -sin(turn))), lamp.y, -dot(lamp, vec3(sin(turn), 0.0, cos(turn))));
				local.z = local.z * 0.5 + 0.25;
				float light = dot(n, normalize(local)) * 0.5 + 0.5;
				light = light * 0.66 + t.b * 0.36 + (vnoise3(dir * 24.0) - 0.5) * 0.06;
				vec3 body = mix(c_shade, c_body, smoothstep(0.28, 0.66, light));
				body = mix(body, c_lit, smoothstep(0.56, 0.88, light));
				// Edges glow in front of the sun.
				float against = pow(max(dot(dir, sky_light.xyz), 0.0), 10.0) * sky_glow.a;
				body = mix(body, sky_glow.rgb, against * mix(0.28, 0.60, 1.0 - t.a));
				// Low clouds lie in the haze.
				body = mix(body, sky_horizon, exp(-high * 11.0) * 0.55);
				body += vec3(0.45, 0.55, 0.9) * air_flash * 0.25;
				c = mix(c, body, smoothstep(0.08, 0.92, t.a) * heap);
			}
		}

		// Closed deck of rain and storm, in the perspective of a ceiling.
		if (deck > 0.0) {
			float wild = smoothstep(0.3, 1.0, air_sea);
			// Painted banks down to the horizon (SkyPainter.cs), high above them a soft ceiling.
			vec2 ragged = vec2(vnoise3(dir * 70.0), vnoise3(dir * 70.0 + 40.0)) - 0.5;
			vec2 uv = vec2(turn / PI + drift * 3.0, 1.0 - clamp(high, 0.0, 0.77) / (PI * 0.25)) + ragged * vec2(0.0018, 0.0072);
			vec4 t = textureLod(banks, uv, max(log2(px * 4096.0 / PI), 0.0));
			vec2 slope = t.rg * 2.0 - 1.0;
			vec2 p = dir.xz / (max(e, 0.0) + 0.17) + vec2(0.62, -0.30) * drift * 22.0;
			float broad = soft_noise(p * 0.62 + 31.0) * 0.6 + soft_noise(flat_dir * 3.0 + vec2(high * 5.0, high * 8.0) + 9.0) * 0.4;
			float side = dot(normalize(sky_light.xz + vec2(0.0001, 0.0)), normalize(vec2(cos(turn), -sin(turn))));
			float light = slope.y * 0.42 + slope.x * side * 0.22 + (t.b - 0.45) * 0.50 + (broad - 0.5) * mix(1.5, 2.2, wild) + 0.50 + (vnoise3(dir * 30.0) - 0.5) * 0.10;
			light = mix(0.45 + (broad - 0.5) * 1.6, light, smoothstep(0.78, 0.62, high) * mix(0.62, 1.0, wild) * t.a); // no bank painted: plain ceiling
			vec3 clouds = mix(c_deck_shade, c_deck_body, smoothstep(0.16, 0.50, light));
			clouds = mix(clouds, c_deck_lit, smoothstep(0.56, 0.98, light) * mix(0.60, 1.0, wild));
			// By day a storm leaves gaps where pale light falls through.
			float gap = smoothstep(0.58, 0.70, broad) * smoothstep(0.35, 0.85, t.b + slope.y * 0.4) * t.a * wild * (1.0 - air_night);
			clouds = mix(clouds, vec3(0.80, 0.80, 0.66), gap * 0.70);
			// Lightning lights the clouds from within.
			float struck = pow(max(dot(normalize(dir + vec3(0.0, -0.15, 0.0)), normalize(bolt_at)), 0.0), 14.0);
			clouds += vec3(0.42, 0.40, 0.95) * air_flash * (0.06 + struck * 1.1) * (0.25 + light * 0.9);
			clouds = mix(clouds, sky_horizon, exp(-high * 9.0) * 0.45);
			float hem = smoothstep(0.015, 0.13, e + (t.b - 0.5) * 0.05);
			// Soft curtains of rain below the deck.
			float slant = e * 1.3;
			float curtain = soft_noise(flat_dir * 5.0 + slant) * 0.55 + soft_noise(flat_dir * 17.0 + slant * 3.0 + 5.0) * 0.45;
			vec3 below = mix(c, c_deck_body, smoothstep(0.36, 0.70, curtain) * 0.50);
			c = mix(c, mix(below, clouds, hem), deck);
		}
	}
	// Below the horizon the haze goes on, in case the sea ends before it.
	if (e < 0.0) c = sky_gradient(vec3(dir.x, 0.0, dir.z));
	ALBEDO = c;
}
