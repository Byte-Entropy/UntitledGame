shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_lambert, specular_schlick_ggx;

global uniform bool pixelated_mode;

uniform vec3 fog_color : source_color = vec3(0.45, 0.50, 0.47);
uniform float fog_start = 26.0;
uniform float fog_end = 104.0;

varying vec3 v_world_pos;
varying float v_view_dist;

void vertex() {
	vec3 world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float ripple = sin(world_pos.x * 2.2 + TIME * 1.1) * cos(world_pos.z * 2.0 - TIME * 0.9);
	VERTEX.y += ripple * 0.018;
	v_world_pos = world_pos;
	vec4 view_pos = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	v_view_dist = -view_pos.z;
}

void fragment() {
	vec2 xz = pixelated_mode ? floor(v_world_pos.xz * 6.0) / 6.0 : v_world_pos.xz;
	float shimmer = sin(xz.x * 3.4 + TIME * 1.35) * cos(xz.y * 3.1 - TIME * 1.15) * 0.5 + 0.5;
	vec3 oil_base = vec3(0.032, 0.030, 0.034);
	vec3 oil_sheen = vec3(0.075, 0.088, 0.105);
	vec3 col = mix(oil_base, oil_sheen, smoothstep(0.62, 0.96, shimmer) * 0.55);

	if (pixelated_mode) {
		col = floor(col * 16.0 + 0.5) / 16.0;
	}

	float fog_t = clamp((v_view_dist - fog_start) / max(fog_end - fog_start, 0.001), 0.0, 1.0);
	col = mix(col, fog_color, fog_t);

	ALBEDO = col;
	ROUGHNESS = mix(0.08, 0.18, shimmer);
	SPECULAR = 0.88;
	METALLIC = 0.25;
}
