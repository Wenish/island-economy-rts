// Painted sky of the photo mode (DD-170), shared by the sky itself, the sea that mirrors it and the haze. Values: SkyStyle.cs.
global uniform vec4 air_eye; // place of the photo camera, w = 1 while it is on and 0 in the normal view
global uniform vec3 sky_zenith;
global uniform vec3 sky_middle;
global uniform vec3 sky_horizon;
global uniform vec4 sky_glow; // light around the sun or moon: colour, strength
global uniform vec4 sky_light; // direction of the visible sun or moon, w = haze per tile

// Sky without clouds.
vec3 sky_gradient(vec3 dir) {
	float e = max(dir.y, 0.0);
	vec3 c = mix(sky_horizon, sky_middle, 1.0 - exp(-e * 7.5));
	c = mix(c, sky_zenith, smoothstep(0.10, 0.62, e));
	// Warm light lies along the horizon below the sun and in a ring around it.
	float near = max(dot(dir, sky_light.xyz), 0.0);
	float flat_near = max(dot(normalize(dir.xz + vec2(0.0001, 0.0)), normalize(sky_light.xz + vec2(0.0, 0.0001))), 0.0);
	float band = pow(flat_near, 5.0) * exp(-e * 6.5) * 0.45 * (1.0 - smoothstep(0.25, 0.7, sky_light.y));
	float ring = pow(near, 22.0) * 0.34 + pow(near, 160.0) * 0.42;
	return mix(c, sky_glow.rgb, clamp((band + ring) * sky_glow.a, 0.0, 0.92));
}

// Direction from the photo camera to a point of the sea.
vec3 eye_to(vec2 p, float level) {
	return normalize(vec3(p.x, level, p.y) - air_eye.xyz);
}

// Sky that the sea mirrors there. Waves tilt the mirror, so even at the horizon it shows the sky a good way up.
vec3 sky_mirror(vec3 look, float tilt) {
	return sky_gradient(normalize(vec3(look.x, max(-look.y, 0.0) + 0.13 + tilt * 0.10, look.z)));
}

// Path of light on the sea towards the photo camera: below the sun or moon, as long as the light is low.
float eye_light_path(vec3 look) {
	vec2 to = normalize(sky_light.xz + vec2(0.0001, 0.0));
	vec2 flat_look = normalize(look.xz + vec2(0.0001, 0.0));
	float ahead = dot(flat_look, to);
	if (ahead <= 0.0) return 0.0;
	float aside = (flat_look.x * to.y - flat_look.y * to.x) / (0.055 + 0.30 * max(-look.y, 0.0));
	float deep = max(-look.y - sky_light.y - 0.06, 0.0) / 0.26;
	return exp(-aside * aside - deep * deep);
}
