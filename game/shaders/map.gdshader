// Province map. The id map stores one province id per texel (R = low byte, G = high byte).
// Colours and per-province data come from 256x256 lookup textures indexed by id,
// so changing a map mode only means rewriting a lookup texture, never the map itself.
shader_type canvas_item;
render_mode unshaded;

uniform sampler2D id_map : filter_nearest, repeat_disable;
uniform sampler2D lut_color : filter_nearest, repeat_disable;  // rgb = fill colour
uniform sampler2D lut_info : filter_nearest, repeat_disable;   // r = owner index, g = occupier index, b = occupied share, a = flags
uniform sampler2D country_colors : filter_nearest, repeat_disable; // 256x1, by country index
uniform vec2 map_size;
uniform vec4 sea_color : source_color = vec4(0.79, 0.84, 0.85, 1.0);
uniform vec4 ink_color : source_color = vec4(0.23, 0.22, 0.20, 1.0);
uniform int selected_id = 0;
uniform int hover_id = 0;

int id_at(vec2 px) {
	ivec2 p = clamp(ivec2(floor(px)), ivec2(0), ivec2(map_size) - ivec2(1));
	vec4 c = texelFetch(id_map, p, 0);
	return int(round(c.r * 255.0)) + int(round(c.g * 255.0)) * 256;
}

ivec2 lut(int id) {
	return ivec2(id % 256, id / 256);
}

int owner_of(int id) {
	if (id == 0) {
		return -1;
	}
	return int(round(texelFetch(lut_info, lut(id), 0).r * 255.0));
}

void fragment() {
	vec2 px = UV * map_size;
	// map texels per screen pixel: borders stay one screen pixel wide at any zoom
	vec2 step_px = max(fwidth(px), vec2(1e-4));
	int id = id_at(px);
	int idr = id_at(px + vec2(step_px.x, 0.0));
	int idd = id_at(px + vec2(0.0, step_px.y));
	int idl = id_at(px - vec2(step_px.x, 0.0));
	int idu = id_at(px - vec2(0.0, step_px.y));

	if (id == 0) {
		bool coast = idr != 0 || idd != 0 || idl != 0 || idu != 0;
		COLOR = coast ? mix(sea_color, ink_color, 0.45) : sea_color;
	} else {
		vec4 info = texelFetch(lut_info, lut(id), 0);
		int owner = int(round(info.r * 255.0));
		vec3 col = texelFetch(lut_color, lut(id), 0).rgb;

		// occupation: diagonal hatching in the occupier's colour, stronger for larger shares
		float share = info.b;
		if (share > 0.001) {
			int occ = int(round(info.g * 255.0));
			vec3 occ_col = texelFetch(country_colors, ivec2(occ, 0), 0).rgb * 0.7;
			float stripe = step(0.5, fract((px.x + px.y) / (9.0 * step_px.x)));
			col = mix(col, occ_col, stripe * (0.30 + 0.55 * share));
		}

		// protests: red dots in screen space, larger for more people in the streets
		int protest = (int(round(info.a * 255.0)) >> 1) & 3;
		if (protest > 0) {
			vec2 cell = fract(px / (11.0 * step_px)) - 0.5;
			float dot = step(length(cell), 0.10 + 0.07 * float(protest));
			col = mix(col, vec3(0.62, 0.13, 0.10), dot * 0.85);
		}

		if (id == hover_id) {
			col = mix(col, vec3(1.0), 0.18);
		}
		if (id == selected_id) {
			col = mix(col, vec3(1.0), 0.35);
		}

		bool province_border = idr != id || idd != id || idl != id || idu != id;
		bool country_border = owner_of(idr) != owner || owner_of(idd) != owner
			|| owner_of(idl) != owner || owner_of(idu) != owner;
		if (country_border) {
			col = mix(col, ink_color.rgb, 0.85);
		} else if (province_border) {
			col = mix(col, ink_color.rgb, 0.28);
		}
		COLOR = vec4(col, 1.0);
	}
}
