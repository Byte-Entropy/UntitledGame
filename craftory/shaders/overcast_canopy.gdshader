shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, blend_mix, fog_disabled;

uniform vec4 light_color : source_color = vec4(0.62, 0.66, 0.70, 1.0);
uniform vec4 shade_color : source_color = vec4(0.40, 0.44, 0.49, 1.0);
uniform float coverage : hint_range(0.0, 1.0) = 1.0;
uniform float min_alpha : hint_range(0.0, 1.0) = 0.6;
uniform float noise_scale = 0.010;
uniform float scroll_speed = 0.006;
uniform float fade_start = 140.0;
uniform float fade_end = 270.0;

varying vec3 v_world;
varying vec2 v_local_xz;

float hash21(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float value_noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
	float a = hash21(i);
	float b = hash21(i + vec2(1.0, 0.0));
	float c = hash21(i + vec2(0.0, 1.0));
	float d = hash21(i + vec2(1.0, 1.0));
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

float fbm(vec2 p) {
	float sum = 0.0;
	float amp = 0.5;
	mat2 rot = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8));
	for (int i = 0; i < 4; i++) {
		sum += value_noise(p) * amp;
		p = rot * p * 2.02 + vec2(17.1, 9.7);
		amp *= 0.5;
	}
	return sum;
}

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_local_xz = VERTEX.xz;
}

void fragment() {
	vec2 p = v_world.xz * noise_scale + vec2(TIME * scroll_speed, TIME * scroll_speed * 0.6);
	float n = fbm(p);
	float puff = smoothstep(0.28, 0.72, n);
	ALBEDO = mix(shade_color.rgb, light_color.rgb, puff);
	float edge = 1.0 - smoothstep(fade_start, fade_end, length(v_local_xz));
	ALPHA = clamp(coverage * edge * mix(min_alpha, 1.0, puff), 0.0, 1.0);
}
