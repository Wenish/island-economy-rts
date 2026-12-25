// Ships: painted.gdshader plus yards and sails that turn around their mast. A shader of its own, because instance uniforms take
// space for every single instance, also for the many that would never use them.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, specular_disabled;

#define SAILING
#include "res://assets/shaders/painted_body.gdshaderinc"
