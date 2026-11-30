#if OPENGL
	#define SV_POSITION POSITION
	#define VS_SHADERMODEL vs_3_0
	#define PS_SHADERMODEL ps_3_0
#else
	#define VS_SHADERMODEL vs_4_0_level_9_1
	#define PS_SHADERMODEL ps_4_0_level_9_1
#endif

// SPACE. the sky over the sea, on the trip to space (see THE TRIP TO SPACE in fish_headers_space). it is drawn on
// plain sprites, with no texture, and each one says what it is in its own texcoord1, since the parameters of an
// effect are shared by every sprite that has it:
//   texcoord2  x, for space: where the horizon of the menu's sky is, in pixels (see below).
//   texcoord1  x the time, in seconds. y what it is: 0 is space, deep and full of stars. 1 is the band between
//              the sea and space, the blue of the sea at the bottom going to black at the top, where the stars
//              come out. z and w how big the sprite is, in pixels.

float4x4 MatrixTransform;

#define SEA       float3(0.125, 0.157, 0.251)
#define DEEP      float3(0.012, 0.010, 0.040)
#define NEBULA_A  float3(0.20, 0.07, 0.30)
#define NEBULA_B  float3(0.05, 0.14, 0.32)
#define STAR      float3(1.00, 0.96, 0.86)
// the menu's own colors of space and of its haze (SpaceColor and HazeColor in SurfaceEffect.fx)
#define SPACE_COLOR float3(0.016, 0.016, 0.047)
#define HAZE_COLOR  float3(0.110, 0.060, 0.190)

struct VertexShaderOutput
{
	float4 Position : SV_POSITION;
	float4 Color : COLOR0;
	float2 Quad : TEXCOORD0;
	float4 Info : TEXCOORD1;
	float4 More : TEXCOORD2;
};

VertexShaderOutput SpriteVertexShader(	float4 position	: POSITION0,
								float4 color	: COLOR0,
								float2 texCoord	: TEXCOORD0,
								float4 custom   : TEXCOORD1,
								float4 custom2  : TEXCOORD2)
{
	VertexShaderOutput output;
	position.xy = floor(position.xy + .5);
	output.Position = mul(position, MatrixTransform);
	output.Color = color;
	output.Quad = texCoord;
	output.Info = custom;
	output.More = custom2;
	return output;
}

// a number from 0 to 1 for every pixel. the usual sin() hash repeats on some cards over a big sprite, which
// made the stars fall into a pattern, so this is the one that RockEffect uses, which does not.
float hash(float2 p)
{
	float3 p3 = frac(float3(p.x, p.y, p.x) * 0.1031);
	p3 += dot(p3, p3.yzx + 33.33);
	return frac((p3.x + p3.y) * p3.z);
}

float3 stars(float2 px, float time)
{
	float starSeed = hash(px);
	float twinkle = .55 + .45 * sin(time * 2.3 + starSeed * 40.0);
	float star = step(.988, starSeed) * twinkle;
	float big = step(.9975, hash(floor(px / 3.0) + 7.0));
	float2 inBig = px - floor(px / 3.0) * 3.0;
	float cross = big * step(abs(inBig.x - 1.0) + abs(inBig.y - 1.0), 1.0) * (.7 + .3 * twinkle);
	return float3(star, cross, starSeed);
}

float4 MainPS(VertexShaderOutput input) : COLOR
{
	float time = input.Info.x;
	float mode = input.Info.y;
	float2 size = max(input.Info.zw, 1.0);
	float2 px = floor(input.Quad * size);
	float2 uv = px / size;

	float3 s = stars(px, time);
	float3 color;
	if (mode < .5)
	{
		// SPACE is the very sky that the menu looks up into at the top of its pan (sky() in SurfaceEffect.fx),
		// so that there is no cut between them: the same black, the same band of haze at a slant, and the same
		// stars, where they were, twinkling the same slow way. texcoord2.x is where the horizon is, as the menu
		// had it at the top of the pan, and the sprite is the screen, pixel for pixel, as the menu's is.
		float horizon = input.More.x;
		float2 wp = float2(px.x, floor(horizon) - px.y);
		float space = smoothstep(190.0, 560.0, wp.y);
		color = SPACE_COLOR;
		float across = (wp.x * 0.45 + wp.y * 0.9 - 760.0) / 95.0;
		float haze = exp(-across * across) * space;
		float clumps = 0.6 + 0.4 * sin(wp.x * 0.043 - wp.y * 0.021) * sin(wp.x * 0.017 + wp.y * 0.038 + 1.0);
		color += HAZE_COLOR * floor(haze * clumps * 6.0) / 6.0;
		float star = step(1.0 - (0.0014 + space * 0.0022 + haze * 0.0030), hash(wp));
		float bright = hash(wp + 31.0);
		bright = 0.3 + 0.7 * bright * bright;
		float twinkle = 0.7 + 0.3 * sin(time * 2.0 + hash(wp + 7.0) * 40.0);
		color += star * twinkle * bright * space;
		float2 cell = floor(wp / 26.0);
		float2 spot = floor(float2(hash(cell + 3.0), hash(cell + 11.0)) * 22.0) + 2.0;
		float2 away = abs(wp - cell * 26.0 - spot);
		float bigStar = step(away.x + away.y, 1.0) * step(0.8, hash(cell)) * space;
		float bigTwinkle = 0.65 + 0.35 * sin(time * 1.3 + hash(cell + 5.0) * 40.0);
		color = lerp(color, STAR, bigStar * bigTwinkle);
	}
	else
	{
		// the band: the sea at the bottom, the deep at the top, in steps
		float up = 1.0 - uv.y;
		float checker = frac((px.x + px.y) * .5) * 2.0;
		float steps = floor(up * 10.0 + checker * .5) / 10.0;
		color = lerp(SEA, DEEP, saturate(steps));
		color = lerp(color, STAR, saturate(s.x + s.y) * saturate(up * 1.6 - .4));
	}
	return float4(color, 1.0) * input.Color;
}

technique SpriteDrawing
{
	pass P0
	{
		VertexShader = compile VS_SHADERMODEL SpriteVertexShader();
		PixelShader = compile PS_SHADERMODEL MainPS();
	}
};
