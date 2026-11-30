#if OPENGL
	#define SV_POSITION POSITION
	#define VS_SHADERMODEL vs_3_0
	#define PS_SHADERMODEL ps_3_0
#else
	#define VS_SHADERMODEL vs_4_0_level_9_1
	#define PS_SHADERMODEL ps_4_0_level_9_1
#endif

// THE UFO IN THE CLOUDS. once a game has gone to Mars, one of the little UFOs of space hangs about in the sky of the
// main menu, in and out of the clouds. see THE MAIN MENU REMEMBERS MARS in fish_headers_space.
// the clouds are drawn by SurfaceEffect.fx, under the UFO. so that it can go behind them, this works out the same
// long thin clouds, drifting the same way, for the pixels that it covers, and draws them over it where they are.
// the formula of the clouds has to be kept the same as the one in SurfaceEffect.fx by hand (TridentCloudEffect.fx
// has a copy too).

Texture2D SpriteTexture;
float4x4 MatrixTransform;

sampler2D SpriteTextureSampler = sampler_state
{
	Texture = <SpriteTexture>;
};

// the game sets these on every frame.
//   Cloud  x the time, in seconds: the same time that the sky has. y is 1 in the day and 0 in the evening.
//          z is 1 when the clouds are sick. w how much of it is there, from 0 to 1.
//   Place  x and y where the top left of the sprite is, in the pixels of the sky. z where the horizon is.
//          w how big the sprite is, in pixels.
float4 Cloud;
float4 Place;

#define PICK(evening, day) lerp(evening, day, Cloud.y)
#define CloudColor  PICK(float3(0.380, 0.200, 0.380), float3(1.000, 1.000, 1.000))
#define CloudEdge   PICK(float3(1.000, 0.560, 0.400), float3(0.700, 0.790, 0.900))
#define SickCloud   float3(0.085, 0.150, 0.075)
// the sky, the same as SurfaceEffect.fx (without its bands): the UFO is far off, so it is drawn in the color of the
// sky that is behind it, a little darker in its body and a little lighter where it is lit (Chris, 2026-11-27: "it
// needs to be further away, and sorta monochrome with the sky color")
#define SkyTop      PICK(float3(0.086, 0.110, 0.251), float3(0.090, 0.280, 0.640))
#define SkyHigh     PICK(float3(0.275, 0.196, 0.431), float3(0.180, 0.450, 0.800))
#define SkyLow      PICK(float3(0.745, 0.314, 0.412), float3(0.400, 0.670, 0.920))
#define SkyHorizon  PICK(float3(1.000, 0.612, 0.353), float3(0.760, 0.890, 0.980))
#define SickHigh    float3(0.020, 0.070, 0.040)
#define SickLow     float3(0.210, 0.300, 0.110)
#define UFO_DARK 0.72   // the darkest part of it, times the sky
#define UFO_LIGHT 1.12  // the lightest part of it, times the sky
#define UFO_HAZE 0.75   // how much of it is seen at all: it is far off, through the haze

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

// the clouds of the sky, at a pixel of the sky: how thick they are there. the same as SurfaceEffect.fx.
float clouds(float2 px, float dy)
{
	float2 cp = float2(px.x * 0.5 + Cloud.x * 2.0, (px.y - Place.z) * 2.4 + dy);
	return sin(cp.x * 0.040 + 1.7 * sin(cp.y * 0.031)) + 0.6 * sin(cp.x * 0.093 + cp.y * 0.11 + 2.0);
}

float4 MainPS(VertexShaderOutput input) : COLOR
{
	float4 art = tex2D(SpriteTextureSampler, input.TextureCoordinates) * input.Color;

	// where the pixel is in the sky
	float2 local = floor(input.TextureCoordinates * Place.w);
	float2 px = floor(Place.xy + .5) + local;

	// the sky there, and the UFO in shades of it: only how light the art is, and none of its colors
	float h = saturate((Place.z - px.y) / 170.0);
	float3 skyC = lerp(SkyHorizon, SkyLow, smoothstep(0.0, 0.28, h));
	skyC = lerp(skyC, SkyHigh, smoothstep(0.2, 0.62, h));
	skyC = lerp(skyC, SkyTop, smoothstep(0.55, 1.0, h));
	float sickSky = saturate(Cloud.z) * Cloud.y;
	skyC = lerp(skyC, lerp(SickLow, SickHigh, smoothstep(0.0, 0.62, h)), sickSky * 0.92);
	float lit = art.a > 0.001 ? dot(art.rgb / art.a, float3(0.30, 0.59, 0.11)) : 0.0;
	float3 shade = skyC * lerp(UFO_DARK, UFO_LIGHT, saturate(lit));
	float4 ufo = float4(saturate(shade) * art.a, art.a) * UFO_HAZE;

	// the clouds there, as the sky has them: where they are, and their bottom edge in another color
	float band = saturate(1.0 - abs((Place.z - px.y) - 78.0) / 46.0);
	float need = 1.62 - band * 0.95;
	float here = step(need, clouds(px, 0.0));
	float under = step(need, clouds(px, 5.0));
	float sick = saturate(Cloud.z) * Cloud.y;
	float3 cloud = lerp(lerp(CloudEdge, CloudColor, under), SickCloud * (.8 + .4 * under), sick);

	// the cloud is in front of it, as thick as it is over the sky, so that only a ghost of it shows through
	// (the colors are premultiplied: nothing of the cloud is drawn where there is nothing of the UFO)
	float3 color = lerp(ufo.rgb, cloud * ufo.a, here * .85);
	float seen = saturate(Cloud.w);
	return float4(color * seen, ufo.a * seen);
}

technique SpriteDrawing
{
	pass P0
	{
		VertexShader = compile VS_SHADERMODEL SpriteVertexShader();
		PixelShader = compile PS_SHADERMODEL MainPS();
	}
};
