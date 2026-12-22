shader_type canvas_item;

// A photograph printed in the inks of the style: grey from the file, two inks and paper from Look.
uniform vec3 ink_dark : source_color;
uniform vec3 ink_mid : source_color;
uniform vec3 ink_light : source_color;

float hash(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }

void fragment() {
	float t = texture(TEXTURE, UV).r + (hash(floor(FRAGCOORD.xy)) - 0.5) * 0.09;
	COLOR = vec4(t < 0.5 ? mix(ink_dark, ink_mid, t * 2.0) : mix(ink_mid, ink_light, t * 2.0 - 1.0), 1.0);
}
