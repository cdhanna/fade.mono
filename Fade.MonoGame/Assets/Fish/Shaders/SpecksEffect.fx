#if OPENGL
	#define SV_POSITION POSITION
	#define VS_SHADERMODEL vs_3_0
	#define PS_SHADERMODEL ps_3_0
#else
	#define VS_SHADERMODEL vs_4_0_level_9_1
	#define PS_SHADERMODEL ps_4_0_level_9_1
#endif

// the specks that drift down behind the fish. they used to be part of SeabedEffect.fx, which draws
// everything else that is behind the board. they are a sprite of their own now, so that they can be in
// front of the coral, which is also behind the fish. see ORDER_SPECKS in fish_headers.
// they are only light. a faint one lets nearly all of what is behind it show through.
// the specks that drift in front of the fish are another sprite again, with SnowEffect.fx.
// it is drawn onto one plain sprite that covers the whole screen, so there is no texture.

// the game sets all of these on every frame. a parameter that the game never sets does not keep
// a value that it is given here, so the things that never change are #defines instead.
float Time;      // in seconds
float2 Size;     // how big the screen is, in pixels
float Clock;     // the time that the specks move by, in seconds. it runs faster when the mood is high, so they speed up without jumping.
float Rainbow;   // 0 to 1. the specks turn the colors of the rainbow in a long run of pops, every time more fish pop.
float Mood;      // how long the run of pops that is going on is, from 0 to 1. there are more specks.

// THE TIDE. the specks say what the tide wants next. they sink, the way that they always have, while
// it wants a pull, and they rise while it wants a push. x is how much of the time that the specks
// move by has to be taken back to make them do that, in seconds: the game adds to it, twice as fast
// as the time goes, for as long as they are rising. y is how much they are rising, from 0 to 1.
// see THE DRIFT in fish_headers_tide.
float2 Tide;

// something small that swims along behind the fish, now and then, and the specks glow where it is.
// see THE HINTS in fish_headers. xy is where it is, and zw is where it was a moment ago, both in pixels.
// the specks glow all the way from the one to the other, and a lot less toward where it was, so that
// the glow dies away quickly behind it. that is what says which way it is going.
float4 Glow;
float2 Flow;      // how far the specks that it brings out have drifted the way that it is going, in pixels
float2 GlowPower; // x is how strong it is, from 0 to 1, or more with the "listen" card, and y is how far from it the specks glow, in pixels

// 1 when the player has the "listen" card, and the thing was brought by a big group of fish that
// popped. see LISTEN in fish_headers. it leaves a trail of light behind it, along the way that it came.
float Listen;

// the path that the thing took, for the trail: eight spots, from where it is now to where it was a
// while ago, each as long before the last as the one before. two spots in each of these, xy and then
// zw. the game rounds the corners of the path off, so the line through them bends where the thing turned.
float4 Trail0;
float4 Trail1;
float4 Trail2;
float4 Trail3;

// the trail is a ribbon of light along that path. this is how bright it is where the thing is, and how
// far to either side of the path it reaches there, as a share of how far the specks glow. it gets
// fainter and thinner the further back along the path it is, down to nothing at the far end.
#define TRAIL_BRIGHT 0.5
#define TRAIL_WIDE 0.34

// THE SPARKLES. the cells of a walk that is on its way to being a song glow the way that a hint makes them
// glow, so that the two are seen to be the same. see fish_headers_coralsteps. Spark0 to Spark4 are the middles
// of ten cells, in pixels, two in each, and SparkPow0 to SparkPow2 are how lit each one is, from 0 to 1.
// SparkPow2.z is how lit the cell under the cursor is, and SparkPow2.w is 1 while they are fizzling away.
// SparkCursor is where the cursor is drawn (xy), how far from the middle of a cell its glow reaches (z), and
// how strongly a lit cell glows (w).
float4 Spark0;
float4 Spark1;
float4 Spark2;
float4 Spark3;
float4 Spark4;
float4 SparkPow0;
float4 SparkPow1;
float4 SparkPow2;
float4 SparkCursor;

