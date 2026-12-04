#if OPENGL
	#define SV_POSITION POSITION
	#define VS_SHADERMODEL vs_3_0
	#define PS_SHADERMODEL ps_3_0
#else
	#define VS_SHADERMODEL vs_4_0_level_9_1
	#define PS_SHADERMODEL ps_4_0_level_9_1
#endif

// THE RING UNDER THE MOUSE: a circle inside the cell that the mouse is over, so that it is clear where a click goes.
// its line is as crisp as the cursor's square: a pixel of the screen thick, worked out from how fast the coordinates
// change, the way that CursorEffect.fx does it. it squashes and stretches the way that it moves, and gets smaller while
// a fish under it is held. while a click there would keep the streak bonus, it glows and is filled, softly, in steps
// with a checkerboard between them, in the pixels of the world. see fish_headers_mouseplay.

Texture2D SpriteTexture;
float4x4 MatrixTransform;

// the game sets these on every frame:
//   Ring.x   the radius of the circle, in pixels of the world
//   Ring.y   how much it glows and is filled, from 0 to 1
//   Ring.z   the time, in seconds, for the glow to breathe
//   Ring.w   how thick the line is, in pixels of the screen
//   Shape.x  how much it stretches the way that it moves: 0 is round, .3 is a third longer and a third narrower
//   Shape.yz the way that it moves, as a direction of length 1
//   Shape.w  how big it is, for the focus: 1 is its own size
//   Size     how big the sprite is, in pixels of the world
float4 Ring;
float4 Shape;
float2 Size;

// how far the glow reaches from the circle, in pixels of the world, and how bright it is at the circle; and the fill
#define GLOW_REACH 5.0
#define GLOW_BRIGHT 0.5
#define FILL_BRIGHT 0.22
#define STEPS 4.0
#define GLOW_COLOR float3(0.86, 0.95, 1.0)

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

// how far a point is from the middle, in the circle's own shape: stretched along the way that it moves, squeezed across
float shaped(float2 from)
{
	float2 dir = Shape.yz;
	float stretch = 1.0 + Shape.x;
	float along = dot(from, dir) / stretch;
	float across = dot(from, float2(-dir.y, dir.x)) * stretch;
	return length(float2(along, across));
}

float4 MainPS(VertexShaderOutput input) : COLOR
{
	float2 size = max(Size, 1.0);
	float2 uv = input.TextureCoordinates;
	float radius = Ring.x * Shape.w;

	// the line, a pixel of the screen thick. how many pixels of the screen there are to a pixel of the world comes
	// from how fast the coordinates change from one pixel of the screen to the next.
	float2 world = uv * size - size * .5;
	float screenPerWorld = 1.0 / max(fwidth(world.x), .0001);
	float off = abs(shaped(world) - radius) * screenPerWorld;
	float stroke = step(off, Ring.w * .5 + .25);

	// the glow and the fill, in the pixels of the world
	float2 pixel = floor(uv * size);
	float2 from = pixel + .5 - size * .5;
	float d = shaped(from);
	float breathe = 0.8 + 0.2 * sin(Ring.z * 3.0);
	float glow = saturate(1.0 - abs(d - radius) / GLOW_REACH) * GLOW_BRIGHT * breathe;
	float fill = step(d, radius) * FILL_BRIGHT * (0.85 + 0.15 * breathe);
	float soft = max(glow, fill) * saturate(Ring.y);
	float checker = frac((pixel.x + pixel.y) * .5) * 2.0;
	soft = saturate(floor(soft * STEPS + checker * .5) / STEPS);

	float4 under = float4(GLOW_COLOR, soft * input.Color.a);
	return lerp(under, input.Color, stroke);
}

technique SpriteDrawing
{
	pass P0
	{
		VertexShader = compile VS_SHADERMODEL SpriteVertexShader();
		PixelShader = compile PS_SHADERMODEL MainPS();
	}
};
