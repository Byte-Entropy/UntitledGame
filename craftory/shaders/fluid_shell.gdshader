shader_type spatial;
render_mode diffuse_lambert, specular_schlick_ggx;

global uniform bool fluid_xray_enabled;
global uniform vec3 fluid_xray_pos;
global uniform float fluid_xray_radius;
global uniform bool pixelated_mode;

uniform float plate_size = 1.25;
uniform float seam_width = 0.032;
uniform float bolt_inset = 0.13;
uniform float bolt_radius = 0.036;

uniform float roughness_value : hint_range(0.0, 1.0) = 0.68;
uniform float metallic_value : hint_range(0.0, 1.0) = 0.38;
uniform float specular_value : hint_range(0.0, 1.0) = 0.26;
uniform float grain_strength : hint_range(0.0, 0.2) = 0.045;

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

	vec2 plate_id = floor(uv / plate_size);
	vec2 local_uv = fract(uv / plate_size);

	float plate_tint = (hash21(plate_id) - 0.5) * 0.07;
	vec3 col = COLOR.rgb + vec3(plate_tint);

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

	vec2 grain_cell = floor(uv * (pixelated_mode ? 8.0 : 10.0));
	float g = (hash21(grain_cell) - 0.5) * grain_strength * (pixelated_mode ? 3.2 : 2.0);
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
	ROUGHNESS = roughness_value;
	METALLIC = metallic_value;
	SPECULAR = specular_value;
}