// where the coral is, so that the specks of a hint can glow more over it. against the rock they are
// hard to see otherwise. this is the same picture that CoralEffect.fx is given: a square for every cell
// of the board that has coral on it. Board is where the board is: xy is its top left corner, in pixels,
// and z is how big a cell is. Cells is how many columns and rows it has.
Texture2D CoralTexture;
sampler2D CoralTextureSampler = sampler_state
{
	Texture = <CoralTexture>;
	MinFilter = Point;
	MagFilter = Point;
	MipFilter = Point;
	AddressU = Clamp;
	AddressV = Clamp;
};
float4 Board;
float2 Cells;

// how many times as much a speck over coral glows, on top of what it does anyway
#define GLOW_OVER_CORAL 3.0

// how much brighter a speck gets when it is right where the thing is. a speck is 0.22 of this color
// to start with, so 2.5 makes it about twelve times as bright.
#define GLOW_SPECKS 2.5

// THE STREAM of THE SPARKLES: how fast its specks run along the walk, in pixels a second, how far apart they are
// along each of its three lanes, how far to either side of the line they can be, in pixels, and how bright they are
#define STREAM_SPEED 14.0
#define STREAM_GAP 7.0
#define STREAM_WIDE 4.0
#define STREAM_BRIGHT 0.9

#define SnowColor   float3(0.620, 0.780, 0.820)

// the sand that the board is over, at the bottom of the screen, is in front of the specks. this is
// the same ridge that SeabedEffect.fx draws, and the numbers have to match the ones there.
#define NearBase  0.945
#define NearRough 26.0
#define CamSway 16.0

// a number from 0 to 1 that is different for every pixel
float hash(float2 p)
{
	float3 p3 = frac(float3(p.x, p.y, p.x) * 0.1031);
	p3 += dot(p3, p3.yzx + 33.33);
	return frac((p3.x + p3.y) * p3.z);
}

// a smooth line of bumps
float noise1(float x, float seed)
{
	float i = floor(x);
	float f = frac(x);
	f = f * f * (3.0 - 2.0 * f);
	return lerp(hash(float2(i, seed)), hash(float2(i + 1.0, seed)), f);
}

// how far down the screen the top of a ridge is
float ground(float x, float base, float rough, float seed)
{
	float n = noise1(x * 0.011, seed) * 0.6 + noise1(x * 0.034, seed + 3.0) * 0.28 + noise1(x * 0.097, seed + 7.0) * 0.12;
	return floor(base * Size.y + (0.5 - n) * rough);
}

// a color of the rainbow. 0 and 1 are both red. it is pale, so that it still looks like a speck of light.
float3 rainbow(float hue)
{
	float3 color = saturate(abs(frac(hue + float3(0.0, 0.6667, 0.3333)) * 6.0 - 3.0) - 1.0);
	return lerp(float3(1.0, 1.0, 1.0), color, 0.7);
}

// specks that drift down and across. the screen is cut into squares, and there is at most one speck
// in each square. this is how bright the speck on this pixel is, or 0 if there is none.
// share is how many of the squares have a speck, from 0 to 1, and size is how big a speck is, in pixels.
float snow(float2 px, float square, float2 speed, float seed, float share, float size)
{
	// the specks do not move in whole pixels. one that is part of the way between two pixels lights
	// up both of them, each by its share, and that is what makes it glide. the current pushes each
	// row a little to one side and back, and further when the mood is high.
	float2 q = px + 0.5 - Clock * speed;
	q.x += sin(Clock * 0.45 + px.y * 0.03 + seed) * (2.5 + 4.0 * Mood);

	// THE TIDE turns them around: they rise while it wants a push
	q.y += Tide.x * speed.y;

	// the speck stays clear of the edges of its square, so that none of it gets cut off
	float2 cell = floor(q / square);
	float2 spot = size + float2(hash(cell + seed), hash(cell + seed + 17.0)) * (square - 2.0 * size);
	float2 away = abs(q - cell * square - spot);
	float hit = saturate(size - away.x) * saturate(size - away.y) * step(hash(cell + seed + 5.0), share);

	float bright = 0.35 + 0.65 * hash(cell + seed + 9.0);
	float twinkle = 0.75 + 0.25 * sin(Time * 1.1 + hash(cell + seed + 3.0) * 40.0);
	return hit * bright * twinkle;
}

