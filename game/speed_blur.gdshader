shader_type spatial;
render_mode unshaded, fog_disabled, depth_draw_never, depth_test_disabled, cull_disabled, shadows_disabled;

#include "city_sky.gdshaderinc"

uniform sampler2D scene_color : hint_screen_texture, repeat_disable, filter_nearest;
uniform sampler2D scene_depth : hint_depth_texture, repeat_disable, filter_nearest;
uniform float fog_end = 66.0;
uniform float strength : hint_range(0.0, 1.0) = 0.0;
uniform float vignette_strength : hint_range(0.0, 0.25) = 0.085;
uniform float pixel_height = 480.0;
uniform float color_steps = 11.0;
uniform float posterization : hint_range(0.0, 1.0) = 0.9;
uniform float dithering : hint_range(0.0, 1.0) = 0.3;
uniform vec4 mirror_regions[3];

void vertex() {
	POSITION = vec4(VERTEX.xy, 1.0, 1.0);
}

float bayer_cell(vec2 pixel) {
	vec2 parity = mod(pixel, 2.0);
	return 2.0 * mod(parity.x + parity.y, 2.0) + parity.y;
}

vec3 retro_color(vec2 screen_uv, vec2 viewport_size) {
	float height = pixel_height > 0.0 ? pixel_height : viewport_size.y;
	vec2 grid = vec2(round(height * viewport_size.x / viewport_size.y), height);
	vec2 pixel = floor(screen_uv * grid);
	vec2 overlay_uv = vec2(screen_uv.x, 1.0 - screen_uv.y);
	bool mirror = false;
	for (int i = 0; i < 3; i++) {
		vec4 region = mirror_regions[i];
		mirror = mirror || (all(greaterThanEqual(overlay_uv, region.xy)) && all(lessThanEqual(overlay_uv, region.zw)));
	}
	vec2 uv = pixel_height > 0.0 && !mirror ? (pixel + 0.5) / grid : screen_uv;
	vec3 color = textureLod(scene_color, uv, 0.0).rgb;

	vec2 ray = uv - vec2(0.5, 0.53);
	float periphery = smoothstep(0.16, 0.57, length(ray * vec2(1.0, 0.83)));
	if (!mirror && strength > 0.008 && periphery > 0.0) {
		vec2 stride = ray * (0.022 * strength * periphery);
		vec3 blur = 4.0 * color;
		for (int i = 1; i <= 3; i++) {
			float offset = float(i);
			blur += (4.0 - offset) * (textureLod(scene_color, uv - stride * offset, 0.0).rgb + textureLod(scene_color, uv + stride * offset, 0.0).rgb);
		}
		color = mix(color, blur / 16.0, periphery * strength * 0.88);
	}

	float luma = dot(color, vec3(0.299, 0.587, 0.114));
	color = mix(color, vec3(luma), 0.16);
	float dither = (4.0 * bayer_cell(pixel) + bayer_cell(floor(pixel * 0.5)) + 0.5) / 16.0 - 0.5;
	vec3 perceptual = pow(clamp(color, 0.0, 1.0), vec3(0.85));
	vec3 posterized = clamp(floor(perceptual * color_steps + 0.5 + dithering * dither) / color_steps, 0.0, 1.0);
	return mix(color, pow(posterized, vec3(1.0 / 0.85)), posterization);
}

void fragment() {
	float depth = textureLod(scene_depth, SCREEN_UV, 0.0).r;
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
	vec3 ndc = vec3(SCREEN_UV, depth) * 2.0 - 1.0;
#else
	vec3 ndc = vec3(SCREEN_UV * 2.0 - 1.0, depth);
#endif
	vec4 view = INV_PROJECTION_MATRIX * vec4(ndc, 1.0);
	float distance_to_viewer = length(view.xyz / view.w);
	float horizon = smoothstep(fog_end - 9.0, fog_end, distance_to_viewer);
	if (depth <= 0.0 || horizon >= 1.0) {
		vec3 direction = normalize(mat3(INV_VIEW_MATRIX) * view.xyz);
		ALBEDO = panorama_with_horizon_fog(direction);
	} else {
		ALBEDO = retro_color(SCREEN_UV, VIEWPORT_SIZE);
		if (horizon > 0.0) {
			vec3 direction = normalize(mat3(INV_VIEW_MATRIX) * view.xyz);
			ALBEDO = mix(ALBEDO, panorama_with_horizon_fog(direction), horizon);
		}
	}
	float edge = smoothstep(0.52, 1.34, length(SCREEN_UV * 2.0 - 1.0));
	ALBEDO *= 1.0 - vignette_strength * edge;
	ALPHA = 1.0;
}
