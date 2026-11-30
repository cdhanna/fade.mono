#if OPENGL
	#define SV_POSITION POSITION
	#define VS_SHADERMODEL vs_3_0
	#define PS_SHADERMODEL ps_3_0
#else
	#define VS_SHADERMODEL vs_4_0_level_9_1
	#define PS_SHADERMODEL ps_4_0_level_9_1
#endif

// THE REAL JELLIES of the party (LANTERN_ART 2, see THE SEA PARTY in fish_headers_party). Chris, 2026-11-26: "maybe we
// can try going back to some procedural generated jelly fish, but with a more realistic feel", and then "I want to see
// more variation, and more detail". drawn from nothing but its kind and its seed, the way one looks in a tank:
//   ITS BELL IS A GLASS DOME: nearly clear in the middle and bright at its edge, where you look through more of it,
//   with the inside of the bell a second fainter dome within it, a lit margin, and a soft shine on its top.
//   WHAT IS INSIDE IT, seen through it, is drawn as if on a real dome that turns slowly, so it slides round, the far
//   side's fainter than the near side's.
//   IT SWIMS: on its own rhythm (the swim's phase comes from the game), the bell squeezes fast, the rim pulling in and
//   the dome going tall, and then slowly opens out flat and wide. the squeeze runs down from the top to the rim. what
//   hangs under it lags behind, later the further down: it streams in and down while it pushes, and spreads and drifts
//   while it coasts, each strand with a sway of its own on a slowly turning current.
// ITS KINDS (LANTERN_KIND, see ITS KINDS in fish_headers_party):
//   0 A MOON JELLY: a wide saucer, the four milky loops of its gonads, sixteen canals, a short fringe, short arms.
//   1 A SEA NETTLE: a tall bell with pale stripes, eight long tentacles and four long, frilled, ribbon arms. amber.
//   2 A CRYSTAL JELLY: a flat glassy lens, many fine canals, a ring of glowing dots, a fringe of long hairs, no arms.
//   3 A COMB JELLY: no bell, an egg, with eight rows of combs that shimmer in rainbow colors as they beat.
//   4 A COMPASS JELLY: brown V-shaped stripes round its bell, middling tentacles and arms.
//   5 A LION'S MANE: a heavy bell with eight lobes, a thick curtain of hair hanging long under it, and frilled arms.
// it is of the sea's colors: the game gives it a color of the water, and this mixes in a little of its kind's color.
// the sprite is SPREAD W wide and ASPECT W tall, hung from the middle of its bell, a fifth of the way down.

Texture2D SpriteTexture;
float4x4 MatrixTransform;
float Time; // in seconds. the game sets it on every frame.

sampler2D SpriteTextureSampler = sampler_state
{
	Texture = <SpriteTexture>;
};

struct VertexShaderOutput
{
	float4 Position : SV_POSITION;
	float4 Color : COLOR0;
	float2 TextureCoordinates : TEXCOORD0;

	// x is how wide the jelly is drawn, in pixels of the screen (the sprite is SPREAD times that, for room for its
	// tentacles to swing out), plus how far its tentacles trail, from -1 to 1 as 0 to .99. y is how far the tentacles
	// hang turned from the bell, in hundredths of a radian plus 320, plus how far through its swim it is, as 0 to .99. z is its kind, plus how much it is lit up, from 0 to .99. w is how rainbow it is, in hundredths,
	// plus its seed, from 0 to .99.
	float4 Custom : TEXCOORD1;
};

VertexShaderOutput SpriteVertexShader(	float4 position	: POSITION0,
								float4 color	: COLOR0,
								float2 texCoord	: TEXCOORD0,
								float4 custom   : TEXCOORD1)
{
	VertexShaderOutput output;
	output.Position = mul(position, MatrixTransform);
	output.Color = color;
	output.TextureCoordinates = texCoord;
	output.Custom = custom;
	return output;
}

#define ASPECT 2.4
#define SPREAD 1.6
#define TOPAT 0.2
#define FRINGE 16
#define ARMS 4

float h(float n)
{
	return frac(sin(n) * 43758.5453);
}

