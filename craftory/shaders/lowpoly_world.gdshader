shader_type spatial;
render_mode diffuse_lambert, specular_schlick_ggx;

global uniform bool pixelated_mode;

uniform float roughness_value : hint_range(0.0, 1.0) = 0.88;
uniform float specular_value : hint_range(0.0, 1.0) = 0.12;

uniform float grain_strength : hint_range(0.0, 0.25) = 0.055;
uniform float grain_scale : hint_range(0.5, 16.0) = 3.5;

uniform bool fog_enabled = true;
uniform vec3 fog_color : source_color = vec3(0.45, 0.50, 0.47);
uniform float fog_start = 26.0;
uniform float fog_end = 104.0;

varying vec3 v_world_pos;
varying float v_view_dist;

float hash31(vec3 p) {
	p = fract(p * 0.1031);
	p += dot(p, p.yzx + 33.33);
	return fract((p.x + p.y) * p.z);
}

void vertex() {
	vec4 world_pos = MODEL_MATRIX * vec4(VERTEX, 1.0);
	v_world_pos = world_pos.xyz;
	vec4 view_pos = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	v_view_dist = -view_pos.z;
}

void fragment() {
	vec3 col = COLOR.rgb;

	if (grain_strength > 0.001) {
		float scale = pixelated_mode ? 5.0 : grain_scale;
		float strength = pixelated_mode ? max(grain_strength, 0.095) : grain_strength;
		vec3 cell = floor(v_world_pos * scale);
		float n = hash31(cell) - 0.5;
		col += col * (n * strength * 2.0);
	}

	if (pixelated_mode) {
		col = floor(col * 16.0 + 0.5) / 16.0;
	}

	if (fog_enabled) {
		float fog_t = clamp((v_view_dist - fog_start) / max(fog_end - fog_start, 0.001), 0.0, 1.0);
		fog_t = pow(fog_t, 1.2);
		col = mix(col, fog_color, fog_t);
	}

	ALBEDO = clamp(col, 0.0, 1.0);
	ROUGHNESS = roughness_value;
	SPECULAR = specular_value;
	METALLIC = 0.0;
}
