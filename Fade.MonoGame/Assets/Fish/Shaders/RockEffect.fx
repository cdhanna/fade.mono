#if OPENGL
	#define SV_POSITION POSITION
	#define VS_SHADERMODEL vs_3_0
	#define PS_SHADERMODEL ps_3_0
#else
	#define VS_SHADERMODEL vs_4_0_level_9_1
	#define PS_SHADERMODEL ps_4_0_level_9_1
#endif

// THE ROCKS OF A LESSON (Chris, 2026-11-22: "a procedural rock generation shader instead of a picture, so they are
// all varied a bit"). a cell of a lesson's board that holds a rock is drawn with this in place of FishEffect, and
// the picture of the sprite is not looked at: the rock is made up here, on the 32 pixel grid of the new art, from a
// seed. no two seeds make the same rock: how many sides it has and how far out each corner is, how flat it sits,
// its color, its speckles and whether it has a crack. see ROCKS in fish_headers_lesson.
//
// it takes the same texcoords that FishEffect does, so frame_fish_fx feeds it the same way, except:
//   texcoord1.z  the seed, which is the number of its cell. a rock that moves to another cell looks different.
//   texcoord1.w  the size of the sprite in pixels. the quad grows by this much, as FishEffect's does.
//   texcoord2.xy how far to push it out of its place, in pixels.
//   texcoord2.z  how much bigger to draw it. 0 is its own size.
//   texcoord2.w  FishEffect's flags and brightness. only the brightness is used.
// the tilt (texcoord1.xy) is left out: a rock does not turn like a card.

float4x4 MatrixTransform;

// THE NIGHT, as FishEffect has it. x is how much it is night. a rock does not glow, it only gets dimmer.
float2 Night;
#define NIGHT_BODY float3(0.52, 0.57, 0.70)

// the grid of the new art, and the color of its thick line. see THE THICK LINE in FishEffect.
#define FINE_PIXELS 32.0
#define THICK_LINE_COLOR float3(14.0 / 255.0, 22.0 / 255.0, 44.0 / 255.0)
#define LINE_WIDE 2.0

// how big a rock is, from its middle to its corners, in pixels of the art, and how much that changes from one to the next
#define ROCK_SIZE 10.0
#define ROCK_SIZE_MORE 2.0
// how far each corner can be in or out of that, as a part of it
#define ROCK_LUMPY 0.22
// it sits this many pixels below the middle of its cell, and is this much wider than it is tall, at the least and most
#define ROCK_SINK 1.5
#define ROCK_FLAT_LOW 1.05
#define ROCK_FLAT_HIGH 1.35

// the light comes from the top left, as it does on the art
#define LIGHT float3(-0.55, -0.7, 0.55)

// the two colors a rock is between: a cold blue grey and a warm one
#define STONE_COLD float3(0.47, 0.51, 0.60)
#define STONE_WARM float3(0.58, 0.53, 0.47)

#define QUAD_GROW 2.0

struct VertexShaderOutput
{
	float4 Position : SV_POSITION;
	float4 Color : COLOR0;
	// where the pixel is on the quad. the rock's cell fills -.5 to .5.
	float2 Quad : TEXCOORD0;
	// x the seed, y how much brighter to draw it
	float4 Seed : TEXCOORD1;
};

VertexShaderOutput SpriteVertexShader(	float4 position	: POSITION0,
								float4 color	: COLOR0,
								float2 texCoord	: TEXCOORD0,
								float4 custom   : TEXCOORD1,
								float4 custom2  : TEXCOORD2)
{
	VertexShaderOutput output;
	float2 corner = texCoord - .5;

	// the same as FishEffect: the corners are pushed out to make room, and the push lands on whole pixels
	float grow = (QUAD_GROW - 1.0) * step(.5, custom.w);
	float lift = 1.0 + max(custom2.z, -0.9) * step(.5, custom.w);
	position.xy += corner * custom.w * ((1.0 + grow) * lift - 1.0);
	position.xy += floor(custom2.xy + .5);
	output.Quad = corner * (1.0 + grow);

	// the brightness is what is left of texcoord2.w once FishEffect's flags are taken off it
	float w = custom2.w;
	w -= 4000.0 * step(3500.0, w);
	w -= 2000.0 * step(1500.0, w);
	w -= 1000.0 * step(500.0, w);
	w -= 200.0 * step(150.0, w);
	w -= 100.0 * step(50.0, w);
	w -= 10.0 * step(5.0, w);
	output.Seed = float4(custom.z, max(w, 0.0), 0, 0);

	output.Position = mul(position, MatrixTransform);
	output.Color = color;
	return output;
}

// a number from 0 to 1 that is different for every spot
float hash(float2 p)
{
	float3 p3 = frac(float3(p.x, p.y, p.x) * 0.1031);
	p3 += dot(p3, p3.yzx + 33.33);
	return frac((p3.x + p3.y) * p3.z);
}

