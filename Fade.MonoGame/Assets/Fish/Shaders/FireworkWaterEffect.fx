#if OPENGL
	#define SV_POSITION POSITION
	#define VS_SHADERMODEL vs_3_0
	#define PS_SHADERMODEL ps_3_0
#else
	#define VS_SHADERMODEL vs_4_0_level_9_1
	#define PS_SHADERMODEL ps_4_0_level_9_1
#endif

// THE FIREWORKS, SEEN THROUGH THE WATER. the fireworks of the party (fish_headers_party) are drawn to a render target of
// their own, and this draws that over the whole screen as if it were seen through moving water: it wobbles in whole
// pixels, two waves across each other, it is a little soft and glows, and it is tinted toward the blue of the sea.
Texture2D SpriteTexture;
sampler2D SpriteTextureSampler = sampler_state
{
	Texture = <SpriteTexture>;
	MinFilter = Point;
	MagFilter = Point;
	MipFilter = Point;
	AddressU = Clamp;
	AddressV = Clamp;
};

// x is the time, in seconds
float2 Time;
// how big the screen is, in pixels, which is how big the render target is
float2 Screen;

#define WOBBLE 3.6   // how far the water moves it, in pixels, at the most
#define GLOW   0.18  // how much of the soft copy is added around it. it was .55, which Chris found too blurry (2026-11-21).

// what was drawn here, as it was before it was blended onto the see-through target. see BarStringEffect.
float4 fwAt(float2 uv)
{
	float4 c = tex2D(SpriteTextureSampler, uv);
	float alpha = sqrt(c.a);
	return float4(c.rgb / max(alpha, 0.001), alpha);
}

float4 MainPS(float4 tint : COLOR0, float2 uv : TEXCOORD0) : COLOR0
{
	if (Screen.y < 1.0)
		return fwAt(uv) * tint;
	float t = Time.x;
	float2 px = uv * Screen;

	// two sets of ripples across each other, and a slow sway, moved in whole pixels so it stays as sharp as the rest
	float dx = sin(px.y / 7.0 + t * 2.7) * 0.45 + sin(px.y / 19.0 - t * 1.4) * 0.35 + sin((px.x - px.y) / 41.0 + t * 0.7) * 0.3;
	float dy = sin(px.x / 11.0 + t * 2.1) * 0.45 + sin((px.x + px.y) / 29.0 + t * 0.9) * 0.4 + sin(px.y / 5.0 + t * 3.3) * 0.15;
	float2 shift = round(float2(dx, dy) * WOBBLE);
	float2 at = (px + shift) / Screen;
	float2 one = 1.0 / Screen;

	float4 sharp = fwAt(at);
	// a soft copy, a little to each side, for the glow that the water spreads it into
	float4 soft = fwAt(at + float2(1.0, 0.0) * one) + fwAt(at - float2(1.0, 0.0) * one)
	            + fwAt(at + float2(0.0, 1.0) * one) + fwAt(at - float2(0.0, 1.0) * one);
	soft *= 0.25;

	float a = saturate(sharp.a + soft.a * GLOW);
	float3 rgb = sharp.rgb * sharp.a + soft.rgb * soft.a * GLOW;
	rgb = rgb / max(sharp.a + soft.a * GLOW, 0.001);
	// the water between here and there takes some of the warm colors away
	rgb = lerp(rgb, rgb * float3(0.72, 0.95, 1.08) + float3(0.0, 0.03, 0.07), 0.4);
	return float4(rgb, a) * tint;
}

technique SpriteDrawing
{
	pass P0
	{
		PixelShader = compile PS_SHADERMODEL MainPS();
	}
};
