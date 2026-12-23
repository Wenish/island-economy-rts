// Foam trail of a ship: two bow waves that open like a V and a churned strip behind the stern. The mesh is a flat plane
// scaled to the ship length (bow = +X).
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded, shadows_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

instance uniform float strength = 0.0;
varying vec2 v_at;
varying vec2 v_ground;

void vertex() {
	v_at = VERTEX.xz;
	v_ground = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
}

void fragment() {
	float behind = 0.48 - v_at.x; // 0 at the bow, grows aft
	float side = abs(v_at.y);
	float n = vnoise(v_ground * 5.0) * 0.6 + vnoise(v_ground * 11.0 + TIME * 0.5) * 0.4;
	float arm_at = 0.05 + behind * 0.24;
	float arm = smoothstep(0.050 + behind * 0.012, 0.0, abs(side - arm_at)) * smoothstep(0.0, 0.12, behind) * smoothstep(1.7, 0.5, behind);
	float churn = smoothstep(0.13, 0.03, side) * smoothstep(0.90, 1.00, behind) * smoothstep(2.0, 1.0, behind);
	float foam = arm * smoothstep(0.30, 0.55, n + arm * 0.2) + churn * smoothstep(0.38, 0.60, n);
	ALBEDO = vec3(0.90, 0.97, 0.97);
	ALPHA = clamp(foam * strength * 0.75, 0.0, 1.0);
}
