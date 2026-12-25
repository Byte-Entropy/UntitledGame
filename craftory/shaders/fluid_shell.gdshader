shader_type spatial;
render_mode diffuse_lambert, specular_schlick_ggx;

global uniform bool fluid_xray_enabled;
global uniform vec3 fluid_xray_pos;
global uniform float fluid_xray_radius;
global uniform bool pixelated_mode;

uniform bool heavy_machine_mode = true;
uniform float plate_size = 1.45;
uniform float seam_width = 0.040;
uniform float bolt_inset = 0.14;
uniform float bolt_radius = 0.044;

uniform float roughness_value : hint_range(0.0, 1.0) = 0.66;
uniform float metallic_value : hint_range(0.0, 1.0) = 0.42;
uniform float specular_value : hint_range(0.0, 1.0) = 0.28;
uniform float grain_strength : hint_range(0.0, 0.25) = 0.065;
uniform float grime_strength : hint_range(0.0, 1.0) = 0.55;
uniform float wear_strength : hint_range(0.0, 1.0) = 0.45;

uniform bool fog_enabled = true;
uniform vec3 fog_color : source_color = vec3(0.45, 0.50, 0.47);
uniform float fog_start = 26.0;
uniform float fog_end = 104.0;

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
	float xray_rim = 0.0;
	if (fluid_xray_enabled) {
		float d = distance(v_world_pos, fluid_xray_pos);
		if (d < fluid_xray_radius) {
			discard;
		}
		if (d < fluid_xray_radius + 0.08) {
			xray_rim = 1.0;
		}
	}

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

	float plate_tint = (hash21(plate_id) - 0.5) * 0.12;
	vec3 col = COLOR.rgb + vec3(plate_tint);

	float rough = roughness_value;
	float metal = metallic_value;

	if (heavy_machine_mode) {
		float coarse = value_noise(uv * 1.4 + plate_id * 3.1);
		float pitted = value_noise(uv * 5.5);
		float streak = value_noise(vec2(uv.x * 1.5, uv.y * 13.0));
		col *= (1.0 + (streak - 0.5) * 0.10 + (pitted - 0.5) * 0.09);
		rough += (coarse - 0.5) * 0.16;

		float rust_mask = smoothstep(0.62, 0.88, value_noise(uv * 0.9 + vec2(5.1, 3.7)) * 0.65 + pitted * 0.35);
		float rust_amt = rust_mask * grime_strength * 0.44;
		col = mix(col, vec3(0.30, 0.17, 0.10), rust_amt);
		rough = mix(rough, 0.93, rust_amt);
		metal = mix(metal, 0.08, rust_amt);
	}

	float edge_x = min(local_uv.x, 1.0 - local_uv.x);
	float edge_y = min(local_uv.y, 1.0 - local_uv.y);
	float edge_dist = min(edge_x, edge_y);

	if (edge_dist < seam_width) {
		col *= 0.46;
		rough = max(rough, 0.92);
		metal *= 0.35;
	} else if (edge_dist < seam_width * 2.0) {
		col *= (1.0 + 0.16 * (0.5 + wear_strength));
		rough = min(rough, 0.42);
		metal = min(metal + 0.16, 0.78);
	}

	vec2 corner_uv = min(local_uv, 1.0 - local_uv);
	float bolt_d = length(corner_uv - vec2(bolt_inset));
	if (bolt_d < bolt_radius * 0.65) {
		col *= 1.22;
		rough = min(rough, 0.38);
		metal = min(metal + 0.20, 0.80);
	} else if (bolt_d < bolt_radius) {
		col *= 0.48;
		rough = max(rough, 0.90);
	}

	vec2 grain_cell = floor(uv * (pixelated_mode ? 8.0 : 12.0));
	float g = (hash21(grain_cell) - 0.5) * grain_strength * (pixelated_mode ? 3.2 : 2.2);
	col += col * g;

	if (xray_rim > 0.5) {
		col = mix(col, vec3(0.30, 0.88, 0.96), 0.78);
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
	ROUGHNESS = clamp(rough, 0.25, 0.98);
	METALLIC = clamp(metal, 0.02, 0.85);
	SPECULAR = specular_value;
}
