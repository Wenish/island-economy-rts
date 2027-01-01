// Rocks in the open sea (DD-174, MountainModel.Sea.cs): layers of stone, a wet foot with weed, white tops.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, specular_disabled;

#define SEA_ROCK
#include "res://assets/shaders/mountain_body.gdshaderinc"
