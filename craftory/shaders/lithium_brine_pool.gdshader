shader_type spatial;
render_mode blend_mix, depth_draw_always, cull_disabled, diffuse_lambert, specular_schlick_ggx;

global uniform bool pixelated_mode;

uniform vec3 fog_color : source_color = vec3(0.45, 0.50, 0.47);
uniform float fog_start = 26.0;
uniform float fog_end = 104.0;

varying vec3 v_world_pos;
varying float v_view_dist;
varying float v_radial;

void vertex() {
	vec3 world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float w = sin(world_pos.x * 1.9 + TIME * 1.3) * cos(world_pos.z * 1.7 - TIME * 1.1);
	VERTEX.y += w * 0.025;
	v_world_pos = world_pos;
	v_radial = UV.x;
	vec4 view_pos = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	v_view_dist = -view_pos.z;
}

void fragment() {
	vec2 xz = pixelated_mode ? floor(v_world_pos.xz * 5.0) / 5.0 : v_world_pos.xz;
	float ripple = sin(xz.x * 2.6 + TIME * 1.55) * cos(xz.y * 2.4 - TIME * 1.25) * 0.5 + 0.5;

	vec3 deep_emerald = vec3(0.16, 0.56, 0.44);
	vec3 shallow_mint = vec3(0.56, 0.84, 0.72);
	vec3 col = mix(deep_emerald, shallow_mint, smoothstep(0.35, 0.98, v_radial));
	col *= mix(0.92, 1.10, ripple);

	if (pixelated_mode) {
		col = floor(col * 16.0 + 0.5) / 16.0;
	}

	float fog_t = clamp((v_view_dist - fog_start) / max(fog_end - fog_start, 0.001), 0.0, 1.0);
	col = mix(col, fog_color, fog_t);

	ALBEDO = col;
	ALPHA = mix(0.68, 0.86, v_radial * 0.5 + ripple * 0.25);
	ROUGHNESS = 0.14;
	SPECULAR = 0.65;
	METALLIC = 0.05;
}