// how lit up this pixel is by the thing that is swimming by, from 0 to 1
float glowAt(float2 px)
{
	float2 along = Glow.zw - Glow.xy;
	float back = saturate(dot(px - Glow.xy, along) / max(dot(along, along), 0.001));
	// the lit patch is a square, the shape of a cell, and it is as bright near its edge as in the
	// middle. the fish covers the middle of its cell, so the corners are where the specks show. it
	// stops short at the edge, so that the cells next door stay dark, which is what lets a path
	// that doubles back be read.
	float2 off = abs(px - (Glow.xy + along * back));
	float dist = max(off.x, off.y);
	float edge = max(GlowPower.y, 1.0);
	float close = 1.0 - smoothstep(edge * 0.8, edge, dist);
	return close * (1.0 - back) * (1.0 - back) * clamp(GlowPower.x, 0.0, 4.0);
}

// one piece of the path that the thing took, from a to b, and how much of the trail this pixel gets
// from it, from 0 to 1. piece is which one it is, counting from 0 at the thing itself, out of 7.
// how old the path is where the pixel is nearest to it says how wide and how bright the trail is there,
// and that runs on smoothly from one piece into the next, so the pieces do not show.
float trailPiece(float2 px, float2 a, float2 b, float piece)
{
	float2 along = b - a;
	float back = saturate(dot(px - a, along) / max(dot(along, along), 0.001));
	float dist = length(px - (a + along * back));
	float fresh = saturate(1.0 - (piece + back) / 7.0);
	float wide = max(GlowPower.y * TRAIL_WIDE * (0.25 + 0.75 * fresh), 1.0);
	float close = saturate(1.0 - dist / wide);
	return close * close * fresh;
}

// the trail that the thing leaves behind it with the "listen" card: a soft ribbon of light along the
// path that it took, which bends where it turned. there is nothing in it that flickers or jumps.
float trail(float2 px)
{
	float most = trailPiece(px, Trail0.xy, Trail0.zw, 0.0);
	most = max(most, trailPiece(px, Trail0.zw, Trail1.xy, 1.0));
	most = max(most, trailPiece(px, Trail1.xy, Trail1.zw, 2.0));
	most = max(most, trailPiece(px, Trail1.zw, Trail2.xy, 3.0));
	most = max(most, trailPiece(px, Trail2.xy, Trail2.zw, 4.0));
	most = max(most, trailPiece(px, Trail2.zw, Trail3.xy, 5.0));
	most = max(most, trailPiece(px, Trail3.xy, Trail3.zw, 6.0));
	return most * TRAIL_BRIGHT;
}

// how lit this pixel is by one cell of THE SPARKLES: a square, the shape of a cell, the same as glowAt
float sparkCell(float2 px, float2 at, float p)
{
	float2 off = abs(px - at);
	float dist = max(off.x, off.y);
	float edge = max(SparkCursor.z, 1.0);
	return (1.0 - smoothstep(edge * 0.8, edge, dist)) * p;
}

