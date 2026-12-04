#if OPENGL
	#define SV_POSITION POSITION
	#define VS_SHADERMODEL vs_3_0
	#define PS_SHADERMODEL ps_3_0
#else
	#define VS_SHADERMODEL vs_4_0_level_9_1
	#define PS_SHADERMODEL ps_4_0_level_9_1
#endif

// THE SUNBEAM: a shaft of sunlight that comes down at a slant from above the board onto one fish, a pool of light
// on that fish, and a few motes drifting down in the shaft. it is a hint of a fish that can be swapped into a group.
// it comes in steps, with a checkerboard between one step and the next, the way that the diver's flashlight does.
// the sprite is a box around the beam. see fish_headers_sunbeam, and sunbeamDraw.

Texture2D SpriteTexture;
float4x4 MatrixTransform;

// the game sets these on every frame. a parameter that the game never sets does not keep a value that
// it is given here, so the things that never change are #defines instead.
//   Beam.x  how much of it there is, from 0 to 1. it fades in, and away.
//   Beam.y  the time, in seconds
//   Beam.z  how big a cell of the board is, in pixels
//   Ends.xy where the beam starts, at the top of the sprite, in pixels from its corner
//   Ends.zw where the fish is, in pixels from the corner of the sprite
//   Size    how big the sprite is, in pixels of the world. the screen can have more pixels than the world, so the
//           effect works in the world's, and its steps and checkerboard are the size of the game's own pixels.
float4 Beam;
float4 Ends;
float2 Size;

// how wide the shaft is at the top, and at the fish, in cells, from its middle to its edge
#define WIDE_TOP 0.62
#define WIDE_FISH 0.44

// how far the pool of light around the fish reaches, in cells
#define POOL_REACH 0.95

// how bright each part is, and how many steps the light comes in
#define SHAFT_BRIGHT 0.55
#define POOL_BRIGHT 0.85
#define MOTE_BRIGHT 1.2
#define STEPS 6.0

// the bands of light that ripple down the shaft, as the surface moves: how far apart, in cells, and how fast
#define BAND_GAP 1.4
#define BAND_SPEED 1.6
#define BAND_DEPTH 0.35

// how far the shaft wavers from side to side, in pixels
#define WAVER 1.5

// the motes: how many, and how fast they sink, in cells a second
#define MOTES 5
#define MOTE_SINK 0.55

// the color of the light, and how much of it is drawn at its brightest. a pale, cool white, like the rays of the
// background: it was too strong and too yellow (Chris, 2026-12-03).
#define WARM float3(0.86, 0.95, 1.00)
#define STRENGTH 0.3

sampler2D SpriteTextureSampler = sampler_state
{
	Texture = <SpriteTexture>;
};

struct VertexShaderOutput
{
	float4 Position : SV_POSITION;
	float4 Color : COLOR0;
	float2 TextureCoordinates : TEXCOORD0;
};

VertexShaderOutput SpriteVertexShader(	float4 position	: POSITION0,
								float4 color	: COLOR0,
								float2 texCoord	: TEXCOORD0)
{
	VertexShaderOutput output;
	position.xy = floor(position.xy + .5);
	output.Position = mul(position, MatrixTransform);
	output.Color = color;
	output.TextureCoordinates = texCoord;
	return output;
}

float hash(float n)
{
	return frac(sin(n * 12.9898) * 43758.5453);
}

float4 MainPS(VertexShaderOutput input) : COLOR
{
	// this pixel, in pixels of the world from the corner of the sprite
	float2 uv = input.TextureCoordinates;
	float2 pixel = floor(uv * max(Size, 1.0));
	float2 from = pixel + .5;
	float cell = max(Beam.z, 1.0);
	float time = Beam.y;

	// along the beam, from its top (0) to the fish (1), and across it, in pixels
	float2 top = Ends.xy;
	float2 fish = Ends.zw;
	float2 axis = fish - top;
	float longway = max(length(axis), 1.0);
	float2 dir = axis / longway;
	float2 v = from - top;
	float along = dot(v, dir) / longway;
	float across = dot(v, float2(-dir.y, dir.x));
	across += sin(along * 7.0 + time * 1.3) * WAVER;

	// the shaft narrows from the top down to the fish, comes in from nothing at the top, and stops at the fish
	float wide = lerp(WIDE_TOP, WIDE_FISH, saturate(along)) * cell;
	float shaft = saturate(1.0 - abs(across) / wide);
	shaft *= saturate(along * 4.0) * saturate((1.08 - along) * 12.0);
	shaft *= 0.45 + 0.55 * saturate(along);

	// bands of brighter light ripple down it
	float bands = sin((along * longway / cell) * (6.2832 / BAND_GAP) - time * BAND_SPEED);
	shaft *= 1.0 - BAND_DEPTH * (0.5 - 0.5 * bands);

	// the pool on the fish breathes, slowly
	float breathe = 0.85 + 0.15 * sin(time * 2.2);
	float pool = saturate(1.0 - length(from - fish) / (POOL_REACH * cell)) * breathe;

	// motes of sand drift down the shaft, each its own way across it, and fade out at the fish
	float motes = 0.0;
	for (int m = 0; m < MOTES; m++)
	{
		float seed = m + 1.0;
		float moteAlong = frac(hash(seed) + time * MOTE_SINK * cell / longway * (0.7 + 0.6 * hash(seed + 7.0)));
		float moteAcross = (hash(seed + 3.0) - 0.5) * 1.2 * lerp(WIDE_TOP, WIDE_FISH, moteAlong) * cell;
		moteAcross += sin(time * (0.8 + hash(seed + 5.0)) + seed) * 2.0;
		float2 at = top + dir * (moteAlong * longway) + float2(-dir.y, dir.x) * moteAcross;
		float2 gap = abs(from - floor(at) - .5);
		float hit = step(max(gap.x, gap.y), 0.6);
		motes += hit * saturate(moteAlong * 5.0) * saturate((1.0 - moteAlong) * 4.0);
	}

	float bright = shaft * SHAFT_BRIGHT + pool * POOL_BRIGHT + motes * MOTE_BRIGHT;
	float checker = frac((pixel.x + pixel.y) * .5) * 2.0;
	float level = saturate(floor(bright * STEPS + checker * .5) / STEPS);

	return float4(WARM, level * STRENGTH * saturate(Beam.x)) * input.Color;
}

technique SpriteDrawing
{
	pass P0
	{
		VertexShader = compile VS_SHADERMODEL SpriteVertexShader();
		PixelShader = compile PS_SHADERMODEL MainPS();
	}
};
