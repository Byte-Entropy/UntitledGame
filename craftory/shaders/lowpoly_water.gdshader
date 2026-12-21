shader_type spatial;
render_mode blend_mix, depth_draw_always, cull_disabled, diffuse_lambert, specular_schlick_ggx;

global uniform bool pixelated_mode;

uniform float wave_height = 0.11;
uniform float wave_speed = 1.35;
uniform float wave_scale = 0.20;
uniform float alpha_value : hint_range(0.3, 1.0) = 0.80;
uniform vec3 foam_color : source_color = vec3(0.84, 0.91, 0.90);

uniform bool fog_enabled = true;
uniform vec3 fog_color : source_color = vec3(0.45, 0.50, 0.47);
uniform float fog_start = 26.0;
uniform float fog_end = 104.0;

varying float v_wave_crest;
varying float v_shore;
varying float v_depth;
varying vec3 v_world_pos;
varying float v_view_dist;

float hash21(vec2 p) {
	p = fract(p * vec2(127.1, 311.7));
	p += dot(p, p + 34.5);
	return fract(p.x * p.y);
}

void vertex() {
	vec3 world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float w1 = sin(world_pos.x * wave_scale + TIME * wave_speed);
	float w2 = cos(world_pos.z * wave_scale * 0.85 - TIME * wave_speed * 0.8);
	float w3 = sin((world_pos.x + world_pos.z) * wave_scale * 0.55 + TIME * wave_speed * 1.15);
	float h = (w1 + w2 + w3 * 0.6) * 0.38;

	VERTEX.y += h * wave_height;
	v_wave_crest = clamp(h * 0.5 + 0.5, 0.0, 1.0);
	v_shore = UV.x;
	v_depth = UV.y;
	v_world_pos = world_pos;

	vec4 view_pos = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	v_view_dist = -view_pos.z;
}

void fragment() {
	vec3 flat_normal = normalize(cross(dFdy(VERTEX), dFdx(VERTEX)));
	NORMAL = flat_normal;

	vec2 sample_xz = pixelated_mode ? floor(v_world_pos.xz * 4.0) / 4.0 : v_world_pos.xz;
	float ripple = sin(sample_xz.x * 1.8 + TIME * 1.7) * cos(sample_xz.y * 1.6 - TIME * 1.4) * 0.5 + 0.5;

	vec3 shallow_col = COLOR.rgb * 1.18;
	vec3 deep_col = COLOR.rgb * 0.62;
	vec3 base_col = mix(shallow_col, deep_col, clamp(v_depth, 0.0, 1.0));
	base_col *= mix(0.86, 1.14, v_wave_crest * 0.7 + ripple * 0.3);

	float shore_ripple = sin(v_shore * 10.0 - TIME * 2.2 + sample_xz.x * 0.45 + sample_xz.y * 0.45) * 0.5 + 0.5;
	float shore_foam = smoothstep(0.68, 0.94, v_shore + (shore_ripple - 0.5) * 0.16);

	vec2 fleck_cell = floor(sample_xz * 1.6 + vec2(TIME * 0.18, -TIME * 0.14));
	float fleck_rand = hash21(fleck_cell);
	float foam_flecks = step(0.968, fleck_rand) * (0.45 + 0.55 * v_wave_crest);

	float foam = clamp(shore_foam * 0.68 + foam_flecks * 0.55, 0.0, 1.0);
	vec3 col = mix(base_col, foam_color, foam);

	if (pixelated_mode) {
		col = floor(col * 16.0 + 0.5) / 16.0;
	}

	if (fog_enabled) {
		float fog_t = clamp((v_view_dist - fog_start) / max(fog_end - fog_start, 0.001), 0.0, 1.0);
		fog_t = pow(fog_t, 1.2);
		col = mix(col, fog_color, fog_t);
	}

	ALBEDO = clamp(col, 0.0, 1.0);
	ALPHA = clamp(alpha_value + foam * 0.14, 0.0, 0.96);
	ROUGHNESS = mix(0.22, 0.78, foam);
	SPECULAR = 0.48;
	METALLIC = 0.06;
}
