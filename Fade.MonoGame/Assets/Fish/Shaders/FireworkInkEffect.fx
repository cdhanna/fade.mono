#if OPENGL
	#define SV_POSITION POSITION
	#define VS_SHADERMODEL vs_3_0
	#define PS_SHADERMODEL ps_3_0
#else
	#define VS_SHADERMODEL vs_4_0_level_9_1
	#define PS_SHADERMODEL ps_4_0_level_9_1
#endif

// THE INK OF A FIREWORK (see THE BIG ONES in fish_headers_party). behind each big burst of sparks, in place of the
// smoke sheet, a cloud of glowing ink blooms in the water, the way a squid's does: it puffs out fast in lumpy
// billows, its edge lit the color of the burst and its middle darker, then it curls round on itself, thins into
// wisps and is gone. it is drawn in whole pixels of the game, in a few flat steps of alpha, like the rest.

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

	// x is the size of the sprite in pixels of the game. y is how far the cloud has got, from 0 to 1. z is its
	// seed, so that no two clouds are alike. w is which way it curls, -1 or 1.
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

float noise(float2 p)
{
	float2 i = floor(p);
	float2 f = frac(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = hash(i);
	float b = hash(i + float2(1, 0));
	float c = hash(i + float2(0, 1));
	float d = hash(i + float2(1, 1));
	return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

float fbm(float2 p)
{
	float v = noise(p) * 0.55;
	v += noise(p * 2.03 + 7.1) * 0.3;
	v += noise(p * 4.01 + 3.7) * 0.15;
	return v;
}

float4 MainPS(VertexShaderOutput input) : COLOR
{
	float size = max(input.Custom.x, 1.0);
	float t = saturate(input.Custom.y);
	float seed = input.Custom.z;
	float turn = input.Custom.w;

	// whole pixels of the game
	float2 uv = (floor(input.TextureCoordinates * size) + 0.5) / size;
	float2 p = (uv - 0.5) * 2.0;

	// it puffs out fast, and then hardly grows
	float grow = 1.0 - pow(1.0 - t, 3.0);
	float reach = 0.2 + 0.55 * grow + 0.18 * t; // and spreads a little more as it hangs

	// it curls: the middle turns further than the edge, like a smoke ring in water. it slows as the puff does, so
	// it settles, and does not wind itself into a hook (Chris, 2026-11-24: "a little odd in their second half")
	float d0 = length(p);
	float swirl = turn * (0.3 + 1.1 * grow) * (1.0 - saturate(d0 * 1.1));
	float cs = cos(swirl);
	float sn = sin(swirl);
	float2 q = float2(p.x * cs - p.y * sn, p.x * sn + p.y * cs);

	// and the water pushes it about, more as it goes
	float2 o = float2(seed * 13.1, seed * 7.7);
	float2 warp = float2(fbm(q * 2.6 + o + t * 1.1), fbm(q * 2.6 + o.yx - t * 1.1)) - 0.5;
	q += warp * (0.35 + 0.6 * t);

	// fingers: the edge reaches out in tendrils, further at the top, as ink rises
	float a = atan2(q.y, q.x);
	float fingers = fbm(float2(a * 2.5 + seed * 5.0, seed * 3.0 + t * 0.8));
	float edge = reach * (0.45 + 0.9 * fingers * fingers);
	edge *= 1.0 + 0.25 * saturate(-q.y);
	float d = length(q) / max(edge, 0.01);

	// how thick it is: a lumpy cloud, thick in its middle at first, that thins into wisps
	float body = 1.0 - smoothstep(0.3, 1.0, d);
	float grain = fbm(q * 4.0 + o + float2(0, -t * 1.8));
	float dens = body * (0.35 + grain * 1.1);
	// it thins as it goes, gently, so that it keeps its shape and dims away, not eaten from the edges
	dens -= smoothstep(0.3, 1.0, t) * 0.35;
	dens *= 1.0 - smoothstep(0.35, 1.0, t) * 0.85;
	dens = saturate(dens);

	// the color: dark where it is thick, and lit the color of the burst where it is thin, which is where the
	// light comes through. in a few flat steps, for the pixels.
	float step4 = floor(dens * 5.0 + 0.4) / 5.0;
	float thinGlow = saturate(1.0 - abs(step4 - 0.3) * 3.0);
	// where it is thick it is ink, a deep indigo with only a little of the burst in it, so no color goes muddy
	float3 dark = lerp(float3(0.07, 0.06, 0.2), input.Color.rgb * 0.3, 0.35);
	float3 lit = lerp(input.Color.rgb, 1.0, 0.3);
	float3 color = lerp(dark, lit, thinGlow);
	float alpha = step4 * 0.75 + thinGlow * step(0.01, step4) * 0.3;
	alpha = saturate(alpha) * (1.0 - smoothstep(0.6, 1.0, t));
	return float4(color, input.Color.a * alpha);
}

technique SpriteDrawing
{
	pass P0
	{
		VertexShader = compile VS_SHADERMODEL SpriteVertexShader();
		PixelShader = compile PS_SHADERMODEL MainPS();
	}
};
