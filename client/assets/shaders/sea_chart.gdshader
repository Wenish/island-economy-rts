// Turns the flat drawing of SeaChart (ink and washes on white) into an old hand-drawn chart: the lines tremble, ink and
// colour sit unevenly, and the paper below is yellowed, stained and was folded.
shader_type canvas_item;

uniform vec2 size = vec2(1920.0, 1080.0); // of this control
uniform float zoom = 1.0;                 // pixels per unit of the 1920 x 1080 drawing

float hash(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * 0.1031);
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}

float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}

float fbm(vec2 p) {
	float sum = 0.0;
	float part = 0.5;
	for (int i = 0; i < 4; i++) {
		sum += part * noise(p);
		p = p * 2.03 + 17.0;
		part *= 0.5;
	}
	return sum / 0.9375;
}

// Brown age spots: at most one of its own size in each cell.
float spots(vec2 p, float cell, float share) {
	vec2 i = floor(p / cell);
	vec2 r = vec2(hash(i + 7.0), hash(i + 31.0));
	float radius = cell * (0.05 + 0.13 * hash(i + 53.0));
	float d = length(p - (i + 0.25 + 0.5 * r) * cell) + (noise(p * 0.3) - 0.5) * 3.0;
	return step(hash(i + 97.0), share) * smoothstep(radius, radius * 0.35, d);
}

// Darker line with a lighter ridge beside it.
float crease(float d, float along) {
	d += (noise(vec2(along * 0.02, 3.0)) - 0.5) * 5.0;
	float worn = 0.45 + 0.55 * noise(vec2(along * 0.035, 9.0));
	return (exp(-d * d / 3.0) * 0.16 - exp(-(d - 4.0) * (d - 4.0) / 10.0) * 0.07 + exp(-abs(d) / 26.0) * 0.05) * worn;
}

void fragment() {
	vec2 px = UV * size;
	vec2 p = (px - size * 0.5) / zoom + vec2(960.0, 540.0);

	vec2 hand = (vec2(fbm(p * 0.017), fbm(p * 0.017 + 71.0)) - 0.5) * 9.0;
	hand += (vec2(noise(p * 0.13), noise(p * 0.13 + 37.0)) - 0.5) * 1.9;
	vec3 ink = texture(TEXTURE, UV + hand * zoom / size).rgb;
	ink = pow(ink, vec3(0.62 + 0.85 * fbm(p * 0.011 + 5.0)));        // washes dried in pools
	float dry = smoothstep(0.52, 0.80, fbm(p * 0.33));
	ink = mix(ink, vec3(1.0), dry * 0.34);                            // the pen ran dry here and there

	float cloud = fbm(p * 0.0042 + 11.0);
	float fibre = noise(vec2(p.x * 0.05, p.y * 0.9)) * 0.5 + noise(vec2(p.x * 0.8, p.y * 0.06) + 40.0) * 0.5;
	vec3 paper = mix(vec3(0.83, 0.70, 0.49), vec3(0.95, 0.86, 0.67), smoothstep(0.20, 0.72, cloud));
	paper *= 0.965 + 0.07 * fibre;
	paper *= 1.0 - vec3(0.10, 0.15, 0.20) * (spots(p, 46.0, 0.16) + spots(p + 300.0, 118.0, 0.14));
	float ring = abs(length((p - vec2(842.0, 858.0)) * vec2(1.0, 1.05)) - 74.0 + 5.0 * (noise(p * 0.03) - 0.5));
	paper *= 1.0 - 0.15 * exp(-ring * ring / 7.0) * smoothstep(0.25, 0.6, noise(p * 0.02 + 8.0)); // a mug stood here
	paper *= 1.0 - crease(p.x - 640.0, p.y) - crease(p.x - 1280.0, p.y + 500.0) - crease(p.y - 548.0, p.x);

	vec2 edge = min(px, size - px) / zoom;
	float rim = min(edge.x, edge.y) + (fbm(p * 0.02 + 3.0) - 0.5) * 60.0;
	paper *= mix(vec3(0.50, 0.36, 0.22), vec3(1.0), smoothstep(-22.0, 74.0, rim));
	paper *= mix(vec3(0.86, 0.78, 0.68), vec3(1.0), smoothstep(30.0, 330.0, rim));

	COLOR = vec4(paper * ink, COLOR.a);
}
