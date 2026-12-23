// Tongues of fire on burning buildings: opaque painted shapes that lick upwards. UV.y = height in the tongue (0..1),
// UV2 = seed, size. Runs on the frame clock like smoke.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, unshaded, shadows_disabled;

uniform vec3 c_core : source_color;
uniform vec3 c_body : source_color;
uniform vec3 c_tip : source_color;

varying float v_height;
varying float v_seed;

void vertex() {
	float t = UV.y;
	float seed = UV2.x * 37.0;
	float size = UV2.y;
	float lick = 0.5 + 0.5 * sin(TIME * 7.3 + seed) * sin(TIME * 4.1 + seed * 1.7);
	VERTEX.y += t * size * (0.55 * lick - 0.12);
	float bend = t * t * size * 0.42;
	VERTEX.x += bend * sin(TIME * 6.1 + seed - t * 3.0);
	VERTEX.z += bend * cos(TIME * 5.3 + seed * 1.3 - t * 3.0);
	v_height = t;
	v_seed = seed;
}

void fragment() {
	float facing = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	// Hot in the middle and at the foot, red at the rim and the tip.
	float heat = facing * 0.85 + (1.0 - v_height) * 0.45 + 0.08 * sin(TIME * 11.0 + v_seed);
	vec3 c = mix(c_tip, c_body, smoothstep(0.42, 0.56, heat));
	ALBEDO = mix(c, c_core, smoothstep(0.80, 0.92, heat) * smoothstep(0.80, 0.45, v_height));
}
