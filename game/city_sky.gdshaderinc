uniform sampler2D panorama : source_color, filter_nearest, repeat_disable;
uniform vec4 fog_tint : source_color = vec4(0.49, 0.52, 0.55, 1.0);

vec3 panorama_with_horizon_fog(vec3 direction) {
	vec2 panorama_uv = vec2(fract(atan(direction.x, -direction.z) / TAU), acos(clamp(direction.y, -1.0, 1.0)) / PI);
	vec3 sky_color = textureLod(panorama, panorama_uv, 0.0).rgb;
	float clear_sky = smoothstep(0.10, 0.29, direction.y);
	return mix(fog_tint.rgb, sky_color, clear_sky);
}
