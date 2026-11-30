#if OPENGL
	#define SV_POSITION POSITION
	#define VS_SHADERMODEL vs_3_0
	#define PS_SHADERMODEL ps_3_0
#else
	#define VS_SHADERMODEL vs_4_0_level_9_1
	#define PS_SHADERMODEL ps_4_0_level_9_1
#endif

// THE JELLYFISH LANTERNS of the party (see THE SEA PARTY in fish_headers_party). a glowing jellyfish, soft, not in
// pixels (Chris, 2026-11-25: "the jellies should appear soft, not pixelated"): a see-through bell with a lit rim and
// markings, two frilly arms and a few thin tentacles, and a soft glow around it. its bell squeezes on the beat, and
// it flares, brighter and whiter, when a big note of the tune lands on it.
// EVERY TENTACLE MOVES ON ITS OWN (Chris: "each jellyfish tentacle should have its own simulation, so they can sway
// independently, almost stirred by a constant water"): the water has a current that slowly turns this way and that,
// and each tentacle is carried by it a little later the further down it is, with a sway of its own on top, at its own
// speed, so no two move together.
// what it is like, its shape, markings, and how many tentacles it has and how long they are, comes from its seed.
// the sprite is W pixels wide and 2 W tall. its color is the jelly's color, and its alpha how much of it is there.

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

	// x is W, the width of the sprite in pixels of the game. y is how far the bell is squeezed, from 0 to 1. z is how
	// much it is flaring, from 0 to 1. w is its seed, from 0 to 1.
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

#define TENTACLES 7

float h(float n)
{
	return frac(sin(n) * 43758.5453);
}

// the current of the water, sideways, at a time: it slowly turns this way and that
float current(float t, float seed)
{
	return 0.16 * sin(t * 0.31 + seed * 6.0) + 0.1 * sin(t * 0.53 + seed * 2.0 + 1.3) + 0.05 * sin(t * 1.1 + seed * 4.0);
}