// THE STREAM of THE SPARKLES: specks that run along the line through the middles of the lit cells, from where the
// walk started to the cursor, so that the path itself can be seen (Chris, 2026-11-21: it should be clear that a path
// has been made). each piece of the line, from a cell to the next, is worked out on its own. `along` is how far along
// the whole line the piece starts, so the specks run on from one piece into the next without a jump. a step around
// the edge of the board, in a zen game, has no specks.
float streamPiece(float2 px, float2 a, float2 b, float pa, float pb, inout float along)
{
	float2 ab = b - a;
	float len = length(ab);
	float from = along;
	along += len;
	float step1 = max(SparkCursor.z, 1.0) * 2.0;
	if (len < 0.5 || len > step1 * 1.5 || pa + pb <= 0.0)
		return 0.0;
	float2 dir = ab / len;
	float2 rel = px + 0.5 - a;
	float t = dot(rel, dir);
	float side = dir.x * rel.y - dir.y * rel.x;
	if (t < 0.0 || t > len || abs(side) > STREAM_WIDE + 2.0)
		return 0.0;

	// a few lanes of specks, each a little faster than the last. a speck has a slot of the lane of its own, and a
	// place in it, and a way to one side of the line, that are its own. it glides from pixel to pixel.
	float most = 0.0;
	for (int lane = 0; lane < 3; lane++)
	{
		float u = from + t - Time * STREAM_SPEED * (1.0 + 0.3 * lane) - lane * 2.7;
		float k = floor(u / STREAM_GAP);
		float2 seed = float2(k, lane * 37.0 + 5.0);
		float mid = k * STREAM_GAP + STREAM_GAP * (0.3 + 0.4 * hash(seed));
		float off = (hash(seed + 11.0) - 0.5) * 2.0 * STREAM_WIDE * (0.4 + 0.6 * lane / 2.0);
		float hit = saturate(1.0 - abs(u - mid)) * saturate(1.0 - abs(side - off));
		most = max(most, hit * (0.55 + 0.45 * hash(seed + 23.0)));
	}
	return most * lerp(pa, pb, t / len);
}

float stream(float2 px)
{
	float along = 0.0;
	float most = streamPiece(px, Spark0.xy, Spark0.zw, SparkPow0.x, SparkPow0.y, along);
	most = max(most, streamPiece(px, Spark0.zw, Spark1.xy, SparkPow0.y, SparkPow0.z, along));
	most = max(most, streamPiece(px, Spark1.xy, Spark1.zw, SparkPow0.z, SparkPow0.w, along));
	most = max(most, streamPiece(px, Spark1.zw, Spark2.xy, SparkPow0.w, SparkPow1.x, along));
	most = max(most, streamPiece(px, Spark2.xy, Spark2.zw, SparkPow1.x, SparkPow1.y, along));
	most = max(most, streamPiece(px, Spark2.zw, Spark3.xy, SparkPow1.y, SparkPow1.z, along));
	most = max(most, streamPiece(px, Spark3.xy, Spark3.zw, SparkPow1.z, SparkPow1.w, along));
	most = max(most, streamPiece(px, Spark3.zw, Spark4.xy, SparkPow1.w, SparkPow2.x, along));
	most = max(most, streamPiece(px, Spark4.xy, Spark4.zw, SparkPow2.x, SparkPow2.y, along));
	// while they fizzle away, the specks flicker out, the same as the glow
	float crackle = step(hash(floor(px / 3.0) + floor(Time * 14.0) * 1.7), 0.15 + 0.85 * most);
	return most * lerp(1.0, crackle, SparkPow2.w) * SparkCursor.w;
}

// how lit this pixel is by THE SPARKLES, as strong as the glow of a hint is. while they fizzle away, more and
// more of the little patches of them go dark, and flicker, as they fade.
float sparkles(float2 px)
{
	float most = sparkCell(px, Spark0.xy, SparkPow0.x);
	most = max(most, sparkCell(px, Spark0.zw, SparkPow0.y));
	most = max(most, sparkCell(px, Spark1.xy, SparkPow0.z));
	most = max(most, sparkCell(px, Spark1.zw, SparkPow0.w));
	most = max(most, sparkCell(px, Spark2.xy, SparkPow1.x));
	most = max(most, sparkCell(px, Spark2.zw, SparkPow1.y));
	most = max(most, sparkCell(px, Spark3.xy, SparkPow1.z));
	most = max(most, sparkCell(px, Spark3.zw, SparkPow1.w));
	most = max(most, sparkCell(px, Spark4.xy, SparkPow2.x));
	most = max(most, sparkCell(px, Spark4.zw, SparkPow2.y));
	most = max(most, sparkCell(px, SparkCursor.xy, SparkPow2.z));
	float crackle = step(hash(floor(px / 3.0) + floor(Time * 14.0) * 1.7), 0.15 + 0.85 * most);
	return most * lerp(1.0, crackle, SparkPow2.w) * SparkCursor.w;
}

