shader_type canvas_item;

/*
 * Full-screen green Glorp weather overlay shader.
 * Blends smoothly via `intensity` (0 = clear, 1 = full Glorp storm).
 */
uniform float intensity : hint_range(0.0, 1.0) = 0.0;
uniform sampler2D screen_texture : hint_screen_texture, filter_linear_mipmap;

void fragment() {
	vec3 src = texture(screen_texture, SCREEN_UV).rgb;
	float lum = dot(src, vec3(0.299, 0.587, 0.114));

	// Stylized alien-green monochrome shift with subtle pulsing scanlines.
	float scan = 0.96 + 0.04 * sin(SCREEN_UV.y * 420.0 + TIME * 6.0);
	vec3 glorp = vec3(lum * 0.28, lum * 1.18 + 0.06, lum * 0.34) * scan;

	// Subtle phosphor edge vignette.
	vec2 centered = SCREEN_UV - vec2(0.5);
	float vig = clamp(dot(centered, centered) * 1.6, 0.0, 0.45);
	glorp = mix(glorp, vec3(0.04, 0.28, 0.06), vig);

	vec3 final_col = mix(src, glorp, intensity * 0.78);
	COLOR = vec4(final_col, intensity > 0.005 ? 1.0 : 0.0);
}
