shader_type spatial;
render_mode diffuse_lambert, specular_schlick_ggx;

global uniform bool pixelated_mode;

uniform float belt_speed = 1.8;
uniform float chevron_repeat = 2.0;
uniform vec3 track_color : source_color = vec3(0.18, 0.20, 0.22);
uniform vec3 stripe_color : source_color = vec3(0.24, 0.26, 0.28);
uniform vec3 chevron_color : source_color = vec3(0.84, 0.68, 0.18);

uniform float plate_size = 1.15;
uniform float seam_width = 0.036;
uniform float bolt_inset = 0.14;
uniform float bolt_radius = 0.04;
uniform float grain_strength : hint_range(0.0, 0.2) = 0.045;

uniform bool fog_enabled = true;
uniform vec3 fog_color : source_color = vec3(0.45, 0.50, 0.47);
uniform float fog_start = 26.0;
uniform float fog_end = 104.0;

varying vec2 v_uv;
varying vec3 v_world_pos;
varying vec3 v_world_normal;
varying float v_view_dist;

float hash21(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

void vertex() {
	v_uv = UV;
	vec4 wp = MODEL_MATRIX * vec4(VERTEX, 1.0);
	v_world_pos = wp.xyz;
	v_world_normal = abs(mat3(MODEL_MATRIX) * NORMAL);
	vec4 view_pos = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	v_view_dist = -view_pos.z;
}

void fragment() {
	vec3 col = COLOR.rgb;
	float rough = 0.72;
	float metal = 0.34;

	if (v_uv.x >= 0.0) {
		float u = pixelated_mode ? floor(v_uv.x * 16.0) / 16.0 : v_uv.x;
		float v = fract(v_uv.y * chevron_repeat - TIME * belt_speed);
		if (pixelated_mode) {
			v = floor(v * 16.0) / 16.0;
		}

		float rib = step(0.85, fract(v * 3.0));
		col = mix(track_color, stripe_color, rib * 0.45);

		float dx = abs(u - 0.5);
		float chevron_line = fract(v + dx * 0.85);
		float in_chevron = step(0.18, chevron_line) * step(chevron_line, 0.34) * step(dx, 0.36);
		col = mix(col, chevron_color, in_chevron);

		rough = 0.86;
		metal = 0.08;
	} else {
		vec2 puv;
		if (v_world_normal.y >= v_world_normal.x && v_world_normal.y >= v_world_normal.z) {
			puv = v_world_pos.xz;
		} else if (v_world_normal.x >= v_world_normal.z) {
			puv = v_world_pos.zy;
		} else {
			puv = v_world_pos.xy;
		}

		if (pixelated_mode) {
			puv = floor(puv * 10.0) / 10.0;
		}

		vec2 plate_id = floor(puv / plate_size);
		vec2 local_uv = fract(puv / plate_size);

		float plate_tint = (hash21(plate_id) - 0.5) * 0.07;
		col += vec3(plate_tint);

		float edge_x = min(local_uv.x, 1.0 - local_uv.x);
		float edge_y = min(local_uv.y, 1.0 - local_uv.y);
		float edge_dist = min(edge_x, edge_y);

		if (edge_dist < seam_width) {
			col *= 0.62;
		} else if (edge_dist < seam_width * 1.7) {
			col *= 1.06;
		}

		vec2 corner_uv = min(local_uv, 1.0 - local_uv);
		float bolt_d = length(corner_uv - vec2(bolt_inset));
		if (bolt_d < bolt_radius * 0.65) {
			col *= 1.16;
		} else if (bolt_d < bolt_radius) {
			col *= 0.58;
		}

		vec2 grain_cell = floor(puv * (pixelated_mode ? 8.0 : 10.0));
		float g = (hash21(grain_cell) - 0.5) * grain_strength * (pixelated_mode ? 3.2 : 2.0);
		col += col * g;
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
