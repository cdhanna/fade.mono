#if OPENGL
	#define SV_POSITION POSITION
	#define VS_SHADERMODEL vs_3_0
	#define PS_SHADERMODEL ps_3_0
#else
	#define VS_SHADERMODEL vs_4_0_level_9_1
	#define PS_SHADERMODEL ps_4_0_level_9_1
#endif

// THE JELLYFISH LANTERNS of the party (see THE SEA PARTY in fish_headers_party). a glowing jellyfish, drawn in whole
// pixels of the game: a see-through bell with a bright rim and the four loops of a moon jelly in it, two frilly arms
// and a few thin tentacles that wave under it, and a soft glow around it. its bell squeezes on the beat (that is what
// pushes it up), and it flares, brighter and whiter, when a big note of the tune lands on it.
// the sprite is W pixels wide and 1.5 W tall. its color is the jelly's color, and its alpha how much of it is there.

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
	// much it is flaring, from 0 to 1. w is its seed, from 0 to 1, so that no two wave their tentacles alike.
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

#define TENTACLES 5

float4 MainPS(VertexShaderOutput input) : COLOR
{
	float w = max(input.Custom.x, 4.0);
	float squeeze = saturate(input.Custom.y);
	float flare = saturate(input.Custom.z);
	float seed = input.Custom.w;
	float2 size = float2(w, w * 1.5);

	// whole pixels of the game, counted from the middle of the bell
	float2 pix = floor(input.TextureCoordinates * size) + 0.5;
	float2 mid = float2(w * 0.5, w * 0.4);
	float2 p = pix - mid;

	// THE BELL: a dome that squeezes narrower and taller on the beat, with a wavy skirt
	float rx = w * 0.36 * (1.0 - 0.2 * squeeze);
	float ry = w * 0.3 * (1.0 + 0.18 * squeeze);
	float2 q = p / float2(rx, ry);
	float skirt = 0.28 + 0.07 * sin(q.x * 10.0 + Time * 2.0 + seed * 9.0);
	float inBell = step(length(q), 1.0) * step(q.y, skirt);
	float2 qIn = p / float2(rx - 1.3, ry - 1.3);
	float inner = step(length(qIn), 1.0) * step(qIn.y, skirt - 0.12);
	float rim = inBell * (1.0 - inner);

	// the four loops of a moon jelly, at the top of the bell
	float loops = 0.0;
	for (int k = 0; k < 4; k++)
	{
		float a = 0.785 + k * 1.5708;
		float2 at = float2(cos(a) * rx * 0.33, sin(a) * ry * 0.3 - ry * 0.28);
		float r = length(p - at);
		float lr = rx * 0.2;
		loops = max(loops, step(abs(r - lr), 0.6));
	}
	loops *= inner;

	// THE ARMS: two frilly ones in the middle, and THE TENTACLES: thin ones from the edge of the skirt. they trail
	// behind as the bell pushes, and wave slowly.
	float top = ry * skirt;
	float below = p.y - top;
	float trail = 1.0 - 0.25 * squeeze;
	float arms = 0.0;
	for (int m = 0; m < 2; m++)
	{
		float side = m * 2.0 - 1.0;
		float x0 = side * rx * 0.16;
		float len = w * 0.55 * trail;
		float wave = sin(below * 0.25 - Time * 2.4 + seed * 7.0 + m * 2.0) * min(below, 8.0) * 0.18;
		float frill = 1.0 + step(0.5, frac(below * 0.25 + m * 0.5));
		arms = max(arms, step(abs(p.x - x0 - wave), frill * 0.55) * step(0.0, below) * step(below, len) * (1.0 - below / len * 0.5));
	}
	float tents = 0.0;
	for (int t = 0; t < TENTACLES; t++)
	{
		float f = t / (TENTACLES - 1.0);
		float x0 = (f * 2.0 - 1.0) * rx * 0.85;
		float len = w * (0.75 + 0.35 * frac(sin(t * 12.9 + seed * 78.2) * 437.5)) * trail;
		float wave = sin(below * 0.18 - Time * 3.0 + seed * 6.0 + t * 1.3) * below * 0.14;
		float on = step(abs(p.x - x0 - wave), 0.55) * step(0.0, below) * step(below, len);
		// the tips are dotted, as they thin away
		on *= lerp(1.0, step(0.5, frac(below * 0.5)), step(len * 0.6, below));
		tents = max(tents, on * (1.0 - below / len * 0.7));
	}

	// THE GLOW around it, in a few flat steps
	float d = length(p / float2(w * 0.62, w * 0.5));
	float glow = saturate(1.0 - d);
	glow = floor(glow * glow * 4.0 + 0.5) / 4.0;

	float3 tint = input.Color.rgb;
	float3 bright = lerp(tint, 1.0, 0.35 + 0.45 * flare);
	float3 color = tint * 0.4;
	float alpha = glow * (0.14 + 0.3 * flare);
	// the bell is see-through, and lit from inside when it flares
	color = lerp(color, lerp(tint * 0.85, bright, flare * 0.6), inner);
	alpha = max(alpha, inner * (0.38 + 0.35 * flare));
	color = lerp(color, bright, max(rim, loops));
	alpha = max(alpha, max(rim, loops) * (0.85 + 0.15 * flare));
	float hang = max(arms, tents);
	color = lerp(color, lerp(tint, bright, 0.5), step(0.01, hang) * (1.0 - inBell));
	alpha = max(alpha, hang * (0.6 + 0.3 * flare) * (1.0 - inBell));

	return float4(color, alpha * input.Color.a);
}

technique SpriteDrawing
{
	pass P0
	{
		VertexShader = compile VS_SHADERMODEL SpriteVertexShader();
		PixelShader = compile PS_SHADERMODEL MainPS();
	}
};