float noise1(float x)
{
	float i = floor(x);
	float f = frac(x);
	f = f * f * (3.0 - 2.0 * f);
	return lerp(h(i), h(i + 1.0), f);
}

float h2d(float2 p)
{
	return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
}

float noise2(float2 p)
{
	float2 i = floor(p);
	float2 f = frac(p);
	f = f * f * (3.0 - 2.0 * f);
	return lerp(lerp(h2d(i), h2d(i + float2(1.0, 0.0)), f.x), lerp(h2d(i + float2(0.0, 1.0)), h2d(i + float2(1.0, 1.0)), f.x), f.y);
}

// little round warts scattered over a surface, one in a cell or none: keep is how many of the cells have one
float speckle(float2 p, float seed, float keep)
{
	float2 i = floor(p);
	float2 f = frac(p) - 0.5;
	float2 o = (float2(h2d(i + 3.1 + seed), h2d(i + 7.7 + seed)) - 0.5) * 0.5;
	return step(1.0 - keep, h2d(i + seed * 17.0)) * exp(-dot(f - o, f - o) / 0.03);
}

// the current, sideways, at a time: it slowly turns this way and that
float current(float t, float seed)
{
	return 0.6 * sin(t * 0.31 + seed * 6.0) + 0.35 * sin(t * 0.53 + seed * 2.0 + 1.3) + 0.2 * sin(t * 1.1 + seed * 4.0);
}

// how squeezed the bell is, from 0 (open) to 1, at a point of its swim: fast in, and slowly out. the same as
// lanternPulse in fish_routines_party.
float squeezeAt(float phase)
{
	phase = frac(phase);
	float inPart = 0.28;
	float s = sin(saturate(phase / inPart) * 1.5708);
	float relax = 1.0 - smoothstep(inPart, 1.0, phase);
	return phase < inPart ? s : relax * relax;
}

// a thin line, by how far off it a place is, and how wide it is
float strandOf(float d, float wide)
{
	return exp(-(d * d) / (wide * wide));
}

// how far apart two angles are, round the circle
float angleOff(float a, float b)
{
	return abs(frac((a - b) / 6.2832 + 0.5) - 0.5) * 6.2832;
}

float3 rainbow(float x)
{
	return 0.55 + 0.45 * cos(6.2832 * (x + float3(0.0, 0.33, 0.67)));
}

