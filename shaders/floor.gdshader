shader_type spatial;
// Tray floor with a real opening cut out of it. Large boards add colored districts and dots that show movement.
const int MAX_MATS = 16;
uniform vec3 color : source_color;
uniform vec2 hole_center;
uniform float hole_radius;
uniform int mat_count = 0;
uniform vec3 mats[MAX_MATS]; // x, z, radius
uniform vec4 mat_colors[MAX_MATS] : source_color;
uniform float dot_spacing = 0.0;
varying vec3 world_position;

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 at = world_position.xz;
	if (distance(at, hole_center) < hole_radius) {
		discard;
	}
	vec3 shade = color;
	for (int i = 0; i < mat_count; i++) {
		if (distance(at, mats[i].xy) < mats[i].z) {
			shade = mat_colors[i].rgb;
		}
	}
	if (dot_spacing > 0.0) {
		float off = length((fract(at / dot_spacing) - 0.5) * dot_spacing);
		shade *= mix(0.9, 1.0, smoothstep(0.09, 0.13, off));
	}
	ALBEDO = shade;
	ROUGHNESS = 0.9;
}
