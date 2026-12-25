// Jet of water of a fire cart: drops fly in an arc from the nozzle to the fire, where they burst and fall.
// INSTANCE_CUSTOM: rgb = way from the nozzle to the goal, a = age (0..1), both set by SprayRenderer.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, unshaded, shadows_disabled;

#include "res://assets/shaders/painterly.gdshaderinc"

// Progress of shrinking away while zooming out (ViewDetail.cs).
uniform float shrink = -1.0;
uniform vec3 c_water : source_color;
uniform vec3 c_foam : source_color;

// Share of the life of a drop in the air, the rest is the splash.
const float FLIGHT = 0.68;

varying float v_splash;
varying float v_white;
varying vec3 v_n;

void vertex() {
	vec3 way = INSTANCE_CUSTOM.rgb;
	float age = INSTANCE_CUSTOM.a;
	vec2 r = hash22(vec2(float(INSTANCE_ID) * 7.31, 3.7));
	float s = min(age / FLIGHT, 1.0);
	float splash = max(age - FLIGHT, 0.0) / (1.0 - FLIGHT);
	float arc = 0.22 + 0.16 * length(way);
	vec3 at = way * s + vec3(0.0, arc * 4.0 * s * (1.0 - s), 0.0);
	vec3 along = normalize(way + vec3(0.0, arc * 4.0 * (1.0 - 2.0 * s), 0.0));
	// The jet is tight at the nozzle and frays on its way.
	float angle = r.x * 6.2832;
	vec3 fray = vec3(cos(angle), r.y - 0.5, sin(angle));
	at += fray * 0.075 * s * s;
	at += vec3(fray.x, 0.55 + r.y * 0.6, fray.z) * 0.26 * splash - vec3(0.0, 0.42, 0.0) * splash * splash;
	float size = mix(0.8, 1.35, r.y) * mix(0.75, 1.15, s) * (1.0 - 0.65 * splash) * kept(shrink, r.x);
	vec3 v = VERTEX * size;
	v += along * dot(v, along) * 1.9 * (1.0 - smoothstep(0.0, 0.3, splash));
	VERTEX = v + at;
	v_splash = splash;
	v_white = clamp(0.25 + 0.5 * r.x + 0.5 * splash, 0.0, 1.0);
	v_n = NORMAL;
}

void fragment() {
	float lit = clamp(v_n.y * 0.5 + 0.5, 0.0, 1.0);
	ALBEDO = mix(c_water, c_foam, v_white) * mix(vec3(0.80, 0.86, 0.92), vec3(1.0), lit) * air_tint * (1.0 + air_flash);
	ALPHA = 0.92 * (1.0 - smoothstep(0.55, 1.0, v_splash));
}