float4 MainPS(VertexShaderOutput input) : COLOR
{
	float w = max(input.Custom.x, 4.0);
	float squeeze = saturate(input.Custom.y);
	float flare = saturate(input.Custom.z);
	float seed = input.Custom.w;
	float2 size = float2(w, w * 2.0);

	float h1 = h(seed * 91.3);
	float h2 = h(seed * 47.9 + 1.7);
	float h3 = h(seed * 13.7 + 4.1);
	float h4 = h(seed * 71.1 + 2.9);
	float h5 = h(seed * 29.3 + 7.3);
	float h6 = h(seed * 57.7 + 5.5);

	// in pixels of the game, but smooth, counted from the middle of the bell. aa is how much of a pixel of the game one
	// pixel of the screen is, for soft edges at any size.
	float2 p = input.TextureCoordinates * size - float2(w * 0.5, w * 0.4);
	float aa = max(fwidth(p.x), 0.05) * 1.2;
	// how soft its edges are, in pixels of the game: about one for a near one, and more for a small one far off, which
	// is out of focus
	float soft = max(aa, 0.45 + 10.0 / w);

	// THE BELL: a dome, from a flat saucer to a tall thimble, that squeezes narrower and taller on the beat, with a
	// gently wavy skirt
	float rx = w * (0.27 + 0.13 * h1) * (1.0 - 0.18 * squeeze);
	float ry = w * (0.18 + 0.2 * h2) * (1.0 + 0.16 * squeeze);
	float2 q = p / float2(rx, ry);
	float skirt = 0.28 + (0.03 + 0.07 * h6) * sin(q.x * (7.0 + 6.0 * h3) + Time * 1.6 + seed * 9.0);
	float rmin = min(rx, ry);
	float bellD = max((length(q) - 1.0) * rmin, (q.y - skirt) * ry);
	float bell = 1.0 - smoothstep(-soft, soft, bellD);
	// the rim: a soft line just inside the edge, brightest at the top
	float rim = exp(-pow((bellD + soft) / (soft * 1.1), 2.0)) * bell;
	rim *= 0.6 + 0.4 * saturate(-q.y);
	// the inside: clearer in the middle, milkier toward the edge
	float body = bell * (0.35 + 0.5 * saturate(length(q)));

	// its markings: the four loops of a moon jelly, the stripes of a compass jelly, or none
	float marks = 0.0;
	if (h3 < 0.5)
	{
		for (int k = 0; k < 4; k++)
		{
			float a = 0.785 + k * 1.5708;
			float2 at = float2(cos(a) * rx * 0.33, sin(a) * ry * 0.3 - ry * 0.28);
			float lr = rx * 0.2;
			marks = max(marks, exp(-pow((length(p - at) - lr) / (soft * 0.8), 2.0)));
		}
	}
	else if (h3 < 0.8)
	{
		float ang = atan2(p.y, p.x);
		marks = smoothstep(0.6, 0.95, abs(sin(ang * (3.0 + floor(h5 * 4.0))))) * saturate(1.0 - length(q) * 1.1) * 0.8;
	}
	marks *= bell;

	// THE ARMS AND THE TENTACLES hang from the skirt. each one is carried by the current, a little later the further
	// down it is, and sways on its own on top of that, at its own speed.
	float top = ry * skirt;
	float below = p.y - top;
	float trail = 1.0 - 0.2 * squeeze;
	float hang = 0.0;

	float armLen = w * (0.25 + 0.55 * h5) * trail;
	for (int m = 0; m < 2; m++)
	{
		float side = m * 2.0 - 1.0;
		float ka = seed * 17.0 + m * 5.1;
		float x0 = side * rx * 0.16;
		float drift = current(Time - below * 0.05, seed + m * 0.3) * below;
		float sway = sin(below * (0.22 + 0.08 * h(ka)) - Time * (1.4 + 0.8 * h(ka + 1.0)) + h(ka + 2.0) * 6.28) * min(below, 10.0) * 0.16;
		float frill = 0.9 + 0.5 * step(0.4, h4) * (0.5 + 0.5 * sin(below * 1.4 + m * 2.0));
		float d = abs(p.x - x0 - drift - sway);
		float along = saturate(below / armLen);
		float strandA = exp(-pow(d / (frill * (1.0 - 0.5 * along) + soft * 0.7), 2.0));
		hang = max(hang, strandA * step(0.0, below) * (1.0 - along) * 0.9);
	}

	float tentKeep = 0.3 + 0.7 * h4;
	float tentLong = 0.35 + 1.05 * h6;
	for (int t = 0; t < TENTACLES; t++)
	{
		float kt = seed * 31.0 + t * 7.7;
		float keep = step(h(kt + 3.0), tentKeep);
		float f = t / (TENTACLES - 1.0);
		float x0 = (f * 2.0 - 1.0) * rx * 0.85;
		float len = w * tentLong * (0.7 + 0.5 * h(kt)) * trail;
		// the current carries it, later further down, and it lags a little behind its neighbours
		float lag = 0.04 + 0.04 * h(kt + 1.0);
		float drift = current(Time - below * lag - h(kt + 2.0) * 0.8, seed) * below;
		// and it sways on its own: its own speed, its own wavelength, its own start
		float speed = 0.9 + 1.4 * h(kt + 4.0);
		float waveLen = 0.12 + 0.14 * h(kt + 5.0);
		float sway = sin(below * waveLen - Time * speed + h(kt + 6.0) * 6.28) * below * (0.06 + 0.08 * h(kt + 7.0));
		float d = abs(p.x - x0 - drift - sway);
		float along = saturate(below / len);
		float width = 0.45 * (1.0 - 0.6 * along) + soft * 0.7;
		float strandA = exp(-pow(d / width, 2.0));
		hang = max(hang, keep * strandA * step(0.0, below) * (1.0 - along) * (1.0 - 0.3 * along));
	}
	hang *= 1.0 - bell;

	// THE GLOW around it, soft
	float gd = length(p / float2(w * 0.6, w * 0.48));
	float glow = exp(-gd * gd * 3.0);

	float3 tint = input.Color.rgb;
	float3 bright = lerp(tint, 1.0, 0.35 + 0.45 * flare);
	float3 inner = lerp(tint, bright, 0.2 + 0.6 * flare);

	float alpha = glow * (0.18 + 0.35 * flare);
	float3 color = tint;
	alpha = max(alpha, body * (0.45 + 0.3 * flare));
	color = lerp(color, inner, step(0.01, body));
	float lit = saturate(max(rim, marks));
	color = lerp(color, bright, lit);
	alpha = max(alpha, lit * (0.85 + 0.15 * flare));
	color = lerp(color, lerp(tint, bright, 0.45), saturate(hang * 2.0) * (1.0 - bell));
	alpha = max(alpha, hang * (0.65 + 0.3 * flare));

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
