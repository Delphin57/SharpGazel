shader_type spatial;
render_mode unshaded, fog_disabled;

uniform sampler2D screen_display : source_color, filter_linear, repeat_disable;
uniform bool powered_on = false;
uniform vec3 right_axis;
uniform vec3 up_axis;
uniform vec2 bounds_min;
uniform vec2 bounds_size;
varying vec2 display_uv;

void vertex() {
	vec2 plane = vec2(dot(VERTEX, right_axis), dot(VERTEX, up_axis));
	display_uv = (plane - bounds_min) / bounds_size;
	display_uv.y = 1.0 - display_uv.y;
}

void fragment() {
	ALBEDO = powered_on ? texture(screen_display, display_uv).rgb : vec3(0.012, 0.02, 0.02);
}
