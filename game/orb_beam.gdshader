shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled;

uniform vec4 beam_color : source_color = vec4(0.39, 0.25, 1.0, 0.34);
uniform float strength : hint_range(0.0, 1.0) = 1.0;
varying float beam_height;

void vertex() {
	beam_height = VERTEX.y;
}

void fragment() {
	float height = beam_height + 0.5;
	float bands = pow(0.5 + 0.5 * sin(height * 42.0 - TIME * 11.0), 5.0);
	float falloff = smoothstep(0.0, 0.12, height);
	ALBEDO = beam_color.rgb;
	ALPHA = beam_color.a * strength * (0.36 + 0.54 * bands + 0.40 * height) * falloff;
}
