// Light of a ship's lantern on the water (DD-117): warm strokes that rock on the waves. Mesh: flat plane of size 2, UV2 unused.
shader_type spatial;
render_mode blend_add, depth_draw_never, cull_disabled, unshaded, shadows_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

varying vec2 v_ground;

void vertex() {
	v_ground = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
}

void fragment() {
	float near = clamp(1.0 - length(UV - 0.5) * 2.0, 0.0, 1.0);
	float ripple = vnoise(vec2(v_ground.x * 2.0 + v_ground.y, v_ground.y * 5.0 - v_ground.x * 2.0) + vec2(air_sea_time * 0.3, -air_sea_time * 0.8));
	float light = near * near * 0.45 + smoothstep(0.75 - near * 0.5, 0.85 - near * 0.4, ripple) * near * 0.8;
	ALBEDO = air_lamp_colour * light * air_lamps * mix(0.3, 1.0, air_night);
}
