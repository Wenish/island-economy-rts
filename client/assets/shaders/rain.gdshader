// Falling rain (DD-116): strokes in a box around the view, moved here only. UV = side and end of the stroke, UV2 = its random values,
// CUSTOM0 is not needed. Size and box follow the zoom, so rain looks the same from near and far.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded, shadows_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

varying float v_fade;

void vertex() {
	float zoom = air_view.w;
	float rate = 1.15 + 0.5 * UV2.y;
	float run = TIME * rate + UV2.x * 57.0;
	float cycle = floor(run);
	float t = run - cycle;
	vec2 at = hash22(vec2(UV2.x * 811.0 + cycle * 13.0, UV2.y * 677.0)) - 0.5;
	float box = zoom * 2.7;
	float high = zoom * 0.62;
	vec3 fall = normalize(vec3(0.62, 0.0, -0.30) * 0.16 * air_wind + vec3(0.0, -1.0, 0.0));
	vec3 foot = vec3(air_view.x + at.x * box, 0.0, air_view.y + at.y * box);
	vec3 centre = foot - fall * high * (1.0 - t);
	vec3 view = -INV_VIEW_MATRIX[2].xyz;
	vec3 side = normalize(cross(fall, view));
	float long = zoom * (0.030 + 0.022 * UV2.y) * mix(1.0, 1.35, air_sea);
	VERTEX = centre + side * UV.x * zoom * 0.00085 + fall * UV.y * long;
	// Fewer strokes in light rain.
	if (UV2.x > air_rain * 1.05) VERTEX = vec3(0.0, -1000.0, 0.0);
	v_fade = smoothstep(0.0, 0.12, t) * (0.65 + 0.35 * UV2.y);
	VERTEX = (inverse(MODEL_MATRIX) * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	ALBEDO = mix(air_sky_near, vec3(0.80, 0.88, 1.0), 0.45) * mix(1.15, 0.75, air_night) * (1.0 + air_flash);
	ALPHA = v_fade * smoothstep(-0.5, 0.5, UV.y) * 0.42;
}
