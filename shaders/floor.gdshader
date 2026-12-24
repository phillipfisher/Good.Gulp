shader_type spatial;
// Tray floor with a real opening cut out of it.
uniform vec3 color : source_color;
uniform vec2 hole_center;
uniform float hole_radius;
varying vec3 world_position;

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	if (distance(world_position.xz, hole_center) < hole_radius) {
		discard;
	}
	ALBEDO = color;
	ROUGHNESS = 0.9;
}
