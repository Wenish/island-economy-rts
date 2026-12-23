// Hand-painted look of every mesh built with MeshKit. The surface kind comes from CUSTOM0.r (see Surface.cs enum),
// UV is the position on the face in tiles (v runs upwards), UV2 the size of the face.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, specular_disabled;

#include "res://assets/shaders/painted_body.gdshaderinc"
