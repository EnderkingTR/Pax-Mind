// Province map. The id map stores one province id per texel (R = low byte, G = high byte).
// Colours and per-province data come from 256x256 lookup textures indexed by id,
// so changing a map mode only means rewriting a lookup texture, never the map itself.
shader_type canvas_item;
render_mode unshaded;

uniform sampler2D id_map : filter_nearest, repeat_disable;
uniform sampler2D lut_color : filter_nearest, repeat_disable;  // rgb = fill colour
uniform sampler2D lut_info : filter_nearest, repeat_disable;   // r = owner index, g = occupier index, b = occupied share, a = flags
uniform sampler2D country_colors : filter_nearest, repeat_disable; // 256x1, by country index
uniform sampler2D border_field : filter_linear, repeat_disable; // distance to the nearest country border or coast (BorderField.cs)
uniform sampler2D terrain : filter_linear_mipmap, repeat_disable; // relief, lakes, rivers, river size (tools/mapgen/terrain.py)
uniform float relief = 0.0;          // strength of the relief; 0 = a map without terrain
uniform float light = 0.0;           // strength of the lamp over the map; 0 = evenly lit paper
uniform vec4 deep_color : source_color = vec4(0.4, 0.48, 0.5, 1.0);
uniform vec4 river_color : source_color = vec4(0.4, 0.5, 0.55, 1.0);
uniform vec2 map_size;
uniform vec4 sea_color : source_color = vec4(0.79, 0.84, 0.85, 1.0);
uniform vec4 ink_color : source_color = vec4(0.23, 0.22, 0.20, 1.0);
uniform vec4 coast_color : source_color = vec4(0.54, 0.56, 0.56, 1.0);
uniform vec4 land_paper : source_color = vec4(0.95, 0.93, 0.88, 1.0);
uniform vec4 player_border : source_color = vec4(0.0); // a thin even line inside the player's borders; alpha = strength
uniform int player_owner = -1;       // country index + 1, as in lut_info
uniform bool bands = false;          // colour only along the borders, paper inside
uniform bool smooth_borders = false; // shores and borders as even curves instead of texel edges
uniform int sea_lines = 0;           // 0 none, 1 along the coast, 2 ruled
uniform float country_width = 1.0;   // screen pixels
uniform float province_strength = 0.28;
uniform float grain = 0.0;
uniform int selected_id = 0;
uniform int hover_id = 0;
uniform sampler2D sea_map : filter_nearest, repeat_disable; // sea zones, numbered from 1; 0 = land or ice
uniform float sea_zones = 0.0;       // strength of the lines between sea zones
uniform int hover_sea = 0;
uniform float detail = 1.0;          // the widths below were drawn for a map this many times larger

int id_at(vec2 px) {
	ivec2 size = textureSize(id_map, 0);
	ivec2 p = clamp(ivec2(floor(px * vec2(size) / map_size)), ivec2(0), size - ivec2(1));
	vec4 c = texelFetch(id_map, p, 0);
	return int(round(c.r * 255.0)) + int(round(c.g * 255.0)) * 256;
}

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453);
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