// how far out the rock goes, in pixels of the art, toward this angle. it has some corners, each at its own
// distance, and the edge is straight between them, so it is a stone with faces and not a blob.
float edgeAt(float ang, float seed, float sides, float size)
{
	float turn = ang / 6.2832 * sides;
	float k = floor(turn);
	float t = turn - k;
	float a = 1.0 + ROCK_LUMPY * (hash(float2(seed, fmod(k + sides, sides))) * 2.0 - 1.0);
	float b = 1.0 + ROCK_LUMPY * (hash(float2(seed, fmod(k + 1.0 + sides, sides))) * 2.0 - 1.0);
	// a straight line between the two corners, which pulls in toward the middle of the face
	float halfAng = 3.14159 / sides;
	float flat = cos(halfAng) / cos((t - 0.5) * 2.0 * halfAng);
	return size * lerp(a, b, t) * flat;
}

float4 MainPS(VertexShaderOutput input) : COLOR
{
	float seed = input.Seed.x * 7.13 + 3.7;
	float r1 = hash(float2(seed, 1.7));
	float r2 = hash(float2(seed, 9.2));
	float r3 = hash(float2(seed, 4.4));
	float r4 = hash(float2(seed, 6.1));

	// the pixel of the art that this is, from the middle of the rock
	float2 px = floor((input.Quad + 0.5) * FINE_PIXELS);
	float2 q = px + 0.5 - FINE_PIXELS * 0.5;
	q.y -= ROCK_SINK;
	float flatness = lerp(ROCK_FLAT_LOW, ROCK_FLAT_HIGH, r1);
	float2 shape = float2(q.x, q.y * flatness);

	float sides = floor(lerp(6.0, 9.99, r2));
	float spin = r3 * 6.2832;
	float ang = atan2(shape.y, shape.x) + 3.14159 + spin;
	ang = ang - 6.2832 * floor(ang / 6.2832);
	float size = ROCK_SIZE + ROCK_SIZE_MORE * r4;
	float edge = edgeAt(ang, seed, sides, size);
	float d = length(shape);

	float inside = step(d, edge);
	float lined = step(d, edge + LINE_WIDE) * (1.0 - inside);

	// lit as if it were a dome, with each face of it turned a little its own way, so the faces show
	float face = floor(ang / 6.2832 * sides);
	float2 u = shape / max(edge, 0.001);
	float2 tilt = float2(hash(float2(seed + face, 2.3)), hash(float2(seed + face, 5.9))) - 0.5;
	float3 n = normalize(float3(u * 1.1 + tilt * 0.55, sqrt(saturate(1.0 - dot(u, u) * 0.85))));
	float lit = saturate(dot(n, normalize(LIGHT)));

	// in four tones, the way pixel art is shaded, with a checkerboard where one tone meets the next
	float checker = frac((px.x + px.y) * 0.5) * 2.0;
	float tone = floor(lit * 3.6 + checker * 0.35) / 3.0;
	float3 stone = lerp(STONE_COLD, STONE_WARM, hash(float2(seed, 8.8)));
	float3 rgb = stone * lerp(0.45, 1.25, saturate(tone));

	// speckles, darker and lighter, a few of each
	float speck = hash(px + seed * 13.0);
	rgb *= speck > 0.94 ? 0.78 : (speck < 0.04 ? 1.18 : 1.0);

	// half of the rocks have a crack across them, from a point near the middle, that ends before the edge
	float crackAng = hash(float2(seed, 3.3)) * 3.14159;
	float2 crackWay = float2(cos(crackAng), sin(crackAng));
	float2 crackFrom = (float2(hash(float2(seed, 7.7)), hash(float2(seed, 1.1))) - 0.5) * 5.0;
	float2 fromCrack = shape - crackFrom;
	float crackSide = abs(dot(fromCrack, float2(-crackWay.y, crackWay.x)) + sin(dot(fromCrack, crackWay) * 0.9) * 0.8);
	float crackAlong = abs(dot(fromCrack, crackWay));
	float crack = step(0.5, hash(float2(seed, 5.5))) * step(crackSide, 0.55) * step(crackAlong, edge * 0.55) * step(d, edge - 1.5);
	rgb = lerp(rgb, stone * 0.38, crack);

	// the night makes it dimmer. a rock never glows.
	rgb *= 1.0 + input.Seed.y;
	rgb *= lerp(float3(1, 1, 1), NIGHT_BODY, saturate(Night.x));

	float3 color = lerp(rgb, THICK_LINE_COLOR, lined);
	float alpha = saturate(inside + lined);
	return float4(color, alpha) * input.Color;
}

technique SpriteDrawing
{
	pass P0
	{
		VertexShader = compile VS_SHADERMODEL SpriteVertexShader();
		PixelShader = compile PS_SHADERMODEL MainPS();
	}
};
