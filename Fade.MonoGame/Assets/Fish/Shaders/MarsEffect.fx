#if OPENGL
	#define SV_POSITION POSITION
	#define VS_SHADERMODEL vs_3_0
	#define PS_SHADERMODEL ps_3_0
#else
	#define VS_SHADERMODEL vs_4_0_level_9_1
	#define PS_SHADERMODEL ps_4_0_level_9_1
#endif

// MARS. see MARS in fish_headers_space. the ground is a real photograph (Curiosity, NASA/JPL-Caltech/MSSS, PIA19912)
// on a sprite of its own; this draws what is around it, on plain sprites with no texture. each says what it is in its
// own texcoords, since the parameters of an effect are shared:
//   texcoord1  x the time, in seconds. y what it is: 3 is the sky over the photograph, from the dark high up down to
//              the butterscotch of its sky, see-through at the bottom where it meets it. 1 is the sea, cut through
//              like a fish tank: its top edge is the water line. z and w how big the sprite is, in pixels.
//   texcoord2  for the sea: x how far down the sprite the bottom of the photograph is, in pixels. y how far across
//              the shore is, at the water line. z how long ago the last splash was, in seconds. w where it was, across.

float4x4 MatrixTransform;

#define SKY_HIGH    float3(0.10, 0.05, 0.08)
#define SKY_MID     float3(0.55, 0.28, 0.20)
#define SKY_LOW     float3(0.94, 0.66, 0.36)
#define WATER_TOP   float3(0.30, 0.46, 0.52)
#define WATER_DEEP  float3(0.06, 0.10, 0.16)
#define WATER_LIT   float3(0.80, 0.78, 0.62)
#define EARTH       float3(0.36, 0.17, 0.10)
#define EARTH_DARK  float3(0.20, 0.09, 0.06)
#define RUST_LIGHT  float3(0.92, 0.58, 0.38)
#define STAR        float3(1.00, 0.95, 0.86)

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

float hash(float2 p)
{
	float3 p3 = frac(float3(p.x, p.y, p.x) * 0.1031);
	p3 += dot(p3, p3.yzx + 33.33);
	return frac((p3.x + p3.y) * p3.z);
}

// where the bubble comes down, on the face of the sea: this many pixels down from the far water line, which is
// about the middle of the water between the far shore and the bottom of the photograph (MARS_SPLASH_DOWN in
// fish_headers_space has to be the same). (Chris, 2026-11-27: "it needs to hit much lower down on the screen, so it
// looks like it is hitting the middle")
#define SPLASH_DOWN 72.0

