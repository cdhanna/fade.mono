#if OPENGL
	#define SV_POSITION POSITION
	#define VS_SHADERMODEL vs_3_0
	#define PS_SHADERMODEL ps_3_0
#else
	#define VS_SHADERMODEL vs_4_0_level_9_1
	#define PS_SHADERMODEL ps_4_0_level_9_1
#endif

// THE WALLS OF THE ROOM in space (see THE ROOM in fish_headers_space), drawn in the ink of the squid (InkEffect.fx):
// a stroke of the deep, dark blue and violet, that wobbles, with the light running along both of its edges and a
// glow in steps spilling out of it, and a gap in the top wall over the way out. it is one plain sprite, with no
// texture, a margin bigger than the room all around.
//   texcoord1  x the time, in seconds. y how thick the stroke is, in pixels. z and w how big the sprite is.
//   texcoord2  x how wide the margin is, in pixels. y and z how wide and tall the room is. w the middle of the way out,
//              across the room, in pixels.

float4x4 MatrixTransform;

#define DEEP      float3(0.035, 0.025, 0.095)
#define THREAD    float3(0.30, 0.42, 0.95)
#define EDGE_A    float3(0.45, 0.92, 1.00)
#define EDGE_B    float3(0.78, 0.52, 1.00)
#define HALO_A    float3(0.16, 0.48, 1.00)
#define HALO_B    float3(0.50, 0.26, 1.00)
#define GLOW_REACH 0.30
#define GLOW_STEPS 6.0
#define GLOW_BRIGHT 0.55

struct VertexShaderOutput
{
	float4 Position : SV_POSITION;
	float4 Color : COLOR0;
	float2 Quad : TEXCOORD0;
	float4 Info : TEXCOORD1;
	float4 Room : TEXCOORD2;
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
	output.Room = custom2;
	return output;
}

float4 MainPS(VertexShaderOutput input) : COLOR
{
	float time = input.Info.x;
	float thick = input.Info.y;
	float2 size = max(input.Info.zw, 1.0);
	float2 px = floor(input.Quad * size) + .5;
	float margin = input.Room.x;
	float2 room = input.Room.yz;
	float gapX = input.Room.w + margin;
	float gapHalf = room.x / 14.0;

	// how far the pixel is from the line of the walls: the edge of the room, as a rectangle
	float2 mid = margin + room * .5;
	float2 q = abs(px - mid) - room * .5;
	float sd = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0);

	// how far along the walls it is, for the wobble, which creeps along them
	float along = px.x + px.y;
	float wobble = sin(along * .21 + time * 1.3) * .9 + sin(along * .07 - time * .8) * 1.1;
	float halfW = thick * .5 + wobble * .45;
	float d = abs(sd) - halfW;

	// THE WAY OUT: the stroke of the top wall swells up into a round mouth over the gap, and the inside of the mouth
	// is the deep, with stars turning in it, the way that the squid's ink is a window onto it. so the wall and the way
	// out are one stroke of ink, with no seam.
	float2 mouthAt = float2(gapX, margin);
	float mouthR = gapHalf + 6.0;
	float mouthD = length(px - mouthAt);
	float nearTop = step(px.y, margin + room.y * .3);
	// no wall across the mouth itself
	if (nearTop > .5 && abs(px.x - gapX) < mouthR) d = 99.0;
	// the ring of the mouth, over the line of the wall
	if (px.y <= margin + 1.0)
	{
		float ringD = abs(mouthD - mouthR) - halfW;
		d = min(d, ringD);
	}
	float inMouth = step(px.y, margin) * step(mouthD, mouthR - halfW);

	float swing = .5 + .5 * sin(along * .03 + time * 1.6);
	float runner = pow(.5 + .5 * sin(along * .05 - time * 3.0), 10.0);
	float checker = frac((floor(px.x) + floor(px.y)) * .5) * 2.0;

	if (inMouth > .5 && d > 0.0)
	{
		// the deep, inside the mouth: a swirl of dust, and stars, turning slowly
		float2 from = px - mouthAt;
		float ang = atan2(from.y, from.x) + time * .5 + mouthD * .12;
		float swirl = .5 + .5 * sin(ang * 3.0);
		float3 deep = DEEP + lerp(HALO_B, HALO_A, swirl) * swirl * .22 * saturate(1.0 - mouthD / mouthR);
		float2 starAt = floor(float2(cos(ang), sin(ang)) * mouthD + 50.0);
		float starOn = step(.93, frac(sin(dot(starAt, float2(12.9898, 78.233))) * 43758.5453));
		deep = lerp(deep, float3(1.0, .95, .86), starOn * .8);
		return float4(deep, 1.0) * input.Color;
	}
	if (d <= 0.0)
	{
		// the stroke: the deep, with a slow cloud of blue through it, and the light along its edges
		float cloud = .5 + .5 * sin(px.x * .09 + time * .4 + sin(px.y * .11 - time * .3) * 1.7);
		float3 color = lerp(DEEP, THREAD, cloud * cloud * .35);
		float3 edge = lerp(EDGE_A, EDGE_B, swing) * (1.0 + runner * .8);
		color = lerp(color, edge, step(-1.0, d));
		return float4(color, 1.0) * input.Color;
	}

	// the glow, in steps, with a checkerboard between them
	float glow = exp(-d * GLOW_REACH) * GLOW_BRIGHT;
	float glowStep = saturate(floor(glow * GLOW_STEPS + checker * .5) / GLOW_STEPS);
	return float4(lerp(HALO_A, HALO_B, swing), glowStep) * input.Color;
}

technique SpriteDrawing
{
	pass P0
	{
		VertexShader = compile VS_SHADERMODEL SpriteVertexShader();
		PixelShader = compile PS_SHADERMODEL MainPS();
	}
};
