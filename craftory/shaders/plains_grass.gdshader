shader_type spatial;
render_mode cull_disabled, diffuse_lambert, specular_disabled;

uniform vec3 base_color : source_color = vec3(0.22, 0.32, 0.16);
uniform vec3 tip_color : source_color = vec3(0.38, 0.49, 0.24);
uniform float wind_speed = 2.1;
uniform float wind_strength = 0.22;
uniform float wind_scale = 0.14;

uniform bool fog_enabled = true;
uniform vec3 fog_color : source_color = vec3(0.43, 0.48, 0.44);
uniform float fog_start = 38.0;
uniform float fog_end = 135.0;

varying float v_height;
varying float v_view_dist;

void vertex() {
	v_height = clamp(UV.y, 0.0, 1.0);
	vec3 world_origin = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	float phase = world_origin.x * wind_scale + world_origin.z * wind_scale * 0.75 + TIME * wind_speed;
	float gust = sin(phase) + cos(phase * 0.57 + world_origin.z * 0.08) * 0.45;

	float bend = v_height * v_height * wind_strength;
	VERTEX.x += gust * bend;
	VERTEX.z += gust * bend * 0.45;
	VERTEX.y -= abs(gust) * bend * 0.18;

	vec4 view_pos = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	v_view_dist = -view_pos.z;
}

void fragment() {
	vec3 col = mix(base_color, tip_color, v_height) * COLOR.rgb;

	if (fog_enabled) {
		float fog_t = clamp((v_view_dist - fog_start) / max(fog_end - fog_start, 0.001), 0.0, 1.0);
		fog_t = pow(fog_t, 1.35);
		col = mix(col, fog_color, fog_t);
	}

	ALBEDO = clamp(col, 0.0, 1.0);
	ROUGHNESS = 0.92;
	METALLIC = 0.0;
}