float4 MainPS(VertexShaderOutput input) : COLOR
{
	float wPx = max(floor(input.Custom.x), 4.0);
	float trail = (frac(input.Custom.x) * 1.0102) * 2.0 - 1.0;
	float phase = saturate(frac(input.Custom.y) * 1.0102);
	float bend = floor(input.Custom.y + 0.001) / 100.0 - 3.2;
	float kind = floor(input.Custom.z + 0.001);
	float shine = saturate(frac(input.Custom.z) * 1.0102);
	float seed = frac(input.Custom.w);
	float rb = saturate(floor(input.Custom.w + 0.001) / 99.0);
	float t = Time + seed * 40.0;

	// in widths of the sprite, from the middle of the bell
	float2 p = float2((input.TextureCoordinates.x - 0.5) * SPREAD, (input.TextureCoordinates.y - TOPAT) * ASPECT);
	// how much of a width one pixel of the screen is, and the softness: a small one, far off, is out of focus
	float aa = 1.0 / wPx;
	float soft = aa * (1.2 + 40.0 / wPx);

	float h1 = h(seed * 91.3);
	float h2 = h(seed * 47.9 + 1.7);
	float h3 = h(seed * 13.7 + 4.1);
	float h4 = h(seed * 71.1 + 2.9);

	// ITS KIND: the shape of its bell, what is in it, and what hangs from it
	bool isMoon = kind < 0.5;
	bool isNettle = kind > 0.5 && kind < 1.5;
	bool isCrystal = kind > 1.5 && kind < 2.5;
	bool isComb = kind > 2.5 && kind < 3.5;
	bool isCompass = kind > 3.5 && kind < 4.5;
	bool isLion = kind > 4.5;
	float tall = 0.58;          // how tall its bell is, of how wide
	float give = 1.0;           // how much its bell squeezes
	float canalN = 0.0;         // how many canals, a half of them
	float fringeOf = 16.0;      // how many tentacles in its fringe
	float fringeLong = 0.8;     // and how long, in bell widths
	float fringeThick = 0.004;
	float armLongOf = 1.1;      // how long its arms are, in bell widths, 0 for none
	float armWide = 0.06;
	float3 own = float3(0.85, 0.92, 1.0);
	if (isNettle) { tall = 0.82; give = 0.8; fringeOf = 8.0; fringeLong = 4.5; fringeThick = 0.007; armLongOf = 4.0; armWide = 0.1; own = float3(1.0, 0.68, 0.38); }
	if (isCrystal) { tall = 0.36; give = 0.9; canalN = 20.0; fringeOf = 16.0; fringeLong = 3.2; fringeThick = 0.003; armLongOf = 0.0; own = float3(0.72, 1.0, 0.9); }
	if (isCompass) { tall = 0.62; fringeOf = 12.0; fringeLong = 2.4; fringeThick = 0.005; armLongOf = 2.2; armWide = 0.07; own = float3(0.95, 0.74, 0.55); }
	if (isLion) { tall = 0.55; give = 0.7; fringeOf = 16.0; fringeLong = 4.0; fringeThick = 0.005; armLongOf = 2.6; armWide = 0.11; own = float3(1.0, 0.58, 0.42); }
	if (isMoon) { canalN = 8.0; }

	// it turns slowly about its middle, so what is inside it slides round
	float turn = seed * 6.28 + t * (0.08 + 0.08 * h3) * (h4 < 0.5 ? -1.0 : 1.0);

	// THE BELL
	float R = 0.27 + 0.04 * h1;
	float sTop = squeezeAt(phase) * give;
	float sRim = squeezeAt(phase - 0.06) * give;
	float ry = R * (tall + 0.12 * h2 + 0.3 * sTop);
	float cut = ry * (0.08 + 0.5 * sRim);
	if (isComb)
	{
		// an egg, closed, that only breathes a little
		R = 0.17 + 0.03 * h1;
		ry = R * (1.7 + 0.1 * sin(t * 0.8));
		cut = ry;
		fringeOf = 0.0;
		armLongOf = 0.0;
	}
	float down = saturate((p.y + ry) / (ry + cut));
	float sHere = lerp(sTop, sRim, down);
	float rx = R * (1.0 - 0.24 * sHere * (0.3 + 0.7 * down));
	// it wobbles a little all the time, like jelly
	rx *= 1.0 + 0.02 * sin(t * 1.3 + p.y * 18.0);
	float2 q = float2(p.x / rx, p.y / ry);
	// a lion's mane's bell is in eight lobes
	if (isLion)
	{
		q.x *= 1.0 + 0.06 * abs(sin(atan2(q.y, q.x) * 4.0 + turn));
	}
	float r = length(q);
	// the margin, with a soft scallop
	float rim = cut + ry * 0.03 * abs(sin(p.x / rx * 7.0 + turn));
	float dE = (r - 1.0) * min(rx, ry);
	float dC = p.y - rim;
	float bell = 1.0 - smoothstep(-soft, soft, max(dE, dC));

	// a glass dome: looked at through more of it at its edge
	float edge = pow(saturate(r), 7.0);
	float shell = bell * (0.05 + 0.55 * edge);
	// and a soft shine on its top, from the light above
	float gleam = strandOf(length((q - float2(-0.3, -0.62)) / float2(0.32, 0.16)), 1.0) * bell * 0.3;
	// the inside of the bell, a fainter dome within it
	float2 qi = float2(p.x / (rx * 0.84), (p.y - ry * 0.12) / (ry * 0.78));
	float inner = strandOf(length(qi) - 1.0, soft * 2.5 / R + 0.03) * step(p.y, rim) * bell * 0.35;
	if (isComb) { inner = 0.0; }
	// the margin is lit
	float margin = strandOf(dC, soft * 1.5 + 0.004) * step(r, 1.04) * 0.7;
	if (isComb) { margin = 0.0; }

	// where on the dome this is, round it (front and back) and down it
	float across = saturate(1.0 - q.y * q.y);
	float u = clamp(p.x / (rx * sqrt(max(across, 0.02))), -1.0, 1.0);
	float lon = asin(u);
	float lonBack = 3.14159 - lon;
	float marks = 0.0;
	float milky = 0.0;
	float3 markTint = own;

	// ITS FLESH (Chris, 2026-11-26: "the jellies seem too smooth, they need some more texture"), on the dome, so it
	// turns with it: mottled, thicker and thinner jelly; the rings of the muscle it swims with, round the bottom of the
	// bell; and little warts of stinging cells, more on the ones that sting
	float2 surf = float2((lon - turn) * 2.0, q.y * 3.0);
	float mottle = noise2(surf * 2.0 + seed * 13.0) * 0.6 + noise2(surf * 5.5 + seed * 7.0) * 0.4;
	float muscle = (0.5 + 0.5 * sin(q.y * 75.0 + noise2(surf * 3.0) * 2.0)) * smoothstep(0.55, 0.95, down) * step(q.y, 0.95);
	float wartKeep = 0.15;
	if (isNettle) { wartKeep = 0.4; }
	if (isCompass) { wartKeep = 0.35; }
	if (isLion) { wartKeep = 0.5; }
	if (isComb) { wartKeep = 0.0; muscle = 0.0; }
	float warts = speckle(float2((lon - turn) * 5.0, q.y * 7.0), seed, wartKeep) + 0.5 * speckle(float2((lonBack - turn) * 5.0, q.y * 7.0), seed, wartKeep);
	// the fine grain all over it
	float grain = noise2(surf * 18.0 + seed * 3.0);
	float flesh = bell * (muscle * 0.14 + warts * 0.38 * smoothstep(-1.0, -0.4, q.y) + grain * 0.08 + mottle * mottle * 0.12);
	shell *= 0.35 + 1.3 * mottle;

	// THE CANALS, thin, from the top down: sixteen on a moon jelly, many on a crystal jelly
	if (canalN > 0.0)
	{
		float canalW = 0.02 + soft * 4.0;
		float canalF = pow(abs(cos((lon - turn) * canalN)), 1.0 / canalW);
		float canalB = pow(abs(cos((lonBack - turn) * canalN)), 1.0 / canalW);
		marks = (canalF + 0.5 * canalB) * bell * saturate(q.y + 0.9) * 0.2;
	}
	// THE GONADS of a moon jelly: four milky loops round the middle, like horseshoes
	if (isMoon)
	{
		for (int g = 0; g < 4; g++)
		{
			float at = turn + 0.785 + g * 1.5708;
			float yy = (q.y + 0.42) / 0.2;
			float rf = length(float2(angleOff(lon, at) / 0.42, yy));
			float rb = length(float2(angleOff(lonBack, at) / 0.42, yy));
			float ringF = strandOf(rf - 1.0, 0.35) + 0.4 * saturate(1.0 - rf);
			float ringB = strandOf(rb - 1.0, 0.35) + 0.4 * saturate(1.0 - rb);
			milky = max(milky, max(ringF, 0.5 * ringB));
		}
		milky *= bell * 0.4;
		// and the four-leaved stomach at the top
		milky = max(milky, strandOf(length(q - float2(0.0, -0.55)) - 0.12, 0.08) * bell * 0.2);
	}
	// THE STRIPES of a sea nettle: pale, broad, down from the top
	if (isNettle)
	{
		float sf = pow(abs(cos((lon - turn) * 4.0)), 6.0);
		float sb = pow(abs(cos((lonBack - turn) * 4.0)), 6.0);
		milky = (sf + 0.4 * sb) * bell * saturate(q.y + 1.0) * 0.25;
	}
	// THE V'S of a compass jelly: sixteen dark-brown V's from the top, like the points of a compass
	if (isCompass)
	{
		float vy = saturate(q.y + 1.0);
		float vOff = 0.12 * vy;
		float vf = strandOf(frac((lon - turn - vOff) * 16.0 / 6.2832) - 0.5, 0.08) + strandOf(frac((lon - turn + vOff) * 16.0 / 6.2832) - 0.5, 0.08);
		marks = saturate(vf) * bell * smoothstep(0.0, 0.4, vy) * 0.45;
		markTint = float3(0.55, 0.32, 0.2);
		milky = strandOf(length(q - float2(0.0, -0.75)), 0.12) * bell * 0.35;
	}
	// THE DOTS of a crystal jelly: a ring of glowing green round its margin
	float dots = 0.0;
	if (isCrystal)
	{
		float dl = frac((lon - turn) * 24.0 / 6.2832 + 0.5) - 0.5;
		dots = strandOf(dl, 0.12) * strandOf(dC, soft * 2.0 + 0.008) * step(r, 1.05) * (0.6 + 0.4 * sin(t * 2.0 + lon * 5.0));
	}
	// THE COMBS of a comb jelly: eight rows from its top to its bottom, of combs that beat in a wave that runs down,
	// flashing rainbow as they catch the light
	float combs = 0.0;
	float3 combColor = 0.0;
	if (isComb)
	{
		float rowW = 0.08 + soft * 2.0;
		float rows = 0.0;
		for (int c = 0; c < 4; c++)
		{
			float at = turn + c * 0.785;
			rows = max(rows, strandOf(angleOff(lon, at), rowW) + 0.5 * strandOf(angleOff(lonBack, at), rowW));
			rows = max(rows, strandOf(angleOff(lon, at + 3.14159), rowW) + 0.5 * strandOf(angleOff(lonBack, at + 3.14159), rowW));
		}
		float beat = pow(0.5 + 0.5 * sin(q.y * 14.0 - t * 7.0), 3.0);
		combs = rows * bell * saturate(1.0 - abs(q.y) * 1.05) * (0.3 + 0.7 * beat);
		combColor = rainbow(q.y * 0.6 - t * 0.5 + seed);
		// and its gut, a milky line down its middle
		milky = strandOf(p.x, 0.02 + soft) * bell * saturate(1.0 - abs(q.y) * 1.2) * 0.25;
	}

	// UNDER IT. THE TENTACLES TRAIL (Chris, 2026-11-26: "the tails should trail behind, not full rotate WITH the
	// body"): the sprite is turned with the bell, but what hangs from it is turned back, more the further down it is,
	// to hang the way it is being pulled (bend, from the game: it lags behind the bell's lean), and it is swept back
	// behind the way the jelly is going (trail), more at its ends. ph is where to look, for what hangs.
	float rimX = rx * sqrt(saturate(1.0 - (cut / ry) * (cut / ry)));
	float2 fromRim = p - float2(0.0, cut * 0.3);
	float hangDown = max(fromRim.y, 0.0);
	float bendBy = -bend * smoothstep(0.0, 0.45, hangDown);
	float2 ph = float2(cos(bendBy) * fromRim.x - sin(bendBy) * fromRim.y, sin(bendBy) * fromRim.x + cos(bendBy) * fromRim.y);
	ph.x -= trail * pow(hangDown, 1.4);
	ph += float2(0.0, cut * 0.3);
	float hang = 0.0;
	float tentLong = R * fringeLong * (0.8 + 0.4 * h2) * 2.0;
	[loop]
	for (int k = 0; k < FRINGE; k++)
	{
		if (k < fringeOf)
		{
			float kk = seed * 31.0 + k * 7.7;
			float at = turn + (k + 0.4 * h(kk)) * 6.2832 / fringeOf;
			float front = cos(at);
			float x0 = rimX * sin(at);
			float b = ph.y - cut;
			float len = tentLong * (0.6 + 0.6 * h(kk + 1.0));
			float trail = squeezeAt(phase - 0.08 - b * 0.5) * give;
			len *= 1.0 - 0.2 * trail;
			float along = saturate(b / len);
			// they stream in while it pushes and spread out as it coasts
			float spread = (0.55 * (1.0 - trail) - 0.45 * trail) * b * 1.6;
			float x = x0 * max(1.0 + spread, 0.15);
			// the current carries them, later further down, and each one sways on its own
			x += current(t - b * 2.4 - h(kk + 2.0) * 0.6, seed) * 0.08 * b;
			x += sin(b * (9.0 + 6.0 * h(kk + 3.0)) - t * (0.9 + 1.2 * h(kk + 4.0)) + h(kk + 5.0) * 6.28) * 0.025 * b;
			// the long ones coil a little
			x += sin(b * 30.0 + h(kk + 6.0) * 6.28 - t * 1.5) * 0.006 * saturate(fringeLong - 1.0) * along;
			float thick = max(soft * 0.8, fringeThick * (1.0 - along));
			// beaded with the batteries of its stinging cells
			// (in uneven clumps, not evenly spaced)
			float bead = pow(0.5 + 0.5 * sin(b * (70.0 + 30.0 * h(kk + 7.0)) + noise1(b * 25.0 + kk) * 5.0), 6.0) * smoothstep(0.3, 0.7, noise1(b * 12.0 + kk * 3.0));
			float a = strandOf(ph.x - x, thick * (1.0 + 0.8 * bead)) * step(0.0, b) * pow(1.0 - along, 1.5) * (0.8 + 0.6 * bead);
			hang = max(hang, a * (front > 0.0 ? 0.55 : 0.3));
		}
	}
	// THE MANE of a lion's mane: a thick curtain of hair, hundreds of strands, swaying together in the current
	if (isLion)
	{
		float b = ph.y - cut;
		float trail = squeezeAt(phase - 0.1 - b * 0.4) * give;
		float len = R * 9.0 * (0.8 + 0.3 * h4) * (1.0 - 0.15 * trail);
		float along = saturate(b / len);
		float sway = current(t - b * 2.0, seed) * 0.08 * b;
		float halfW = rimX * (0.95 + (0.5 * (1.0 - trail) - 0.25 * trail) * along);
		float xs = (ph.x - sway) / max(halfW, 0.01);
		float wav = xs * 34.0 + noise1(xs * 6.0 + seed * 20.0) * 4.0 + sin(b * 12.0 - t + xs * 3.0) * 0.6;
		float hairs = pow(abs(sin(wav)), 10.0) * (0.5 + 0.5 * noise1(xs * 23.0 + seed * 9.0));
		float inMane = 1.0 - smoothstep(0.9, 1.05, abs(xs));
		hang = max(hang, hairs * inMane * step(0.0, b) * pow(1.0 - along, 1.3) * 0.45);
	}
	// THE ORAL ARMS: frilly curtains from the middle, milky, slower to follow
	float arms = 0.0;
	if (armLongOf > 0.0)
	{
		float armLong = R * armLongOf * (0.8 + 0.4 * h4) * 2.0;
		[loop]
		for (int m = 0; m < ARMS; m++)
		{
			float mm = seed * 17.0 + m * 5.1;
			float at = turn + 0.3 + m * 1.5708;
			float b = ph.y - cut * 0.3;
			float trail = squeezeAt(phase - 0.12 - b * 0.4) * give;
			float len = armLong * (0.75 + 0.4 * h(mm)) * (1.0 - 0.15 * trail);
			float along = saturate(b / len);
			float x = R * 0.2 * sin(at) * (1.0 + 0.6 * (1.0 - trail) * along);
			x += current(t - b * 1.6 - m * 0.4, seed + 0.3) * 0.06 * b;
			x += sin(b * 6.0 - t * (0.6 + 0.4 * h(mm + 1.0)) + m * 2.0) * 0.025 * b;
			// ruffled: it widens and narrows as it goes down, twists, and its edges are bright
			float ruffle = 0.8 + 0.4 * sin(b * 40.0 + t * 1.5 + m * 3.0);
			float twist = abs(sin(b * 7.0 + m + t * 0.5));
			float wide = R * armWide * (1.0 - 0.7 * along) * ruffle * (0.4 + 0.6 * twist);
			float dx = abs(ph.x - x);
			float body = 1.0 - smoothstep(wide - soft, wide + soft, dx);
			float frill = strandOf(dx - wide, soft + 0.004) * (0.7 + 0.3 * sin(b * 90.0 + m));
			// fleshy, thick and thin in patches, and creased
			float fleshA = noise2(float2(dx * 90.0, b * 35.0 + m * 5.0)) * 0.7 + 0.3 * pow(abs(sin(b * 55.0 + dx * 40.0 + m)), 4.0);
			float a = (body * (0.1 + 0.3 * fleshA) + frill * 0.45) * step(0.0, b) * pow(1.0 - along, 1.2);
			arms = max(arms, a * (cos(at) > 0.0 ? 1.0 : 0.6));
		}
	}
	// seen through the bell, what hangs under it is fainter
	float through = 1.0 - 0.5 * bell;
	hang *= through;
	arms *= through;

	// a faint glow round the bell, more when it is lit up
	float glow = exp(-max(r - 1.0, 0.0) * 9.0) * (1.0 - bell) * step(p.y, rim + ry * 0.3) * (0.04 + 0.2 * shine);

	// of the sea's colors, with a little of its kind's, and pale
	float3 full = input.Color.rgb;
	float3 sea = float3(0.32, 0.6, 0.72) * (0.6 + 0.6 * dot(full, float3(0.3, 0.59, 0.11)));
	float3 tint = lerp(sea, full, 0.4 + 0.4 * shine);
	tint = lerp(tint, tint * own * 1.25, 0.6);
	float3 bright = lerp(tint, float3(0.82, 0.95, 1.0), 0.35 + 0.4 * shine);
	float3 milk = lerp(tint, float3(0.9, 0.92, 0.95), 0.4);

	float linesAll = saturate(max(margin, inner));
	float alpha = max(shell, linesAll);
	alpha = max(alpha, marks);
	alpha = max(alpha, milky);
	alpha = max(alpha, hang);
	alpha = max(alpha, arms);
	alpha = max(alpha, glow);
	alpha = max(alpha, dots);
	alpha = max(alpha, combs * 0.8);
	alpha = max(alpha, flesh);
	alpha = saturate(alpha + gleam * 0.5);
	float isC = isCompass ? 1.0 : 0.0;
	float3 color = lerp(tint * 0.85, bright, saturate(edge * bell + linesAll * 1.5 + hang * 1.2 + gleam * 2.0));
	color = lerp(color, milk, saturate((milky + arms) * 1.6));
	// the flesh: darker where it is thin, the warts and the muscle bright
	color *= 0.85 + 0.3 * mottle * bell + 0.15 * (1.0 - bell);
	color = lerp(color, bright, saturate(flesh * 3.0));
	color = lerp(color, lerp(tint, markTint * 0.8, 0.6), saturate(marks * 2.0) * isC);
	color = lerp(color, bright, saturate(marks * 2.0) * (1.0 - isC));
	color = lerp(color, float3(0.55, 1.0, 0.75), saturate(dots * 1.5));
	color = lerp(color, combColor, saturate(combs * 1.4));
	alpha *= 0.75 + 0.25 * shine;

	// GOING RAINBOW (THE COMBO JELLIES: a great streak): bands of every color flow down it, slowly, and run on down
	// its tentacles, brightest where it is brightest, and it glows a little more
	float hue = p.y * 1.6 - t * 0.35 + lon * 0.12 + seed;
	float3 bands = rainbow(hue);
	float bodyLight = saturate(alpha * 1.6);
	color = lerp(color, bands * (0.55 + 0.6 * bodyLight), rb * 0.85);
	alpha = saturate(alpha * (1.0 + 0.35 * rb) + glow * rb * 2.0);

	return float4(color, saturate(alpha) * input.Color.a);
}

technique SpriteDrawing
{
	pass P0
	{
		VertexShader = compile VS_SHADERMODEL SpriteVertexShader();
		PixelShader = compile PS_SHADERMODEL MainPS();
	}
};
