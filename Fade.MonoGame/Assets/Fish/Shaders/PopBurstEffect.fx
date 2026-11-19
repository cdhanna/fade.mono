#if OPENGL
	#define SV_POSITION POSITION
	#define VS_SHADERMODEL vs_3_0
	#define PS_SHADERMODEL ps_3_0
#else
	#define VS_SHADERMODEL vs_4_0_level_9_1
	#define PS_SHADERMODEL ps_4_0_level_9_1
#endif

// THE POP of a card bubble (see fish_headers_cardbubble): a cartoon pop. where the bubble was there are, for a
// frame or two, a few short arcs of its rim, each in a place of its own around the circle, flying out a little.
// they are drawn in flat white, with hard edges, like the rest.

Texture2D SpriteTexture;
float4x4 MatrixTransform;

sampler2D SpriteTextureSampler = sampler_state
{
	Texture = <SpriteTexture>;
};

struct VertexShaderOutput
{
	float4 Position : SV_POSITION;
	float4 Color : COLOR0;
	float2 TextureCoordinates : TEXCOORD0;

	// x is the size of the sprite in pixels. y is how far the pop has got, from 0 to 1. z turns it, so that
	// no two pops look the same.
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

#define ARCS 5
#define TAU 6.2832

float4 MainPS(VertexShaderOutput input) : COLOR
{
	float2 p = (input.TextureCoordinates - .5) * 2;
	float d = length(p);
	float a = atan2(p.y, p.x) + input.Custom.z;
	float t = saturate(input.Custom.y);
	float pixel = 2.0 / max(input.Custom.x, 1.0);

	// the arcs: each one is a piece of a circle, at its own angle, its own length, and its own distance out,
	// and they all fly out a little as the pop goes on. z (the turn) moves them all, so no two pops are alike.
	float arcs = 0;
	for (int k = 0; k < ARCS; k++)
	{
		float seed = k * 1.7 + input.Custom.z * 3.1;
		float at = k * TAU / ARCS + frac(sin(seed) * 43758.5) * 0.9;
		float span = 0.1 + frac(sin(seed * 2.3) * 12345.6) * 0.14; // half the length of the arc, in radians
		float r = (0.5 + frac(sin(seed * 3.7) * 2345.6) * 0.18) * (1 + 0.35 * t);
		float off = a - at;
		off = abs(off - TAU * floor((off + 3.14159) / TAU));
		arcs = max(arcs, step(abs(d - r), pixel * 1.2) * step(off, span));
	}

	float alpha = arcs * step(d, 1.0) * step(t, 0.55);
	return float4(input.Color.rgb, input.Color.a * alpha);
}

technique SpriteDrawing
{
	pass P0
	{
		VertexShader = compile VS_SHADERMODEL SpriteVertexShader();
		PixelShader = compile PS_SHADERMODEL MainPS();
	}
};