// What lies at a point and how far the lines around it are, in screen pixels. The ids nearby vote with
// a smooth weight, so a border is where two votes are equal: an even curve through the texel steps. The
// distance to it is the lead of the winner over its slope, so lines have one width everywhere.
void survey(vec2 px, float step_px, out int id, out float to_country, out float to_province) {
	float texel = map_size.x / float(textureSize(id_map, 0).x);
	float h = max(texel, step_px); // map pixels between votes
	vec2 q = px / h;
	vec2 base = floor(q);
	const int MAX = 7;
	int ids[MAX];
	int owners[MAX];
	vec3 votes[MAX]; // x = votes, yz = their slope
	int n = 0;
	vec3 land = vec3(0.0);
	float all_votes = 0.0;
	for (int j = 0; j < 25; j++) {
		vec2 cell = base + vec2(float(j % 5) - 2.0, float(j / 5) - 2.0) + 0.5;
		vec2 d = (q - cell) / 2.5;
		vec2 f = max(vec2(0.0), 1.0 - d * d);
		vec3 v = vec3(f.x * f.x * f.y * f.y, -1.6 * d.x * f.x * f.y * f.y, -1.6 * d.y * f.y * f.x * f.x);
		all_votes += v.x;
		int found = id_at(cell * h);
		if (found == 0) {
			continue;
		}
		land += v;
		int k = 0;
		while (k < n && ids[k] != found) {
			k++;
		}
		if (k == n) {
			if (n == MAX) {
				continue;
			}
			ids[n] = found;
			owners[n] = owner_of(found);
			votes[n] = vec3(0.0);
			n++;
		}
		votes[k] += v;
	}
	float scale = h / step_px;
	const float FAR = 1000.0;
	// a little under half: narrow land and small islands stay
	float lead = land.x - 0.42 * all_votes;
	to_country = abs(lead) / max(length(land.yz), 1e-4) * scale;
	to_province = FAR;
	id = 0;
	if (lead <= 0.0 || n == 0) {
		return;
	}
	int best = 0;
	vec3 best_sum = vec3(0.0);
	for (int k = 0; k < n; k++) {
		vec3 sum = vec3(0.0);
		for (int m = 0; m < n; m++) {
			sum += owners[m] == owners[k] ? votes[m] : vec3(0.0);
		}
		if (sum.x > best_sum.x) {
			best_sum = sum;
			best = k;
		}
	}
	int owner = owners[best];
	for (int k = 0; k < n; k++) {
		if (owners[k] == owner) {
			if (votes[k].x > votes[best].x) {
				best = k;
			}
		} else {
			vec3 sum = vec3(0.0);
			for (int m = 0; m < n; m++) {
				sum += owners[m] == owners[k] ? votes[m] : vec3(0.0);
			}
			vec3 gap = best_sum - sum;
			to_country = min(to_country, gap.x / max(length(gap.yz), 1e-4) * scale);
		}
	}
	for (int k = 0; k < n; k++) {
		if (k != best && owners[k] == owner) {
			vec3 gap = votes[best] - votes[k];
			to_province = min(to_province, gap.x / max(length(gap.yz), 1e-4) * scale);
		}
	}
	id = ids[best];
}

// The sea zone at a point and how far its edge is, in screen pixels; the same vote as survey, on a coarser map.
void survey_sea(vec2 px, float step_px, out int id, out float to_edge) {
	ivec2 size = textureSize(sea_map, 0);
	float h = max(map_size.x / float(size.x), step_px);
	vec2 q = px / h;
	vec2 base = floor(q);
	int ids[4];
	vec3 votes[4];
	int n = 0;
	for (int j = 0; j < 25; j++) {
		vec2 cell = base + vec2(float(j % 5) - 2.0, float(j / 5) - 2.0) + 0.5;
		vec4 c = texelFetch(sea_map, clamp(ivec2(floor(cell * h * vec2(size) / map_size)), ivec2(0), size - ivec2(1)), 0);
		int found = int(round(c.r * 255.0)) + int(round(c.g * 255.0)) * 256;
		if (found == 0) {
			continue;
		}
		vec2 d = (q - cell) / 2.5;
		vec2 f = max(vec2(0.0), 1.0 - d * d);
		int k = 0;
		while (k < n && ids[k] != found) {
			k++;
		}
		if (k == n) {
			if (n == 4) {
				continue;
			}
			ids[n] = found;
			votes[n] = vec3(0.0);
			n++;
		}
		votes[k] += vec3(f.x * f.x * f.y * f.y, -1.6 * d.x * f.x * f.y * f.y, -1.6 * d.y * f.y * f.x * f.x);
	}
	id = 0;
	to_edge = 1000.0;
	if (n == 0) {
		return;
	}
	int best = 0;
	for (int k = 1; k < n; k++) {
		if (votes[k].x > votes[best].x) {
			best = k;
		}
	}
	for (int k = 0; k < n; k++) {
		if (k != best) {
			vec3 gap = votes[best] - votes[k];
			to_edge = min(to_edge, gap.x / max(length(gap.yz), 1e-4) * h / step_px);
		}
	}
	id = ids[best];
}

float line(float away, float half_width) {
	return 1.0 - smoothstep(half_width - 0.5, half_width + 0.5, away);
}

