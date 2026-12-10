shader_type spatial;
render_mode unshaded, cull_back, shadows_disabled;

uniform float power : hint_range(0.0, 1.0) = 0.0;
uniform float phase = 0.0;

varying float along;

void vertex() {
	along = VERTEX.y + 0.5;
	float flicker = 0.91 + 0.06 * sin(TIME * 30.0 + phase) + 0.03 * sin(TIME * 47.0);
	VERTEX.y = -0.5 + along * flicker * mix(0.5, 1.0, power);
	VERTEX.xz *= 1.0 + along * 0.09 * sin(along * 23.0 - TIME * 35.0 + phase);
}

void fragment() {
	float face = abs(dot(normalize(NORMAL), VIEW));
	float pulse = 0.78 + 0.22 * sin(along * 26.0 - TIME * 34.0 + phase);
	float core = (1.0 - smoothstep(0.04, 0.70, along)) * pulse;
	ALBEDO = mix(vec3(0.04, 0.25, 0.98), vec3(0.58, 0.88, 1.0), core);
	float tail = 1.0 - smoothstep(0.38, 1.0, along);
	float edge = mix(0.50, 1.0, smoothstep(0.0, 0.55, face));
	ALPHA = power * tail * edge * (0.32 + core * 0.44);
}
