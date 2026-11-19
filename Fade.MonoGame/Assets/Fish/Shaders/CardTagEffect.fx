#if OPENGL
	#define SV_POSITION POSITION
	#define VS_SHADERMODEL vs_3_0
	#define PS_SHADERMODEL ps_3_0
#else
	#define VS_SHADERMODEL vs_4_0_level_9_1
	#define PS_SHADERMODEL ps_4_0_level_9_1
#endif

// THE NAME TAG of a card bubble (see fish_headers_cardbubble). a little tab with rounded corners under the
// bubble, with a point on its top that points up at the bubble. it is filled with the color of the sprite,
// and its edge is a paler line of the same color, one pixel wide. everything is measured in pixels, so that
// it stays crisp at the size it is drawn.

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

	// x and y are the size of the sprite in pixels. z is how tall the point is, in pixels, which is the top
	// of the sprite. w is how wide the point is at its base, from its middle to each side, in pixels: 0 and
	// there is no point, and the tab is only the tab under where the point would be.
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

float4 MainPS(VertexShaderOutput input) : COLOR
{
	float2 size = max(input.Custom.xy, float2(1, 1));
	float tip = max(input.Custom.z, 1.0);
	float halfW = input.Custom.w;
	float r = 4;

	// the middle of the pixel, in pixels from the top left
	float2 px = (floor(input.TextureCoordinates * size) + .5);

	// the tab: a box with rounded corners, under the point
	float2 boxMid = float2(size.x * .5, (tip + size.y) * .5);
	float2 boxHalf = float2(size.x * .5, (size.y - tip) * .5);
	float2 q = abs(px - boxMid) - (boxHalf - r);
	float box = length(max(q, 0)) + min(max(q.x, q.y), 0) - r;

	// the point: a triangle, its tip at the top middle, halfW to each side at its base
	float across = abs(px.x - size.x * .5);
	float tri = across - px.y / tip * halfW;
	float inTri = step(tri, 0) * step(px.y, tip + 1) * step(.01, halfW);

	float inside = max(step(box, 0), inTri);

	// the edge: the last pixel of the tab, and of the sides of the point. where the point meets the
	// tab, the tab's top edge is left out, so that the two are one shape.
	float boxEdge = step(box, 0) * step(-1, box);
	float underTip = step(px.y, tip + 1.5) * step(across, halfW - 1);
	boxEdge *= 1 - underTip;
	float triEdge = inTri * step(-1.4, tri);
	float edge = max(boxEdge, triEdge);

	float3 color = lerp(input.Color.rgb, lerp(input.Color.rgb, float3(1, 1, 1), .55), edge);
	float alpha = inside * lerp(input.Color.a, min(1, input.Color.a * 1.3), edge);
	return float4(color, alpha);
}

technique SpriteDrawing
{
	pass P0
	{
		VertexShader = compile VS_SHADERMODEL SpriteVertexShader();
		PixelShader = compile PS_SHADERMODEL MainPS();
	}
};
