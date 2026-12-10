shader_type sky;
render_mode disable_fog;

#include "city_sky.gdshaderinc"

void sky() {
	COLOR = panorama_with_horizon_fog(EYEDIR);
}
