// Tufts, flowers and pebbles: painted.gdshader, but every one shrinks away at its own moment while zooming out.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, specular_disabled;

#define SHRINKING
#include "res://assets/shaders/painted_body.gdshaderinc"
