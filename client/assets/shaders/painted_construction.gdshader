// Buildings under construction: painted.gdshader cut off at the height that is built so far. A shader of its own, because
// discard and two-sided faces would cost time on every finished building.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, specular_disabled;

#define UNDER_CONSTRUCTION
#include "res://assets/shaders/painted_body.gdshaderinc"
