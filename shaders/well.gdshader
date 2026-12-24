shader_type spatial;
// Inside wall of the opening: lighter at the lip, darkening with depth.
render_mode unshaded, cull_front, shadows_disabled;
uniform vec3 color : source_color;
varying float depth;

void vertex() {
	depth = 0.5 - VERTEX.y; // unit-height cylinder: 0 at the lip, 1 at the bottom
}

void fragment() {
	ALBEDO = color * mix(1.9, 0.75, smoothstep(0.0, 0.8, depth));
}
