// Soft dark spot below tufts, flowers, pebbles and gravel (DD-177): ties them to the ground without a real shadow. There are thousands of
// them, so it is two triangles and one multiplication: no texture, no noise, no light.
shader_type spatial;
render_mode blend_mul, depth_draw_never, cull_disabled, unshaded, shadows_disabled, fog_disabled, skip_vertex_transform;

#include "res://assets/shaders/painterly.gdshaderinc"

// Progress of shrinking away while zooming out (ViewDetail.cs); INSTANCE_CUSTOM.a = rank of the thing.
uniform float shrink = -1.0;
uniform vec3 shade : source_color = vec3(0.78, 0.79, 0.82);

void vertex() {
	VERTEX = (VIEW_MATRIX * MODEL_MATRIX * vec4(VERTEX * kept(shrink, INSTANCE_CUSTOM.a), 1.0)).xyz;
	// A little towards the eye, so it does not flicker with the ground.
	VERTEX.z += 0.012;
}

void fragment() {
	float near = max(1.0 - dot(UV, UV), 0.0);
	// From afar only the spots would be left of the small things, and the meadow would look peppered.
	float px = max(length(dFdx(UV)), length(dFdy(UV)));
	ALBEDO = mix(vec3(1.0), shade, near * near * (1.0 - smoothstep(0.14, 0.36, px)));
}
