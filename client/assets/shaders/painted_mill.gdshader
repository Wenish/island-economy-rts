// Water mill: painted.gdshader plus a wheel that turns only while the mill grinds. A shader of its own like painted_ship.gdshader, because
// instance uniforms take space for every single instance.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, specular_disabled;

#define WATER_WHEEL
#include "res://assets/shaders/painted_body.gdshaderinc"
