shader_type spatial;
render_mode cull_front, unshaded, fog_disabled;

uniform vec4 outline_color : source_color = vec4(0.07, 0.08, 0.09, 1.0);
uniform float outline_width = 0.022;
uniform float max_distance = 55.0;

void vertex() {
	vec4 view_pos = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	float dist = max(0.0, -view_pos.z);
	float scale = clamp(1.0 - (dist / max_distance), 0.15, 1.0);
	VERTEX += NORMAL * (outline_width * scale);
}

void fragment() {
	ALBEDO = outline_color.rgb;
}
