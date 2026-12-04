#if OPENGL
	#define SV_POSITION POSITION
	#define VS_SHADERMODEL vs_3_0
	#define PS_SHADERMODEL ps_3_0
#else
	#define VS_SHADERMODEL vs_4_0_level_9_1
	#define PS_SHADERMODEL ps_4_0_level_9_1
#endif

// THE ROUND CURSOR (Chris, 2026-12-03): CursorEffect.fx, with a circle in place of the square, like the ring under the
// mouse. CURSOR_ROUND in fish_headers_mouseplay picks it.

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

	// rgb is the color of the outline, and a is how thick the outline is in pixels.
	float4 Custom : TEXCOORD1;
};

VertexShaderOutput SpriteVertexShader(	float4 position	: POSITION0,
								float4 color	: COLOR0,
								float2 texCoord	: TEXCOORD0,
								float4 custom   : TEXCOORD1)
{
	VertexShaderOutput output;

	// the corners of the square land on whole pixels. the square is centered on its spot, so when it
	// is an odd number of pixels wide its edges would fall halfway through a pixel, and then the
	// outline shows on two of its sides and is hit and miss on the other two.
	position.xy = floor(position.xy + .5);

	output.Position = mul(position, MatrixTransform);
	output.Color = color;
	output.TextureCoordinates = texCoord;
	output.Custom = custom;
	return output;
}

float4 MainPS(VertexShaderOutput input) : COLOR
{
	// how far this pixel is in from the edge of the circle, in pixels of the screen. the circle touches the sides of the
	// sprite, so a sprite that is stretched is an ellipse, and a sprite that is a cell is a circle a little bigger than the
	// ring under the mouse. the size of a pixel comes from how fast the coordinates change, as for the square.
	float2 uv = input.TextureCoordinates;
	float2 perPixel = max(fwidth(uv), .0001);
	float2 fromMiddle = (uv - .5) / perPixel;
	float2 radius = .5 / perPixel;
	float along = length(fromMiddle / radius);
	float fromEdge = (1.0 - along) * min(radius.x, radius.y);

	// outside of it, nothing. the outline is a pixel or two in from the edge, the way that the square's is.
	float inside = step(0.0, fromEdge);
	// a little more than the square takes: a curve crosses the pixels at a slant, and the square's cut off left gaps in it
	float outline = step(fromEdge, input.Custom.a + .2) * inside;
	float4 fill = input.Color * inside;
	float4 edge = float4(input.Custom.rgb, 1);
	return lerp(fill, edge, outline);
}

technique SpriteDrawing
{
	pass P0
	{
		VertexShader = compile VS_SHADERMODEL SpriteVertexShader();
		PixelShader = compile PS_SHADERMODEL MainPS();
	}
};
