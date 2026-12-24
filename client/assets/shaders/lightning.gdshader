// Lightning bolt (DD-116). UV.x = across the stroke (-1..1), glow = brightness of the moment.
shader_type spatial;
render_mode blend_add, depth_draw_never, cull_disabled, unshaded, shadows_disabled;

uniform vec3 c_bolt : source_color = vec3(1.0);
uniform float glow = 0.0;

void fragment() {
	float across = abs(UV.x);
	ALBEDO = c_bolt * (smoothstep(0.30, 0.10, across) + pow(1.0 - across, 2.0) * 0.30) * glow * UV.y;
}