float4 MainPS(VertexShaderOutput input) : COLOR
{
	float time = input.Info.x;
	float mode = input.Info.y;
	float2 size = max(input.Info.zw, 1.0);
	float2 px = floor(input.Quad * size);
	float2 uv = (px + .5) / size;
	float checker = frac((px.x + px.y) * .5) * 2.0;

	if (mode > 2.5)
	{
		// THE SKY OVER IT: the dark of the thin air high up, with a few stars, down to the butterscotch of the photo
		float down = uv.y;
		float3 color;
		if (down < .5) color = lerp(SKY_HIGH, SKY_MID, floor(down * 2.0 * 8.0 + checker * .5) / 8.0);
		else color = lerp(SKY_MID, SKY_LOW, floor((down - .5) * 2.0 * 8.0 + checker * .5) / 8.0);
		float star = step(.994, hash(px)) * saturate(1.0 - down * 2.2);
		color = lerp(color, STAR, star * (.6 + .4 * sin(time * 2.0 + hash(px + 3.0) * 30.0)));
		// it is see-through at the bottom, where the sky of the photo takes over
		float alpha = saturate((1.0 - down) / .08);
		return float4(color, alpha) * input.Color;
	}

	// THE SEA (Chris, 2026-11-27: "the entrance to the water looks very odd ... lets make it more integrated. when we
	// go down to the depths, we don't need to see a shore line"). down to the bottom of the photograph, it is a sea
	// that lies in the land: its shore runs off at a slant into the distance, with wet sand and foam along it and the
	// ground showing through the shallows, and its far edge fades into the land at the water line. under the bottom
	// of the photograph it is all sea, the same water going on down, darker, with shafts of light, and a floor of sand.
	float landBottom = input.More.x;
	float shoreX = input.More.y;
	float age = input.More.z;
	float splashX = input.More.w;
	float depth = px.y;

	// the water: the light of the sky on it near the far edge, darker as it comes near, and on down into the deep
	float d = saturate(depth / max(size.y * .85, 1.0));
	float3 water = lerp(WATER_TOP, WATER_DEEP, floor(d * 10.0 + checker * .5) / 10.0);

	if (depth < landBottom)
	{
		// the shore, at a slant: far off it is further over, and it comes in nearer the camera. it wobbles a little.
		float near = depth / max(landBottom, 1.0);
		float shore = shoreX + 150.0 * (1.0 - near) + 8.0 * sin(depth * .09 + 1.7) + 4.0 * sin(depth * .23);
		float into = px.x - shore;
		// the ground beside it is wet, and darker
		if (into < 0.0)
		{
			float wet = saturate(1.0 + into / 7.0);
			return float4(EARTH_DARK, wet * .45) * input.Color;
		}
		// on the water, the sky: lighter far off, with bars of light on it that drift
		float3 sea = lerp(lerp(WATER_LIT, WATER_TOP, .55), WATER_TOP, floor(near * 6.0 + checker * .5) / 6.0);
		float glint = step(.9, .5 + .5 * sin(px.x * (.08 + near * .1) + time * 1.4 + sin(depth * .7) * 2.0));
		sea = lerp(sea, WATER_LIT, glint * (.25 + .35 * (1.0 - near)));
		// the foam along the shore, which comes and goes
		float foamAt = 2.0 + 1.5 * sin(time * 1.3 + depth * .2);
		sea = lerp(sea, float3(.95, .9, .8), step(into, foamAt) * .85);
		// the shallows: the ground shows through near the shore
		float shallow = saturate(into / 26.0);
		float alpha = .35 + .65 * shallow;
		// the far edge melts into the land
		alpha *= saturate(depth / 6.0);
		// the ring of the splash, going out across it
		float ringD = abs(length(float2(px.x - splashX, (depth - SPLASH_DOWN) * 3.0)) - age * 70.0);
		sea = lerp(sea, WATER_LIT, step(ringD, 3.0) * saturate(1.0 - age * .7));
		return float4(sea, alpha) * input.Color;
	}

	// UNDER THE SEA, with no shore: the floor is sand, and it rolls
	float floorY = size.y - 40.0 + 6.0 * sin(px.x * .02 + 1.0) + 3.0 * sin(px.x * .07);
	if (depth > floorY)
	{
		float3 sand = lerp(RUST_LIGHT * .55, EARTH, saturate((depth - floorY) / 30.0));
		sand = lerp(sand, EARTH_DARK, step(.96, hash(floor(px / 2.0))));
		return float4(sand, 1.0) * input.Color;
	}

	// the surface, seen from under it, where the photograph ends: a band of light, and then the water
	float under = depth - landBottom;
	water = lerp(water, WATER_LIT, saturate(1.0 - under / 10.0) * .5);

	// shafts of the butterscotch light, slanting down
	float shaft = sin((px.x + depth * .5) * .045 + time * .3) * sin((px.x + depth * .5) * .021 - time * .2);
	water = lerp(water, WATER_LIT, step(.55, shaft) * (1.0 - d) * .18 * checker);

	// specks, drifting
	float speck = step(.996, hash(floor(float2(px.x, px.y - time * 6.0))));
	water = lerp(water, WATER_LIT, speck * .5);

	return float4(water, 1.0) * input.Color;
}

technique SpriteDrawing
{
	pass P0
	{
		VertexShader = compile VS_SHADERMODEL SpriteVertexShader();
		PixelShader = compile PS_SHADERMODEL MainPS();
	}
};
