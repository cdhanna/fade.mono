#if OPENGL
	#define SV_POSITION POSITION
	#define VS_SHADERMODEL vs_3_0
	#define PS_SHADERMODEL ps_3_0
#else
	#define VS_SHADERMODEL vs_4_0_level_9_1
	#define PS_SHADERMODEL ps_4_0_level_9_1
#endif

// the art of a card that is taken on the upgrade screen breaks up into bubbles, which float up and pop (Chris,
// 2026-11-22: "can we have a shader that turns it into bubbles instead?"). see THE ART GOES TO BUBBLES in
// fish_headers_cardbubble.
//
// the texture is the art on its own, 48 pixels (CB_FLIP_TEX). the sprite is twice as wide as the art and twice as
// tall, and the art is in the bottom middle of it, so that the bubbles have room to rise above it and wander out to
// its sides.
//
// the art is cut into CELLS by CELLS squares. each square lets go at a time of its own, the top ones first, and
// becomes a round bubble the colour of the art there, which rises faster and faster, wobbling, grows a little, and
// pops. a square that has not let go yet is drawn as the art, just as it is.
//
// each sprite says, in texcoord1:
//   x  how far along it is, from 0 (all art) to 1 (all popped)
//   y  a seed, so that no two go the same way

Texture2D SpriteTexture;
float4x4 MatrixTransform;

#define CELLS 12.0
// how far a bubble rises, at the most, in art heights, by the time that it pops
#define RISE 0.95
// how many squares below a pixel are looked at for a bubble that has risen to it: RISE * CELLS, and one more
#define LOOK 13
// when the squares let go: the top row at 0, the bottom row at SPREAD, give or take JITTER
#define SPREAD 0.38
#define JITTER 0.16
// how long a bubble lasts once it has let go, give or take
#define LIFE 0.42
#define LIFE_JITTER 0.18

sampler2D SpriteTextureSampler = sampler_state
{
	Texture = <SpriteTexture>;
	MinFilter = Point;
	MagFilter = Point;
	MipFilter = Point;
	AddressU = Clamp;
	AddressV = Clamp;
};

struct VertexShaderOutput
{
	float4 Position : SV_POSITION;
	float4 Color : COLOR0;
	float2 TextureCoordinates : TEXCOORD0;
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

float hash(float2 p)
{
	return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
}

float4 art(float2 f)
{
	float inside = step(0.0, f.x) * step(f.x, 1.0) * step(0.0, f.y) * step(f.y, 1.0);
	return tex2D(SpriteTextureSampler, saturate(f)) * inside;
}

// the colour of a square, and how much of it is art: the middle of it, and four points around it
float4 cellColor(float2 cell)
{
	float2 m = (cell + 0.5) / CELLS;
	float d = 0.25 / CELLS;
	float4 c = art(m) * 2.0;
	c += art(m + float2(-d, -d));
	c += art(m + float2(d, -d));
	c += art(m + float2(-d, d));
	c += art(m + float2(d, d));
	return c / 6.0;
}

float4 MainPS(VertexShaderOutput input) : COLOR
{
	float t = input.Custom.x;
	float seed = input.Custom.y;
	// where in the art this pixel is: the art is the bottom middle quarter of the sprite
	float2 f = float2((input.TextureCoordinates.x - 0.5) * 2.0 + 0.5, (input.TextureCoordinates.y - 0.5) * 2.0);
	float2 g = f * CELLS; // in squares
	float col = floor(g.x);
	float row = floor(g.y);

	float4 result = float4(0, 0, 0, 0);
	float found = 0.0;

	// a square that has not let go is the art
	if (row >= 0.0 && row < CELLS && col >= 0.0 && col < CELLS)
	{
		float2 cell = float2(col, row);
		float h = hash(cell + seed);
		float go = (row / CELLS) * SPREAD + h * JITTER;
		if (t < go)
		{
			// and it trembles a little, just before
			float4 c = art(f);
			float near = saturate(1.0 - (go - t) / 0.08);
			c.rgb += near * 0.25 * c.a;
			result = c;
			found = c.a > 0.01 ? 1.0 : 0.0;
		}
	}

	// the bubbles of the squares below, risen to here. the front one is the one from lowest down, so it is looked
	// at last and drawn over the others.
	[loop]
	for (int k = 0; k < LOOK; k++)
	{
		float r = row + k;
		if (r < 0.0 || r >= CELLS)
			continue;
		for (int dc = -1; dc <= 1; dc++)
		{
			float c0 = col + dc;
			if (c0 < 0.0 || c0 >= CELLS)
				continue;
			float2 cell = float2(c0, r);
			float h = hash(cell + seed);
			float h2 = hash(cell * 1.7 + seed + 3.1);
			float go = (r / CELLS) * SPREAD + h * JITTER;
			float life = LIFE + (h2 - 0.5) * LIFE_JITTER;
			float s = (t - go) / life; // 0 as it lets go, 1 as it pops
			if (s < 0.0 || s > 1.0)
				continue;
			float4 cc = cellColor(cell);
			if (cc.a < 0.3)
				continue;
			// it rises faster and faster, and wobbles from side to side, more as it goes
			float2 centre = (cell + 0.5);
			centre.y -= RISE * CELLS * s * s * (0.7 + 0.6 * h2);
			centre.x += sin(s * 9.0 + h * 6.28) * 0.55 * s;
			// it grows, and swells just before it pops
			float radius = 0.5 + 0.25 * s + 0.2 * smoothstep(0.8, 0.95, s);
			float2 d = g - centre;
			float dist = length(d);
			// at first it is still a square, and it rounds off as it lets go
			float sq = max(abs(d.x), abs(d.y));
			float shape = lerp(sq, dist, saturate(s * 5.0));
			if (shape > radius)
				continue;
			// a bubble: the colour of the art, paler at its rim, and a glint at its top left
			float edge = shape / radius;
			float3 rgb = cc.rgb / max(cc.a, 0.001);
			float rim = smoothstep(0.55, 0.95, edge) * saturate(s * 4.0);
			rgb = lerp(rgb, float3(1, 1, 1), rim * 0.55);
			float glint = step(length(d - float2(-0.25, -0.25) * radius), 0.2 * radius + 0.08) * saturate(s * 3.0);
			rgb = lerp(rgb, float3(1, 1, 1), glint * 0.8);
			// the middle of it thins as it rises, until only its rim is left, and then it pops
			float a = lerp(1.0, 0.45 + 0.55 * rim, saturate(s * 1.6));
			a = max(a, glint);
			a *= 1.0 - smoothstep(0.92, 1.0, s);
			result = float4(rgb * a, a);
			found = 1.0;
		}
	}

	return result * input.Color;
}

technique SpriteDrawing
{
	pass P0
	{
		VertexShader = compile VS_SHADERMODEL SpriteVertexShader();
		PixelShader = compile PS_SHADERMODEL MainPS();
	}
};
