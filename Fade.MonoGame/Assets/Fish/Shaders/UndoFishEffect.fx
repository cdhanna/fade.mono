#if OPENGL
	#define SV_POSITION POSITION
	#define VS_SHADERMODEL vs_3_0
	#define PS_SHADERMODEL ps_3_0
#else
	#define VS_SHADERMODEL vs_4_0_level_9_1
	#define PS_SHADERMODEL ps_4_0_level_9_1
#endif

// the little white fish of undo, like an angel: the picture of the fish that a move started from, almost see-through
// white, glowing softly. see THE WHITE FISH in fish_headers_undo.
//
// the sprite is twice as big as the fish (UNDO_FISH_GLOW#), and the fish is drawn in the middle half of it, so that
// the glow has room around it.
//
// each sprite says, in texcoord1:
//   x  which way it is swimming: 1 to the right, and -1 to the left
//   y  how white it is: 0 is the angel, see-through, and 1 is solid white, for the moment it smears into its pip
//   z  how much it glows, from 0 to 1. the game makes it breathe.

Texture2D SpriteTexture;
float4x4 MatrixTransform;

// how solid the body is, at its most see-through
#define BODY 0.78
// how much of the shading of the picture still shows through the white
#define SHADE 0.18
// the glow, its color and how strong it is, and how far it reaches, in pixels of the screen
#define GLOW_COLOR float3(0.78, 0.9, 1.0)
#define GLOW 1.3
#define REACH_NEAR 1.2
#define REACH_FAR 2.6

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

// 1 where the fish is, at a place in the picture, and 0 off the edge of it
float body(float2 f)
{
	float inside = step(0.0, f.x) * step(f.x, 1.0) * step(0.0, f.y) * step(f.y, 1.0);
	return step(0.5, tex2D(SpriteTextureSampler, saturate(f)).a) * inside;
}

float4 MainPS(VertexShaderOutput input) : COLOR
{
	// the fish is in the middle half of the sprite. the pictures of the fish all face left.
	float2 f = (input.TextureCoordinates - 0.5) * 2.0 + 0.5;
	f.x = input.Custom.x > 0.0 ? 1.0 - f.x : f.x;

	float a = body(f);
	float4 c = tex2D(SpriteTextureSampler, saturate(f));
	float3 plain = c.a > 0.0 ? c.rgb / c.a : float3(1.0, 1.0, 1.0);
	float grey = dot(plain, float3(0.3, 0.55, 0.15));
	float white = saturate(input.Custom.y);
	float shade = lerp(1.0 - SHADE + grey * SHADE, 1.0, white);

	// the glow: how much of the fish is near, in two rings of eight
	float2 px = max(fwidth(f), .0001);
	float near = 0.0;
	float far = 0.0;
	[unroll] for (int i = 0; i < 8; i++)
	{
		float ang = i * 0.785398;
		float2 dir = float2(cos(ang), sin(ang));
		near += body(f + dir * px * REACH_NEAR);
		far += body(f + dir * px * REACH_FAR);
	}
	float glow = saturate((near * 0.6 + far * 0.4) / 8.0 * 2.0);
	glow = glow * GLOW * saturate(input.Custom.z) * (1.0 - a);

	float bodyA = a * lerp(BODY, 1.0, white);
	// the game draws sprites with straight alpha (not premultiplied), so the color is worked out as if it were
	// premultiplied, the body over its glow, and then divided back out
	float3 lit = float3(shade, shade, shade) * bodyA + GLOW_COLOR * glow * (1.0 - bodyA);
	float alpha = saturate(bodyA + glow * (1.0 - bodyA));
	float3 rgb = lit / max(alpha, 0.001);
	return float4(rgb, alpha) * input.Color;
}

technique SpriteDrawing
{
	pass P0
	{
		VertexShader = compile VS_SHADERMODEL SpriteVertexShader();
		PixelShader = compile PS_SHADERMODEL MainPS();
	}
};
