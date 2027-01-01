// Falling rain (DD-117): strokes in a box around the view, moved here only. UV = side and end of the stroke, UV2 = its random values.
// Every stroke has its place in the world, never on the screen: rain that sticks to the picture while the island moves below makes
// people sick. Panning and turning carry it along with the ground. Strokes near the eye run a little ahead of it (parallax).
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded, shadows_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

// How much faster than the ground the nearest strokes pass by. More looks deeper but is harder on the stomach.
const float PARALLAX = 0.30;

// Faint while the camera moves (WeatherEffects.FollowCamera).
uniform float calm = 1.0;

varying float v_fade;

// Rain around the photo camera (DD-170): every stroke falls in a box that repeats across the world, so flying passes through it.
void around_the_eye(vec2 corner, vec2 seed, vec3 look, out vec3 place, out float fade) {
	vec3 eye = air_eye.xyz;
	vec2 own = hash22(vec2(seed.x * 523.0, seed.y * 389.0) + 7.0);
	float box = mix(9.0, 70.0, own.x);
	vec3 fall = normalize(vec3(0.62, 0.0, -0.30) * 0.16 * air_wind + vec3(0.0, -1.0, 0.0));
	vec3 at = vec3(hash22(vec2(seed.x * 811.0, seed.y * 677.0)), fract(seed.x * 57.31)).xzy * box;
	at += fall * TIME * (16.0 + 10.0 * own.y);
	// The box lies ahead of the eye.
	vec3 middle = eye + look * box * 0.42;
	at += round((middle - at) / box) * box;
	vec3 from = at - eye;
	float away = length(from);
	float ahead = dot(from, look);
	vec3 side = normalize(cross(fall, from));
	place = at + side * corner.x * max(away, 1.0) * 0.00075 * (1.0 + 0.5 * air_sea) + fall * corner.y * mix(0.45, 1.5, own.x) * mix(1.0, 1.4, air_sea);
	vec3 edge = abs(at - middle) / box * 2.0;
	fade = smoothstep(1.0, 0.75, max(edge.x, max(edge.y, edge.z))) * smoothstep(1.2, 4.0, ahead) * mix(0.95, 0.55, own.x);
	if (seed.x > air_rain * 1.05) place = vec3(0.0, -1000.0, 0.0);
}

void vertex() {
	if (air_eye.w > 0.5) {
		vec3 place;
		float fade;
		around_the_eye(UV, UV2, -INV_VIEW_MATRIX[2].xyz, place, fade);
		v_fade = fade;
		VERTEX = (inverse(MODEL_MATRIX) * vec4(place, 1.0)).xyz;
	} else {
	float zoom = air_view.w;
	vec2 own = hash22(vec2(UV2.x * 523.0, UV2.y * 389.0) + 7.0);
	// Most strokes are far away, few are near.
	float near = own.x * own.x;

	// The size is fixed in the world as well. Zooming fades a stroke out and back in at the next size, each at another moment.
	float level = log2(zoom) * 2.0 + own.y;
	float ahead = ceil(level) - level;
	float size = zoom * exp2(ahead * 0.5);
	float change = smoothstep(0.0, 0.12, ahead) * (1.0 - smoothstep(0.88, 1.0, ahead));

	float run = TIME * (1.10 + 0.50 * near + 0.15 * UV2.y) + UV2.x * 57.0;
	float cycle = floor(run);
	float t = run - cycle;
	float high = size * 0.50;
	vec3 fall = normalize(vec3(0.62, 0.0, -0.30) * 0.16 * air_wind + vec3(0.0, -1.0, 0.0));

	// The pattern repeats across the world, this is the copy closest to the view. The view lies nearer to the eye than the focus,
	// because high strokes show up farther back in the picture.
	float box = size * 2.7;
	vec2 slip = air_view.xy * PARALLAX * near;
	vec2 middle = air_view.xy + vec2(sin(air_view.z), cos(air_view.z)) * high * 0.39 + slip;
	vec2 at = hash22(vec2(UV2.x * 811.0 + cycle * 13.0, UV2.y * 677.0));
	at = (at + round(middle / box - at)) * box - slip;

	vec3 centre = vec3(at.x, 0.0, at.y) - fall * high * (1.0 - t);
	vec3 view = -INV_VIEW_MATRIX[2].xyz;
	vec3 side = normalize(cross(fall, view));
	float long = size * mix(0.026, 0.056, near) * mix(1.0, 1.35, air_sea);
	VERTEX = centre + side * UV.x * zoom * mix(0.00075, 0.00125, near) + fall * UV.y * long;
	// Fewer strokes in light rain.
	if (UV2.x > air_rain * 1.05) VERTEX = vec3(0.0, -1000.0, 0.0);
	v_fade = smoothstep(0.0, 0.12, t) * change * mix(1.0, 0.70, near);
	VERTEX = (inverse(MODEL_MATRIX) * vec4(VERTEX, 1.0)).xyz;
	}
}

void fragment() {
	ALBEDO = mix(air_sky_near, vec3(0.80, 0.88, 1.0), 0.45) * mix(1.15, 0.75, air_night) * (1.0 + air_flash);
	ALPHA = v_fade * smoothstep(-0.5, 0.5, UV.y) * 0.42 * calm;
}
