shader_type spatial;
render_mode diffuse_lambert, specular_schlick_ggx;

global uniform bool pixelated_mode;

uniform bool heavy_machine_mode = false;
uniform float plate_size = 1.25;
uniform float seam_width = 0.032;
uniform float bolt_inset = 0.13;
uniform float bolt_radius = 0.036;

uniform float roughness_value : hint_range(0.0, 1.0) = 0.72;
uniform float metallic_value : hint_range(0.0, 1.0) = 0.34;
uniform float specular_value : hint_range(0.0, 1.0) = 0.24;
uniform float grain_strength : hint_range(0.0, 0.25) = 0.045;
uniform float grime_strength : hint_range(0.0, 1.0) = 0.0;
uniform float wear_strength : hint_range(0.0, 1.0) = 0.0;
uniform float outline_strength : hint_range(0.0, 1.0) = 0.45;

uniform bool fog_enabled = true;
uniform vec3 fog_color : source_color = vec3(0.45, 0.50, 0.47);
uniform float fog_start = 26.0;
uniform float fog_end = 108.0;

varying vec3 v_local_pos;
varying vec3 v_local_normal;
varying vec3 v_world_pos;
varying float v_view_dist;

float hash21(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float value_noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = hash21(i);
	float b = hash21(i + vec2(1.0, 0.0));
	float c = hash21(i + vec2(0.0, 1.0));
	float d = hash21(i + vec2(1.0, 1.0));
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

void vertex() {
	v_local_pos = VERTEX;
	v_local_normal = abs(NORMAL);
	vec4 world_pos = MODEL_MATRIX * vec4(VERTEX, 1.0);
	v_world_pos = world_pos.xyz;
	vec4 view_pos = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	v_view_dist = -view_pos.z;
}

void fragment() {
	vec2 uv;
	if (v_local_normal.y >= v_local_normal.x && v_local_normal.y >= v_local_normal.z) {
		uv = v_local_pos.xz;
	} else if (v_local_normal.x >= v_local_normal.z) {
		uv = v_local_pos.zy;
	} else {
		uv = v_local_pos.xy;
	}

	if (pixelated_mode) {
		uv = floor(uv * 10.0) / 10.0;
	}

	vec2 plate_uv = uv / plate_size;
	if (heavy_machine_mode) {
		float row = floor(plate_uv.y);
		plate_uv.x += mod(row, 2.0) * 0.5;
	}

	vec2 plate_id = floor(plate_uv);
	vec2 local_uv = fract(plate_uv);

	float plate_var = heavy_machine_mode ? 0.14 : 0.07;
	float plate_tint = (hash21(plate_id) - 0.5) * plate_var;
	vec3 col = COLOR.rgb + vec3(plate_tint);

	float rough = roughness_value;
	float metal = metallic_value;

	if (heavy_machine_mode) {
		float coarse = value_noise(uv * 1.35 + plate_id * 3.7);
		float pitted = value_noise(uv * 5.8);
		float streak = value_noise(vec2(uv.x * 1.4, uv.y * 14.0));
		float brushed = (streak - 0.5) * 0.11 + (pitted - 0.5) * 0.10;
		col *= (1.0 + brushed);
		rough += (coarse - 0.5) * 0.18 + (pitted - 0.5) * 0.10;

		float rust_mask = smoothstep(0.60, 0.86, value_noise(uv * 0.85 + vec2(7.3, 2.1)) * 0.65 + pitted * 0.35);
		float rust_amt = rust_mask * grime_strength * 0.52;
		vec3 rust_col = vec3(0.30, 0.17, 0.09);
		col = mix(col, rust_col, rust_amt);
		rough = mix(rough, 0.94, rust_amt);
		metal = mix(metal, 0.08, rust_amt);

		float base_grime = (1.0 - smoothstep(0.0, 1.35, max(v_local_pos.y, 0.0))) * grime_strength;
		col *= (1.0 - base_grime * 0.34);
		rough = mix(rough, 0.92, base_grime * 0.65);
		metal = mix(metal, 0.10, base_grime * 0.5);
	}

	float edge_x = min(local_uv.x, 1.0 - local_uv.x);
	float edge_y = min(local_uv.y, 1.0 - local_uv.y);
	float edge_dist = min(edge_x, edge_y);

	if (edge_dist < seam_width) {
		col *= heavy_machine_mode ? 0.44 : 0.62;
		rough = max(rough, 0.92);
		metal *= 0.35;
	} else if (edge_dist < seam_width * 2.1) {
		float bevel = heavy_machine_mode ? (1.0 + 0.18 * (0.5 + wear_strength)) : 1.06;
		col *= bevel;
		if (heavy_machine_mode) {
			rough = min(rough, 0.42);
			metal = min(metal + 0.18, 0.78);
		}
	} else if (heavy_machine_mode && edge_dist < seam_width * 4.2) {
		float grime_band = (1.0 - (edge_dist - seam_width * 2.1) / (seam_width * 2.1)) * grime_strength;
		col *= (1.0 - grime_band * 0.22);
		rough = mix(rough, 0.88, grime_band * 0.5);
	}

	vec2 corner_uv = min(local_uv, 1.0 - local_uv);
	float bolt_d = length(corner_uv - vec2(bolt_inset));
	if (heavy_machine_mode) {
		float mid_x_bolt = length(vec2(abs(local_uv.x - 0.5), corner_uv.y - bolt_inset));
		float mid_y_bolt = length(vec2(corner_uv.x - bolt_inset, abs(local_uv.y - 0.5)));
		bolt_d = min(bolt_d, min(mid_x_bolt, mid_y_bolt));
	}

	if (bolt_d < bolt_radius * 0.65) {
		col *= heavy_machine_mode ? 1.24 : 1.16;
		rough = min(rough, 0.38);
		metal = min(metal + 0.22, 0.82);
	} else if (bolt_d < bolt_radius) {
		col *= heavy_machine_mode ? 0.46 : 0.58;
		rough = max(rough, 0.90);
	}

	vec2 grain_cell = floor(uv * (pixelated_mode ? 8.0 : 12.0));
	float g = (hash21(grain_cell) - 0.5) * grain_strength * (pixelated_mode ? 3.2 : 2.2);
	col += col * g;

	if (pixelated_mode) {
		col = floor(col * 16.0 + 0.5) / 16.0;
	}

	if (outline_strength > 0.001) {
		float ndv = abs(dot(normalize(NORMAL), normalize(VIEW)));
		float edge_rim = smoothstep(0.30, 0.08, ndv) * outline_strength * (1.0 - smoothstep(32.0, 68.0, v_view_dist));
		col = mix(col, vec3(0.06, 0.07, 0.08), edge_rim);
	}

	if (fog_enabled) {
		float fog_t = clamp((v_view_dist - fog_start) / max(fog_end - fog_start, 0.001), 0.0, 1.0);
		fog_t = pow(fog_t, 1.2);
		col = mix(col, fog_color, fog_t);
	}

	ALBEDO = clamp(col, 0.0, 1.0);
	ROUGHNESS = clamp(rough, 0.25, 0.98);
	METALLIC = clamp(metal, 0.02, 0.85);
	SPECULAR = specular_value;
}
