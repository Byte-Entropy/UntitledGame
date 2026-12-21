shader_type spatial;
render_mode cull_disabled, diffuse_lambert, specular_disabled;

global uniform bool pixelated_mode;

uniform vec3 root_color : source_color = vec3(0.13, 0.24, 0.10);
uniform vec3 mid_color : source_color = vec3(0.28, 0.43, 0.16);
uniform vec3 tip_color : source_color = vec3(0.49, 0.62, 0.22);

uniform vec2 wind_dir = vec2(0.82, 0.57);
uniform float wind_speed = 2.4;
uniform float wind_strength = 0.46;
uniform float wind_wave_scale = 0.095;

uniform bool fog_enabled = true;
uniform vec3 fog_color : source_color = vec3(0.45, 0.50, 0.47);
uniform float fog_start = 26.0;
uniform float fog_end = 104.0;
uniform float grass_fade_start = 62.0;
uniform float grass_fade_end = 94.0;

varying float v_height;
varying float v_gust;
varying float v_view_dist;

void vertex() {
	v_height = clamp(UV.y, 0.0, 1.0);
	vec3 world_origin = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	vec4 origin_view = MODELVIEW_MATRIX * vec4(0.0, 0.0, 0.0, 1.0);
	float dist = -origin_view.z;
	float shrink = 1.0 - smoothstep(grass_fade_start, grass_fade_end, dist);

	vec2 dir = normalize(wind_dir);
	float wave_coord = dot(world_origin.xz, dir) * wind_wave_scale - TIME * wind_speed;
	float cross_coord = dot(world_origin.xz, vec2(-dir.y, dir.x)) * (wind_wave_scale * 0.65) + TIME * (wind_speed * 0.4);
	float rolling_gust = sin(wave_coord) * 0.65 + sin(wave_coord * 1.9 + cross_coord) * 0.35;
	float flutter = sin(TIME * 5.2 + world_origin.x * 1.3 + world_origin.z * 1.1) * 0.14;

	float sway = (0.35 + rolling_gust * 0.65 + flutter);
	float flex = pow(v_height, 1.75) * wind_strength;

	VERTEX *= shrink;

	vec3 local_wind = (inverse(MODEL_MATRIX) * vec4(dir.x, 0.0, dir.y, 0.0)).xyz;
	VERTEX.x += local_wind.x * sway * flex * shrink;
	VERTEX.z += local_wind.z * sway * flex * shrink;
	VERTEX.y -= abs(sway) * flex * 0.28 * shrink;

	v_gust = clamp(rolling_gust * 0.5 + 0.5, 0.0, 1.0);

	vec4 view_pos = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	v_view_dist = -view_pos.z;
}

void fragment() {
	float h = pixelated_mode ? floor(v_height * 4.0) / 4.0 : v_height;
	vec3 grad = mix(root_color, mid_color, smoothstep(0.0, 0.55, h));
	grad = mix(grad, tip_color, smoothstep(0.45, 1.0, h));
	vec3 col = grad * COLOR.rgb * mix(0.88, 1.16, v_gust * h);

	if (pixelated_mode) {
		col = floor(col * 16.0 + 0.5) / 16.0;
	}

	if (fog_enabled) {
		float fog_t = clamp((v_view_dist - fog_start) / max(fog_end - fog_start, 0.001), 0.0, 1.0);
		fog_t = pow(fog_t, 1.2);
		col = mix(col, fog_color, fog_t);
	}

	ALBEDO = clamp(col, 0.0, 1.0);
	ROUGHNESS = 0.88;
	METALLIC = 0.0;
}
