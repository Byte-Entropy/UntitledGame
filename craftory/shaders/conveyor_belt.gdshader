shader_type spatial;
render_mode diffuse_lambert, specular_schlick_ggx;

global uniform bool pixelated_mode;

uniform float belt_speed = 1.8;
uniform float chevron_repeat = 2.0;
uniform vec3 track_color : source_color = vec3(0.18, 0.20, 0.22);
uniform vec3 stripe_color : source_color = vec3(0.24, 0.26, 0.28);
uniform vec3 chevron_color : source_color = vec3(0.84, 0.68, 0.18);

uniform bool fog_enabled = true;
uniform vec3 fog_color : source_color = vec3(0.45, 0.50, 0.47);
uniform float fog_start = 26.0;
uniform float fog_end = 108.0;

varying vec2 v_uv;
varying float v_view_dist;

void vertex() {
	v_uv = UV;
	vec4 view_pos = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	v_view_dist = -view_pos.z;
}

void fragment() {
	vec3 col = COLOR.rgb;
	float rough = 0.72;
	float metal = 0.34;

	if (v_uv.x >= 0.0) {
		float u = v_uv.x;
		float v = fract(v_uv.y * chevron_repeat - TIME * belt_speed);

		float rib = step(0.85, fract(v * 3.0));
		col = mix(track_color, stripe_color, rib * 0.45);

		float dx = abs(u - 0.5);
		float chevron_line = fract(v + dx * 0.85);
		float in_chevron = step(0.18, chevron_line) * step(chevron_line, 0.34) * step(dx, 0.36);
		col = mix(col, chevron_color, in_chevron);

		rough = 0.86;
		metal = 0.08;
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
	ROUGHNESS = rough;
	METALLIC = metal;
	SPECULAR = 0.22;
}