// A slope in the light: the lit side warm and paler, the other keeps its colour and turns dark and cool.
vec3 shaded(vec3 col, float slope, float strength) {
	if (slope < 0.0) {
		return col * mix(vec3(1.0), vec3(0.30, 0.33, 0.40), min(-slope * strength, 1.0));
	}
	return mix(col, min(col * 1.25 + vec3(0.16, 0.14, 0.08), vec3(1.0)), min(slope * strength, 1.0));
}

// How near a point of the screen is to the lamp, 1 = under it. The lamp stands still while the map moves.
float lamp(vec2 screen) {
	vec2 d = (screen - vec2(0.46, 0.42)) * vec2(1.0, 0.9);
	return 1.0 - smoothstep(0.12, 0.74, length(d));
}

vec3 lit(vec3 col, float near) {
	vec3 dark = col * vec3(0.52, 0.56, 0.60);
	vec3 full = col * vec3(1.07, 1.045, 0.985);
	return mix(col, mix(dark, full, near), light);
}

void fragment() {
	vec2 px = UV * map_size;
	// map texels per screen pixel: borders stay one screen pixel wide at any zoom
	vec2 step_px = max(fwidth(px), vec2(1e-4));
	int id;
	float to_country, to_province; // screen pixels
	float country_line = 0.0, province_line = 0.0, coast_line = 0.0;
	if (smooth_borders) {
		survey(px, step_px.x, id, to_country, to_province);
		country_line = line(to_country, 0.75 * country_width);
		coast_line = country_line;
		province_line = line(to_province, 0.6);
	} else {
		id = id_at(px);
		int around[4] = { id_at(px + vec2(step_px.x, 0.0)), id_at(px + vec2(0.0, step_px.y)), id_at(px - vec2(step_px.x, 0.0)), id_at(px - vec2(0.0, step_px.y)) };
		int here = owner_of(id);
		for (int k = 0; k < 4; k++) {
			province_line = max(province_line, around[k] != id ? 1.0 : 0.0);
			country_line = max(country_line, owner_of(around[k]) != here ? 1.0 : 0.0);
		}
		coast_line = province_line;
	}
	float dist = texture(border_field, UV).r * 255.0 / 4.0 * 2.0 * detail; // pixels of the map the widths were drawn for
	float near = step_px.x * detail; // the same pixels in one of the screen
	float tooth = (hash(floor(FRAGCOORD.xy)) - 0.5) * grain;

	if (id == 0) {
		vec3 sea = sea_color.rgb;
		if (sea_lines == 1) {
			// lines that follow the coast and fade out to sea, as engravers drew them
			float spread = clamp(near * 1.1, 0.4, 1.0); // closer together as the map comes near
			for (int k = 0; k < 4; k++) {
				float at = (5.0 + 6.5 * float(k) + 0.8 * float(k * k)) * spread;
				float line = 1.0 - smoothstep(0.35, 1.0, abs(dist - at) / max(near, 0.35));
				sea = mix(sea, coast_color.rgb, line * (0.42 - 0.09 * float(k)) * clamp(1.6 - near * 0.35, 0.0, 1.0));
			}
			sea = mix(sea, vec3(1.0), 0.28 * (1.0 - smoothstep(0.0, 34.0 * spread, dist)));
		} else if (sea_lines == 2) {
			if (relief <= 0.0) {
				sea = mix(sea, ink_color.rgb, step(fract(FRAGCOORD.y / 5.0), 0.2) * 0.10);
			}
		}
		if (relief > 0.0) {
			vec4 floor_ = texture(terrain, UV);
			float depth = clamp(floor_.g * 2.55, 0.0, 1.0);
			sea = mix(sea, deep_color.rgb, depth);
			sea = shaded(sea, floor_.r * 2.0 - 1.004, relief * 0.75);
			sea = mix(sea, land_paper.rgb, 0.14 * (1.0 - smoothstep(0.0, 16.0, dist))); // shallows
			if (light > 0.0) {
				// the land stands above the water: its shadow falls away from the light
				sea *= 1.0 - 0.5 * clamp((floor_.a * 255.0 - 77.0) / 178.0, 0.0, 1.0) * light;
				// and the water takes a sheen under the lamp
				float under = lamp(SCREEN_UV);
				sea += vec3(0.035, 0.04, 0.04) * under * under * light;
			}
		}
		if (sea_zones > 0.0) {
			int zone;
			float to_edge;
			survey_sea(px, step_px.x, zone, to_edge);
			if (zone != 0 && zone == hover_sea) {
				sea = mix(sea, vec3(1.0), 0.05 + 0.07 * sea_zones);
			}
			sea = mix(sea, ink_color.rgb, 0.6 * sea_zones * line(to_edge, 0.6) * (1.0 - coast_line));
		}
		sea = mix(sea, coast_color.rgb, 0.8 * coast_line);
		COLOR = vec4(lit(sea, lamp(SCREEN_UV)) + tooth, 1.0);
	} else {
		vec4 info = texelFetch(lut_info, lut(id), 0);
		int owner = int(round(info.r * 255.0));
		vec3 col = texelFetch(lut_color, lut(id), 0).rgb;
		if (bands) {
			float width = clamp(9.0 * near, 4.5, 14.0);
			float edge = 1.0 - smoothstep(width * 0.55, width * 1.5, dist);
			// ink on paper: the colour multiplies, it does not cover
			col = land_paper.rgb * mix(vec3(1.0), col, 0.26 + 0.62 * edge);
		}

		vec4 ground = vec4(0.5, 0.0, 1.0, 0.0);
		if (relief > 0.0) {
			ground = texture(terrain, UV);
			// a country's ink runs together at its edge
			float edge = 1.0 - smoothstep(1.0, clamp(16.0 * near, 7.0, 26.0), dist);
			if (!bands) {
				vec3 rich = mix(vec3(dot(col, vec3(0.3, 0.59, 0.11))), col, 1.35) * 0.74;
				col = mix(mix(col, land_paper.rgb, 0.16 * light), rich, 0.8 * edge * edge);
			}
			col = shaded(col, ground.r * 2.0 - 1.004, relief);
			// rivers: a screen line that thickens as the map comes near, small ones only then
			float away = ground.b * 255.0 / 16.0 / step_px.x;
			float wide = (0.45 + 0.95 * ground.a) * clamp(pow(1.0 / near, 0.45), 0.7, 2.4);
			wide = max(wide, 0.5 / step_px.x); // finer than the stored distances can carry, a line would break up
			float seen = smoothstep(0.0, 0.25, ground.a + 0.12 - 0.20 * near);
			col = mix(col, river_color.rgb, (1.0 - smoothstep(wide - 0.5, wide + 0.6, away)) * seen * 0.9);
		}

		// occupation: diagonal hatching in the occupier's colour, stronger for larger shares
		float share = info.b;
		if (share > 0.001) {
			int occ = int(round(info.g * 255.0));
			vec3 occ_col = texelFetch(country_colors, ivec2(occ, 0), 0).rgb * 0.7;
			float stripe = step(0.5, fract((px.x + px.y) / (9.0 * step_px.x)));
			col = mix(col, occ_col, stripe * (0.30 + 0.55 * share));
		}

		if (id == hover_id) {
			col = bands ? mix(col, ink_color.rgb, 0.07) : mix(col, vec3(1.0), 0.18);
		}
		if (id == selected_id) {
			col = bands ? mix(col, ink_color.rgb, 0.18) : mix(col, vec3(1.0), relief > 0.0 ? 0.25 : 0.35);
		}

		float water = 0.0;
		if (relief > 0.0) {
			float shore = (ground.g * 255.0 - 128.0) / 24.0 / step_px.x; // screen pixels, above 0 = water
			water = smoothstep(-0.5, 0.5, shore);
			col = mix(col, sea_color.rgb, water);
			col = mix(col, coast_color.rgb, 0.55 * (1.0 - smoothstep(0.5, 1.3, abs(shore))));
		}

		if (owner == player_owner) {
			float outline = 0.75 * country_width; // the dark line comes first, this one lies along its inner side
			col = mix(col, player_border.rgb, player_border.a * line(abs(to_country - outline - 0.8), 0.6));
		}
		col = mix(col, ink_color.rgb, province_strength * (1.0 - 0.75 * water) * province_line * (1.0 - country_line));
		col = mix(col, ink_color.rgb, 0.85 * country_line);
		COLOR = vec4(lit(col, lamp(SCREEN_UV)) + tooth, 1.0);
	}
}