// 1 if the cell of the board that this pixel is in has coral on it, and less while the coral is growing in
float coralUnder(float2 px)
{
	float2 cell = floor((px + 0.5 - Board.xy) / max(Board.z, 1.0));
	float onBoard = step(0.0, cell.x) * step(0.0, cell.y) * step(cell.x, Cells.x - 1.0) * step(cell.y, Cells.y - 1.0);
	float2 at = (Board.xy + (cell + 0.5) * Board.z) / Size;
	return tex2D(CoralTextureSampler, at).r * onBoard;
}

float4 MainPS(float2 uv : TEXCOORD0) : COLOR0
{
	// whole pixels, so that everything is as blocky as the rest of the game
	float2 px = floor(uv * Size);

	// specks, far away
	float specks = snow(px, 19.0, float2(1.5, 3.0), 40.0, 0.7 + 0.3 * Mood, 1.0) * 0.5 + snow(px, 31.0, float2(3.0, 6.0), 80.0, 0.7 + 0.3 * Mood, 1.0 + 0.4 * Mood);

	// when the mood is high there are more of them, and the new ones cross the others the other way
	specks += snow(px, 23.0, float2(-2.5, 4.5), 160.0, Mood, 1.0) * Mood;
	specks *= 1.0 + 0.8 * Mood;

	// when the specks are rainbows, the colors run across the screen in slanted bands, and they are brighter
	float3 color = lerp(SnowColor, rainbow(px.x * 0.0045 + px.y * 0.0030 - Time * 0.12), Rainbow);
	float bright = lerp(0.22, 0.6, Rainbow) * specks;

	// where something is swimming by, the specks that are drifting through there glow. nothing is
	// added: no more specks, and no light in the water. it is only the ones that were there anyway.
	// they are whiter as well as brighter.
	float glow = glowAt(px);

	// and so do the specks of a walk that is on its way to being a song, the same way. see THE SPARKLES.
	// a lit cell glows the way that a hint does as it passes, more softly. and since the specks that drift
	// through it come and go, it keeps a few faint ones of its own that stay where they are and breathe
	// slowly, so the whole of the trail shows for as long as the walk lasts (Chris, 2026-11-21: softer,
	// and they should stick around for the full trail; a busy scatter of them was too much)
	// the specks of its own flow along the walk, from where it started to the cursor, and round its corners
	// (Chris, 2026-11-21: they should look to flow along the path)
	float spark = sparkles(px);
	float hint = glow;
	glow += spark;
	float streamed = stream(px);
	bright += streamed * STREAM_BRIGHT;
	glow += streamed;

	// and the hint brings out a few more of its own, only where it is. they drift the way that it is going.
	specks += snow(px - Flow, 11.0, float2(0.5, 1.0), 300.0, 0.4, 1.0) * saturate(hint) * 0.6;
	bright += specks * glow * GLOW_SPECKS * (1.0 + GLOW_OVER_CORAL * coralUnder(px));

	// with the "listen" card, the thing leaves a trail of light behind it, along the path that it took.
	// it fades the further back along the path it is. the trail is white, like the glow.
	float lit = trail(px) * saturate(GlowPower.x) * Listen;
	bright += lit;
	color = lerp(color, float3(1.0, 1.0, 1.0), saturate(lit * 2.0));
	color = lerp(color, float3(1.0, 1.0, 1.0), saturate(glow) * 0.45);

	// the sand at the bottom of the screen is in front of them
	float sway = sin(Time * 0.07) * CamSway * 0.6 + sin(Time * 0.031 + 1.0) * CamSway * 0.4;
	float nearTop = ground(px.x + floor(sway) + 700.0, NearBase, NearRough, 37.0);
	bright *= 1.0 - step(nearTop, px.y);

	// a speck is light, so how bright it is is how much of it there is over what is behind it
	return float4(color, saturate(bright));
}

technique SpriteDrawing
{
	pass P0
	{
		PixelShader = compile PS_SHADERMODEL MainPS();
	}
};
