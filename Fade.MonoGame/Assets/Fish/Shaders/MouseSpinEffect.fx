#if OPENGL
	#define SV_POSITION POSITION
	#define VS_SHADERMODEL vs_3_0
	#define PS_SHADERMODEL ps_3_0
#else
	#define VS_SHADERMODEL vs_4_0_level_9_1
	#define PS_SHADERMODEL ps_4_0_level_9_1
#endif

// THE BOX of a right drag's "rotate" (see THE SPLIT in fish_headers_mouseplay): its whole edge lit at once, with
// brighter dashes that run round it the way that its fish will go. the sprite covers the whole screen, and its color
// is the color of the light. see mpBoxDraw in fish_routines_mouseplay.

Texture2D SpriteTexture;
float4x4 MatrixTransform;

// how big the screen is, in pixels of the game
float2 Size;

// the edge: left, top, right and bottom, in pixels
float4 Box;

// how wide the glow is, from the edge out to either side, in pixels
float Wide;

// x: how far round the dashes have gone, in pixels, + clockwise; y: how far apart they are; z: 1 clockwise, -1 not
float4 Flow;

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
	output.Position = mul(position, MatrixTransform);
	output.Color = color;
	output.TextureCoordinates = texCoord;
	return output;
}

float4 MainPS(VertexShaderOutput input) : COLOR
{
	// whole pixels, so that it is as blocky as the rest of the game
	float2 px = floor(input.TextureCoordinates * Size) + 0.5;

	float2 mid = (Box.xy + Box.zw) * 0.5;
	float2 halfSize = (Box.zw - Box.xy) * 0.5;
	float2 from = px - mid;
	float2 q = abs(from) - halfSize;
	float edge = abs(length(max(q, 0.0)) + min(max(q.x, q.y), 0.0));
	float glow = saturate(1.0 - edge / Wide);
	glow = glow * glow;

	// how far round the edge the pixel is, clockwise from the top left: by the side that it is nearest to
	float w = halfSize.x * 2.0;
	float h = halfSize.y * 2.0;
	float onTop = px.x - Box.x;
	float onRight = w + (px.y - Box.y);
	float onBottom = w + h + (Box.z - px.x);
	float onLeft = 2.0 * w + h + (Box.w - px.y);
	float across = (from.y < 0.0) ? onTop : onBottom;
	float down = (from.x > 0.0) ? onRight : onLeft;
	float around = (q.y > q.x) ? across : down;

	// each dash is brightest at its front and fades behind it, so that a still picture shows which way they go
	float dash = frac((around - Flow.x) / Flow.y);
	if (Flow.z < 0.0) dash = 1.0 - dash;
	dash = dash * dash * dash;
	float lit = glow * (0.7 + 0.3 * dash);

	return float4(input.Color.rgb, input.Color.a * lit);
}

technique SpriteDrawing
{
	pass P0
	{
		VertexShader = compile VS_SHADERMODEL SpriteVertexShader();
		PixelShader = compile PS_SHADERMODEL MainPS();
	}
};
