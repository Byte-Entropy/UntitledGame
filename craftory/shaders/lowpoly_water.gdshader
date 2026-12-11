shader_type spatial;
render_mode blend_mix, depth_draw_opaque, diffuse_lambert, specular_schlick_ggx;

uniform vec3 shallow_color : source_color = vec3(0.22, 0.42, 0.44);
uniform vec3 deep_color : source_color = vec3(0.11, 0.24, 0.30);
uniform float wave_height = 0.16;
uniform float wave_speed = 1.4;
uniform float wave_scale = 0.14;
uniform float alpha_value : hint_range(0.2, 1.0) = 0.84;

uniform bool fog_enabled = true;
uniform vec3 fog_color : source_color = vec3(0.43, 0.48, 0.44);
uniform float fog_start = 75.0;
uniform float fog_end = 260.0;

varying float v_wave_crest;
varying float v_view_dist;

void vertex() {
	vec3 world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float w1 = sin(world_pos.x * wave_scale + TIME * wave_speed);
	float w2 = cos(world_pos.z * wave_scale * 0.85 - TIME * wave_speed * 0.8);
	float w3 = sin((world_pos.x + world_pos.z) * wave_scale * 0.55 + TIME * wave_speed * 1.15);
	float h = (w1 + w2 + w3 * 0.6) * 0.38;

	VERTEX.y += h * wave_height;
	v_wave_crest = clamp(h * 0.5 + 0.5, 0.0, 1.0);

	vec4 view_pos = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	v_view_dist = -view_pos.z;
}

void fragment() {
	vec3 flat_normal = normalize(cross(dFdy(VERTEX), dFdx(VERTEX)));
	NORMAL = flat_normal;

	vec3 col = mix(deep_color, shallow_color, v_wave_crest);

	if (fog_enabled) {
		float fog_t = clamp((v_view_dist - fog_start) / max(fog_end - fog_start, 0.001), 0.0, 1.0);
		fog_t = fog_t * fog_t;
		col = mix(col, fog_color, fog_t);
	}

	ALBEDO = clamp(col, 0.0, 1.0);
	ALPHA = alpha_value;
	ROUGHNESS = 0.28;
	SPECULAR = 0.45;
	METALLIC = 0.05;
}
