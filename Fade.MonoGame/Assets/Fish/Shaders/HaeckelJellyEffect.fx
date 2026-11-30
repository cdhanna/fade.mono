#if OPENGL
	#define SV_POSITION POSITION
	#define VS_SHADERMODEL vs_3_0
	#define PS_SHADERMODEL ps_3_0
#else
	#define VS_SHADERMODEL vs_4_0_level_9_1
	#define PS_SHADERMODEL ps_4_0_level_9_1
#endif

// THE HAECKEL JELLIES of the party (see THE SEA PARTY in fish_headers_party): jellyfish cut out of Ernst Haeckel's
// plates of the Discomedusae (Kunstformen der Natur, 1904, in the public domain), drawn soft and glowing, and moved
// by this:
//   IT SWIMS LIKE A JELLYFISH (Chris, 2026-11-25: "wiggle them in a realistic jellyfish way"): on a rhythm of its
//   own, its bell squeezes fast, the rim pulling in far more than the top, narrow and tall, and then opens out again
//   slowly, wide and flat, while it coasts. the squeeze runs down the bell from the top to the rim. its tentacles
//   lag behind it: they stream down and in while it pushes, and spread out and drift while it coasts. the game moves
//   it up with the same squeeze (lanternPulse, in fish_routines_party). and the bell wobbles a little all the time,
//   like jelly.
//   IT IS SEE-THROUGH AND PALE (Chris, 2026-11-25: "more monochrome and transparent"): a cool, nearly grey glow
//   with only a hint of its color, which blooms in when it flares. the lines glow, the water shows between them.
//   EVERY STRAND MOVES ON ITS OWN: under the bell, the picture is pushed sideways by a current that slowly turns
//   this way and that, later the further down it is, and each strand across it sways at a speed of its own.
// the picture is grey, with its own alpha: this tints it the jelly's color. it is filtered by hand (nine taps), since
// the sprites are drawn with point sampling and the picture is bigger than it is drawn.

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

	// x is how wide it is drawn, in pixels of the screen, and y how tall. z is how far through its swim it is, from 0
	// at the start of a squeeze round to 1, in hundredths, plus how much it is flaring, from 0 to .99. w is where the bottom of the bell is, as a share of the
	// picture's height, in hundredths, plus its seed, from 0 to .99.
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

// where to look in the picture, for a place on the sprite
float2 bend(float2 uv, float bellY, float phase, float seed)
{
	float t = Time + seed * 40.0;
	float2 c = uv - float2(0.5, 0.0);

	// IT SWIMS. the squeeze runs down the bell, so the rim squeezes a little after the top, and much further
	float down = saturate(c.y / max(bellY, 0.05));
	float sq = squeezeAt(phase - down * 0.06);
	float rimPull = 0.05 + 0.32 * down * down;
	float inBell = 1.0 - smoothstep(bellY * 0.9, bellY * 1.25, c.y);
	// narrower as it squeezes, and a little wider than its picture when it is all the way open
	float wide = 1.0 - rimPull * sq + 0.04 * (1.0 - sq) * down;
	c.x /= lerp(1.0, wide, inBell);
	// and taller: the top domes up as the rim pulls in
	c.y /= 1.0 + 0.14 * sq * inBell;
	// and it wobbles slowly all the time: the edge bulges in a few soft lobes that go round
	float lobes = sin(c.x * 9.0 + t * 1.3) * 0.5 + sin(c.x * 5.0 - t * 0.9 + 2.0) * 0.5;
	c.y += lobes * 0.012 * inBell * saturate(c.y / max(bellY, 0.05));
	c.x *= 1.0 + 0.025 * sin(t * 1.1) * inBell;
	// the skirt drags behind the top as it moves
	c.y -= 0.01 * sin(t * 1.1 - 0.8) * smoothstep(bellY * 0.5, bellY, c.y) * inBell;

	// THE TENTACLES lag behind: they stream down and in while it pushes, and spread and drift while it coasts
	float below = saturate((c.y - bellY) / max(1.0 - bellY, 0.05));
	float trail = squeezeAt(phase - 0.08 - below * 0.3);
	c.x /= 1.0 - 0.22 * trail * below;
	c.y -= 0.05 * trail * below;
	c.x *= 1.0 - 0.1 * (1.0 - trail) * below;
	// EVERY STRAND MOVES ON ITS OWN, and more while it coasts
	float strand = noise1(uv.x * 7.0 + seed * 30.0) * 6.28;
	float speed = 0.8 + 0.9 * noise1(uv.x * 5.0 + seed * 11.0 + 7.0);
	float drift = current(t - below * 2.2, seed) * 0.09;
	float sway = sin(below * 5.0 - t * speed + strand) * 0.05;
	float reach = pow(below, 1.3) * (1.0 - 0.6 * trail);
	c.x -= (drift + sway) * reach;
	// they stretch and gather a little as they go
	c.y -= 0.02 * sin(t * 0.9 + strand) * reach;

	return c + float2(0.5, 0.0);
}

float4 look(float2 uv)
{
	float4 s = tex2D(SpriteTextureSampler, uv);
	float inside = step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0);
	return s * inside;
}

float4 MainPS(VertexShaderOutput input) : COLOR
{
	float2 size = max(input.Custom.xy, 1.0);
	float phase = floor(input.Custom.z) / 100.0;
	float flare = saturate(frac(input.Custom.z) * 1.0102);
	float bellY = floor(input.Custom.w) / 100.0;
	float seed = frac(input.Custom.w);

	float2 uv = bend(input.TextureCoordinates, bellY, phase, seed);

	// nine taps a screen pixel apart, and a wide ring of them for the glow
	float2 px = 1.0 / size;
	float4 sum = 0.0;
	for (int i = -1; i <= 1; i++)
	{
		for (int j = -1; j <= 1; j++)
		{
			sum += look(uv + float2(i, j) * px * 0.7);
		}
	}
	float4 s = sum / 9.0;
	float halo = 0.0;
	for (int k = 0; k < 6; k++)
	{
		float a = k * 1.0472;
		halo += look(uv + float2(cos(a), sin(a)) * px * 5.0).a;
	}
	halo /= 6.0;

	float grey = s.a > 0.001 ? s.r : 0.0;
	// pale and nearly grey, a cool glow, with a little of its color, and more of it as it flares
	// of the sea's colors (Chris: "more integrated with the ocean colors"): the game gives it a color of the water,
	// faded toward the deep the further off it is, and this keeps only a little of what is not the sea's
	float3 full = input.Color.rgb;
	float3 sea = float3(0.32, 0.6, 0.72) * (0.6 + 0.6 * dot(full, float3(0.3, 0.59, 0.11)));
	float3 tint = lerp(sea, full, 0.35 + 0.5 * flare);
	float3 bright = lerp(tint, float3(0.8, 0.95, 1.0), 0.2 + 0.45 * flare);
	// see-through: the lines of the drawing glow, and what is between them is faint
	float3 color = lerp(tint * 0.8, bright, grey * grey);
	float alpha = s.a * (0.05 + 0.4 * grey * grey) * (0.65 + 0.35 * flare);
	// a soft glow around it, more when it flares
	float glowA = halo * (0.06 + 0.3 * flare) * (1.0 - alpha);
	color = (color * alpha + bright * glowA) / max(alpha + glowA, 0.001);
	alpha = alpha + glowA;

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
