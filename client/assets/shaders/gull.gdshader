// Gulls that circle over the coast. INSTANCE_CUSTOM: r = phase, g = radius (tiles), b = speed, a = turning direction.
// The whole flight happens here, so a flock costs no per-frame work.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, unshaded, shadows_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

// Progress of shrinking away while zooming out (ViewDetail.cs).
uniform float shrink = -1.0;

varying vec3 v_color;

void vertex() {
	// They sleep at night and take shelter from a storm.
	VERTEX *= kept(shrink, INSTANCE_CUSTOM.r) * (1.0 - smoothstep(0.35, 0.9, max(air_night, air_sea)));
	float phase = INSTANCE_CUSTOM.r * TAU;
	float radius = INSTANCE_CUSTOM.g;
	float dir = INSTANCE_CUSTOM.a > 0.5 ? 1.0 : -1.0;
	float a = phase + TIME * INSTANCE_CUSTOM.b / radius * dir;
	// Wing beats alternate with gliding.
	float effort = smoothstep(-0.2, 0.5, sin(TIME * 0.7 + phase * 3.0));
	float beat = sin(TIME * 9.0 + phase * 5.0) * effort + 0.35 * (1.0 - effort);
	VERTEX.y += abs(VERTEX.x) * abs(VERTEX.x) * beat * 2.2;
	// Bank into the turn, head along the circle.
	float bank = 0.35 * dir;
	VERTEX.xy = mat2(vec2(cos(bank), sin(bank)), vec2(-sin(bank), cos(bank))) * VERTEX.xy;
	vec2 out_ = vec2(cos(a), sin(a));
	vec2 ahead = vec2(-out_.y, out_.x) * dir;
	vec2 side = vec2(-ahead.y, ahead.x);
	float lift = VERTEX.y;
	VERTEX.xz = side * VERTEX.x + ahead * VERTEX.z + out_ * vec2(radius, radius * 0.7);
	VERTEX.y += 0.35 * sin(TIME * 0.5 + phase * 2.0);
	// The wing on the outside of the turn catches the sun.
	v_color = COLOR.rgb * (0.94 + clamp(lift, -0.10, 0.06));
}

void fragment() {
	ALBEDO = mix(pow((v_color + 0.055) / 1.055, vec3(2.4)), v_color / 12.92, lessThan(v_color, vec3(0.04045))) * air_tint;
}
