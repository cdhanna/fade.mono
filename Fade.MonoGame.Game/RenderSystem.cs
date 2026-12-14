using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content.Pipeline.Extra;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Graphics.Fade;
using SpriteBatch = Microsoft.Xna.Framework.Graphics.Fade.SpriteBatch;

namespace Fade.MonoGame.Core;


public class RenderOutput
{
    public int id;

    /// <summary>
    /// True once this output was drawn with nothing visible on it (cleared, or never drawn to), so that it can be
    /// passed over while it stays empty. See <see cref="RenderSystem.skipEmptyOutputs"/>.
    /// </summary>
    public bool emptyDrawn;

    /// <summary>
    /// When this output is drawn, against the others: lower first, and outputs with the same
    /// order in the order they were made. Set by <c>set render target order</c>; 0 until then.
    /// </summary>
    public int order;

    /// <summary>
    /// How many pixels of its targets one pixel of the game is drawn with, or 0 for
    /// <see cref="RenderSystem.renderScale"/>, like every other output. Set by
    /// <c>set render target scale</c>, which also makes the targets at that size.
    /// </summary>
    public int scale;

    /// <summary>
    /// The camera this output views the world through, or 0 for none. The association lives on
    /// the output rather than on each binding because every binding in an MRT set is filled by
    /// the same draw call through one vertex transform -- a per-binding camera is not merely
    /// undesirable, it is unimplementable.
    /// </summary>
    public int cameraId;

    /// <summary>
    /// How this output's sprites blend with what is already in the target.
    ///
    /// Per output rather than per sprite because blending is a property of the batch: every
    /// sprite on a light-accumulation target wants Additive, and letting individual sprites
    /// disagree would fragment the batch for no gain. Defaults to NonPremultiplied, which is
    /// what every output did before this field existed.
    /// </summary>
    public BlendState blendState;

    /// <summary>
    /// The mode <c>set render target blend</c> was last given, kept so a later per-attachment
    /// override can rebuild <see cref="blendState"/> around it. The built state cannot be
    /// interrogated for this: BlendState.Additive and friends are shared singletons.
    /// </summary>
    public int blendMode;

    /// <summary>
    /// Per-attachment blend mode overrides, or null when every attachment shares
    /// <see cref="blendMode"/>. An entry of -1 means "no override, use the output's mode".
    ///
    /// Null rather than an array of -1 so the common case builds no independent blend state at
    /// all, and so an output that never asks for one keeps the shared BlendState singletons.
    /// </summary>
    public int[] attachmentBlendModes;

    /// <summary>
    /// The depth-stencil state this output draws with, or 0 for the sprite batch's default
    /// (DepthStencilState.None).
    ///
    /// An ID rather than the state object, deliberately: the state is resolved fresh each
    /// frame, so editing it after associating it with an output takes effect. Holding the
    /// object would freeze whatever it looked like at the moment of association.
    /// </summary>
    public int depthStencilId;

    /// <summary>
    /// The rasterizer state this output draws with, or 0 for the sprite batch's default
    /// (RasterizerState.CullCounterClockwise). ID rather than object, for the same reason as
    /// <see cref="depthStencilId"/>.
    /// </summary>
    public int rasterizerId;

    public RenderTarget2D[] targets;
    public int[] bindingTextureIds;
    
    // public RenderTarget2D target;
    // public int targetTextureId; // is there a reserved texture id? 
    public Color clearColor;
    public bool clearTarget;

    public bool spritesOrderDirty;
    // public List<int> orderedSpriteIds = new List<int>();
    // public List<int> orderedTextIds = new List<int>();
    public List<RenderOutputItem> orderedItems = new List<RenderOutputItem>();
}

public static class RenderOutputItemExtensions
{
    public static void RemoveSprite(this List<RenderOutputItem> self, int spriteIndex)
    {
        for (var i = self.Count - 1; i >= 0; i--)
        {
            if (self[i].type == RenderOutputItem.TYPE_SPRITE && self[i].index == spriteIndex)
            {
                self.RemoveAt(i);
            }
        }  
    } 
    public static void RemoveText(this List<RenderOutputItem> self, int textIndex)
    {
        for (var i = self.Count - 1; i >= 0; i--)
        {
            if (self[i].type == RenderOutputItem.TYPE_TEXT && self[i].index == textIndex)
            {
                self.RemoveAt(i);
            }
        }  
    } 
    public static void AddSprite(this List<RenderOutputItem> self, int spriteIndex) => self.Add(new RenderOutputItem
    {
        index = spriteIndex, type = RenderOutputItem.TYPE_SPRITE
    });
    public static void AddText(this List<RenderOutputItem> self, int textIndex) => self.Add(new RenderOutputItem
    {
        index = textIndex, type = RenderOutputItem.TYPE_TEXT
    });
}

[DebuggerDisplay("{(type == 1 ? \"SPRITE\" : \"TEXT\")} - {index}")]
public struct RenderOutputItem
{
    public const byte TYPE_SPRITE = 1;
    public const byte TYPE_TEXT = 2;
    
    public int index;
    public byte type;
}


public struct RuntimeEffect
{
    public int id;
    public WatchedAsset<Effect> watchedEffect;
    public Effect effect => watchedEffect.Asset;
    public string filePath;
    // TODO: could I somehow recompile on file change?
}


public static class RenderSystem
{
    public static Color backgroundColor = Color.CornflowerBlue;

    public static RenderTarget2D mainBuffer;
    public static Vector2 mainBufferPosition;

    /// <summary>
    /// How many window pixels one pixel of the game takes up. A pixel of the GAME, the ones of
    /// `set render size`, not a pixel of <see cref="mainBuffer"/>: with a <see cref="renderScale"/>
    /// the buffer has more pixels than the game does, and everything that turns the window into
    /// game coordinates (the mouse, the shake, the gizmos) wants the game's.
    /// </summary>
    public static float mainBufferScale;

    /// <summary>
    /// The size of the game in its own pixels, as `set render size` gave it. <see cref="mainBuffer"/>
    /// is this times <see cref="renderScale"/>.
    /// </summary>
    public static int renderWidth, renderHeight;

    /// <summary>
    /// How many pixels of the main buffer, and of every render target, one pixel of the game is
    /// drawn with. Set by `set render scale`.
    ///
    /// The game keeps its coordinates; only the pictures get more pixels. A sprite that is 16
    /// across is still 16 across, but at a scale of 2 it is drawn with 32 pixels, so a 32 pixel
    /// picture squeezed into it keeps all of its pixels instead of losing every other one, and
    /// text that is drawn smaller than its font was made is drawn half as much smaller.
    /// </summary>
    public static int renderScale = 1;

    /// <summary>
    /// How the picture is sampled on its way to the window. Set by `set screen sampling`:
    /// SCREEN_SAMPLING_DEFAULT (hard pixels, but smoothed when a screen effect buffer is
    /// stretched by a fraction), _POINT (always hard pixels), _LINEAR (always smoothed), or
    /// _AUTO (smoothed while the picture is shrunk to fit, hard pixels when it is not).
    /// </summary>
    public static int screenSampling = SCREEN_SAMPLING_DEFAULT;
    public const int SCREEN_SAMPLING_DEFAULT = 0;
    public const int SCREEN_SAMPLING_POINT = 1;
    public const int SCREEN_SAMPLING_LINEAR = 2;
    public const int SCREEN_SAMPLING_AUTO = 3;

    /// <summary>
    /// The on-screen SIZE of the letterboxed main buffer, in back-buffer pixels.
    ///
    /// Stored rather than re-derived. Callers used to compute it as
    /// <c>backBufferWidth - mainBufferPosition.X * 2</c>, which silently assumes the image is
    /// CENTRED -- true for plain letterboxing, false the moment padding is uneven, and the failure
    /// is every mouse coordinate drifting rather than anything visibly breaking.
    /// </summary>
    public static Vector2 mainBufferSize;

    /// <summary>
    /// Screen-edge padding in back-buffer pixels, kept out of the letterboxed image so panels can
    /// sit beside it. Set by <c>set screen padding</c>.
    /// </summary>
    public static int screenPadLeft, screenPadRight, screenPadTop, screenPadBottom;
    
    public static Vector2 screenShakeOffset;
    public static Vector2 screenShakeOffsetTarget;
    public static float screenShakeMag, screenShakeElastic;

    public static List<RenderOutput> outputs = new List<RenderOutput>();

    /// <summary>
    /// Re-points every output binding that renders into <paramref name="textureId"/> at
    /// <paramref name="target"/>.
    ///
    /// Needed because a texture id and an output binding are two references to the same
    /// RenderTarget2D, and replacing the texture's asset on its own leaves the output still
    /// drawing into the OLD target while everything sampling the texture reads the new one.
    /// Nothing errors; the buffer simply goes blank and stays blank.
    ///
    /// The replaced target is deliberately NOT disposed. Effects hold their texture parameters
    /// as plain references, so a bound target could still be sitting in an Effect from an
    /// earlier `set effect param texture`, and disposing it would fault on the next draw
    /// instead of merely wasting memory. Creating targets is a setup-time operation, so the
    /// bounded leak is the cheaper mistake.
    /// </summary>
    public static void RebindOutputsToTarget(int textureId, RenderTarget2D target)
    {
        foreach (var output in outputs)
        {
            if (output.bindingTextureIds == null || output.targets == null)
            {
                continue;
            }

            var count = Math.Min(output.bindingTextureIds.Length, output.targets.Length);
            for (var i = 0; i < count; i++)
            {
                if (output.bindingTextureIds[i] == textureId)
                {
                    output.targets[i] = target;
                }
            }
        }
    }
    private static Dictionary<int, int> _outputMap = new Dictionary<int, int>();

    public static List<RuntimeEffect> effects = new List<RuntimeEffect>();
    private static Dictionary<int, int> _effectMap = new Dictionary<int, int>();

    public static int screenEffectIndex = -1;

    // The screen effect normally runs once for every pixel of the window, which on a big or
    // high-density screen is many times the pixels of the picture it is given. With a scale of N
    // it runs on a buffer N times the size of the render size instead, and that buffer is then
    // stretched to the window with no effect at all. 0 means the window, as it always was.
    // FADE_SCREEN_EFFECT_SCALE sets it from outside, for trying sizes without a rebuild.
    public static int screenEffectScale = ReadScreenEffectScaleFromEnv();
    public static RenderTarget2D screenBuffer;

    private static int ReadScreenEffectScaleFromEnv()
    {
        return int.TryParse(Environment.GetEnvironmentVariable("FADE_SCREEN_EFFECT_SCALE"), out var scale) && scale > 0
            ? scale
            : 0;
    }

    /// <summary>
    /// The buffer that the screen effect draws into when it has a scale of its own, or null when
    /// the effect should go straight to the window: there is no scale, or the window is no
    /// bigger than the buffer would be, so the extra step would save nothing.
    /// </summary>
    public static RenderTarget2D GetScreenBuffer()
    {
        if (screenEffectScale <= 0 || mainBuffer == null) return null;
        if (screenEffectScale >= mainBufferScale) return null;

        var width = renderWidth * screenEffectScale;
        var height = renderHeight * screenEffectScale;
        if (screenBuffer == null || screenBuffer.IsDisposed || screenBuffer.Width != width || screenBuffer.Height != height)
        {
            screenBuffer?.Dispose();
            screenBuffer = new RenderTarget2D(GameSystem.graphicsDeviceManager.GraphicsDevice, width, height);
        }

        return screenBuffer;
    }
    public static int highestEffectId;
    public static int highestOutputId = 1;

    /// <summary>
    /// How many attachments a blend state can describe independently. Four is the hardware
    /// number, and it is also the width of MonoGame's BlendState.
    /// </summary>
    public const int MAX_BLEND_ATTACHMENTS = 4;

    /// <summary>
    /// Rebuilds <see cref="RenderOutput.blendState"/> from the output's own mode plus any
    /// per-attachment overrides. Called by both blend commands, so the two compose in either
    /// order rather than the later one erasing the earlier.
    /// </summary>
    public static void RebuildOutputBlend(RenderOutput output)
    {
        // No overrides means the shared singletons, which is what every output had before
        // per-attachment blending existed. Worth keeping: an independent blend state is a fresh
        // object, so building one unconditionally would defeat the batcher's state comparison.
        if (output.attachmentBlendModes == null)
        {
            output.blendState = SharedBlendState(output.blendMode);
            return;
        }

        var built = new BlendState { IndependentBlendEnable = true };
        for (var i = 0; i < MAX_BLEND_ATTACHMENTS; i++)
        {
            var mode = output.attachmentBlendModes[i];
            if (mode < 0) mode = output.blendMode;
            ApplyBlendMode(built[i], mode);
        }

        output.blendState = built;
    }

    private static BlendState SharedBlendState(int mode) => mode switch
    {
        1 => BlendState.Additive,
        2 => BlendState.Opaque,
        3 => BlendState.AlphaBlend,
        // Mode 4 has no singleton, and cannot share one: BlendState is mutable, so handing back a
        // cached instance would let a later output edit every earlier one's.
        4 => MaxBlendState(),
        // Mode 6 has no singleton either, for the same reason as mode 4.
        6 => OverBlendState(),
        _ => BlendState.NonPremultiplied
    };

    private static BlendState OverBlendState()
    {
        var bs = new BlendState();
        ApplyBlendMode(bs[0], 6);
        return bs;
    }

    private static BlendState MaxBlendState()
    {
        var bs = new BlendState();
        ApplyBlendMode(bs[0], 4);
        return bs;
    }

    private static void ApplyBlendMode(TargetBlendState target, int mode)
    {
        target.ColorWriteChannels = ColorWriteChannels.All;

        switch (mode)
        {
            case 1: // additive
                target.ColorBlendFunction = BlendFunction.Add;
                target.ColorSourceBlend = Blend.SourceAlpha;
                target.ColorDestinationBlend = Blend.One;
                target.AlphaBlendFunction = BlendFunction.Add;
                target.AlphaSourceBlend = Blend.SourceAlpha;
                target.AlphaDestinationBlend = Blend.One;
                break;

            case 2: // opaque
                target.ColorBlendFunction = BlendFunction.Add;
                target.ColorSourceBlend = Blend.One;
                target.ColorDestinationBlend = Blend.Zero;
                target.AlphaBlendFunction = BlendFunction.Add;
                target.AlphaSourceBlend = Blend.One;
                target.AlphaDestinationBlend = Blend.Zero;
                break;

            case 3: // premultiplied alpha
                target.ColorBlendFunction = BlendFunction.Add;
                target.ColorSourceBlend = Blend.One;
                target.ColorDestinationBlend = Blend.InverseSourceAlpha;
                target.AlphaBlendFunction = BlendFunction.Add;
                target.AlphaSourceBlend = Blend.One;
                target.AlphaDestinationBlend = Blend.InverseSourceAlpha;
                break;

            case 4: // maximum
                // Both factors One: Max ignores them on most hardware, but leaving them at a
                // default that scales by alpha would be a trap the day someone switches this
                // attachment back to Add.
                target.ColorBlendFunction = BlendFunction.Max;
                target.ColorSourceBlend = Blend.One;
                target.ColorDestinationBlend = Blend.One;

                // Alpha OVERWRITES rather than taking a max, so an attachment using this mode can
                // still carry one ordinary frontmost-wins value alongside the three combining
                // ones. All three colour channels share one function; alpha has its own.
                target.AlphaBlendFunction = BlendFunction.Add;
                target.AlphaSourceBlend = Blend.One;
                target.AlphaDestinationBlend = Blend.Zero;
                break;

            case 5: // maximum, ALPHA INCLUDED
                // Mode 4 with the deliberate exception removed. Mode 4 keeps alpha as an ordinary
                // frontmost-wins channel precisely so an attachment can carry one such value
                // alongside three combining ones; this is for the case where the fourth value
                // combines too, and an attachment needs FOUR channels of the same union rather
                // than three plus a passenger.
                target.ColorBlendFunction = BlendFunction.Max;
                target.ColorSourceBlend = Blend.One;
                target.ColorDestinationBlend = Blend.One;
                target.AlphaBlendFunction = BlendFunction.Max;
                target.AlphaSourceBlend = Blend.One;
                target.AlphaDestinationBlend = Blend.One;
                break;

            case 6: // non-premultiplied alpha, for a target that is drawn again later
                // The colour blends exactly as mode 0 does. The ALPHA is what differs: mode 0
                // scales the incoming alpha by itself, so a half see-through sprite drawn over
                // something solid leaves the target at .75 instead of 1, and whatever the target
                // is later drawn over shows through it. Here alpha builds up the way coverage
                // does (a + dst * (1 - a)), so a solid backing stays solid. The colour in the
                // target is then the colour times that alpha; draw it with that divided back out.
                target.ColorBlendFunction = BlendFunction.Add;
                target.ColorSourceBlend = Blend.SourceAlpha;
                target.ColorDestinationBlend = Blend.InverseSourceAlpha;
                target.AlphaBlendFunction = BlendFunction.Add;
                target.AlphaSourceBlend = Blend.One;
                target.AlphaDestinationBlend = Blend.InverseSourceAlpha;
                break;

            default: // non-premultiplied alpha
                target.ColorBlendFunction = BlendFunction.Add;
                target.ColorSourceBlend = Blend.SourceAlpha;
                target.ColorDestinationBlend = Blend.InverseSourceAlpha;
                target.AlphaBlendFunction = BlendFunction.Add;
                target.AlphaSourceBlend = Blend.SourceAlpha;
                target.AlphaDestinationBlend = Blend.InverseSourceAlpha;
                break;
        }
    }


    public static void Reset()
    {
        backgroundColor = Color.CornflowerBlue;
        mainBuffer?.Dispose();
        mainBuffer = null;
        mainBufferPosition = default;
        mainBufferScale = default;
        mainBufferSize = default;
        renderWidth = renderHeight = 0;
        pointerSpriteId = 0;
        renderScale = 1;
        screenPadLeft = screenPadRight = screenPadTop = screenPadBottom = 0;
        screenShakeOffset = default;
        screenShakeOffsetTarget = default;
        screenShakeMag = default;
        screenShakeElastic = default;
        effects.Clear();
        _effectMap.Clear();
        outputs.Clear();
        _outputMap.Clear();
        screenEffectIndex = -1;
        screenEffectScale = ReadScreenEffectScaleFromEnv();
        screenBuffer?.Dispose();
        screenBuffer = null;
        highestEffectId = 0;
        highestOutputId = 1;
    }
    
    public static void GetEffectIndex(int effectId, out int index, out RuntimeEffect effect)
    {
        if (!_effectMap.TryGetValue(effectId, out index))
        {
            highestEffectId = effectId > highestEffectId 
                ? effectId 
                : highestEffectId;
            
            index = _effectMap[effectId] = effects.Count;
            effect = new RuntimeEffect
            {
                id = effectId,
            };
            effects.Add(effect);
        }
        else
        {
            effect = effects[index];
        }
    }
    
    
    /// <summary>
    /// Mark every output the sprite/text draws to for a re-sort. `outputIdFlags` is a SET of
    /// output ids (see SpriteSystem.AddIdToFlags), so a multi-output sprite -- one that used
    /// `add sprite render target` -- must dirty all of them, not `GetOutputIndex(theWholeMask)`
    /// which would either throw (mask &gt; 63) or fabricate a phantom output with that id.
    /// </summary>
    /// <summary>
    /// Draw the runs of a rich text layout as if they were one string. The position, rotation, and
    /// scale belong to the whole text, so each run is drawn around the text's origin instead of
    /// its own. `reveal` is how many characters to draw, counting an icon as one, or -1 for all of
    /// them. see TextSprite.revealOn. `iconScales` is the text's own scale for some of its icons, by
    /// icon id, or null. see TextSystem.iconScales. `runColors` is false for a shadow, which stays the
    /// color of the shadow whatever color the tags gave the words.
    /// </summary>
    private static void DrawRichText(SpriteBatch sb, Microsoft.Xna.Framework.Graphics.Fade.SpriteFont font,
        RichTextLayout layout,
        Vector2 position, Color textColor, Color iconColor, float angle, Vector2 origin, Vector2 scale,
        SpriteEffects effects, float order, int reveal = -1, Dictionary<int, float> iconScales = null,
        bool runColors = true)
    {
        var left = reveal;
        for (var i = 0; i < layout.runs.Count; i++)
        {
            var run = layout.runs[i];
            if (reveal >= 0 && left <= 0) break;
            if (!run.isIcon)
            {
                var runText = run.text;
                if (reveal >= 0)
                {
                    if (runText.Length > left) runText = runText.Substring(0, left);
                    left -= runText.Length;
                }
                var runColor = textColor;
                if (runColors && run.hasColor)
                {
                    runColor = new Color(run.color.R, run.color.G, run.color.B, textColor.A);
                }

                // The letters of a bounce follow each other up and down, in a wave.
                var runOrigin = origin - run.offset;
                if (run.bounce)
                {
                    var bounceAt = (float)(TweenSystem.currentTime * .006) - run.bounceIndex * .7f;
                    runOrigin.Y += MathF.Abs(MathF.Sin(bounceAt)) * font.LineSpacing * .16f;
                }

                sb.DrawString(font, runText, position, runColor, angle, runOrigin, scale, effects, order);

                // Bold is the same letters a pixel over, because a font only comes in one weight.
                if (run.bold)
                {
                    var boldStep = 1f / Math.Max(.0001f, Math.Abs(scale.X));
                    sb.DrawString(font, runText, position, runColor, angle, runOrigin - new Vector2(boldStep, 0),
                        scale, effects, order);
                }
                continue;
            }
            if (reveal >= 0) left -= 1;

            TextureSystem.GetTextureIndex(run.textureId, out _, out var runtimeTex);
            var tex = runtimeTex.texture;
            if (tex == null) continue;

            var src = TextureSystem.GetSourceRect(ref runtimeTex, run.frame);
            if (src.Width <= 0 || src.Height <= 0) continue;

            // The icon's frame gets stretched to the size the layout gave it. The origin is in
            // the frame's pixels, so it has to be un-stretched to land in the same place.
            var stretch = new Vector2(run.iconSize.X / src.Width, run.iconSize.Y / src.Height);

            // An icon that the text scales grows from its own middle, over the letters around it,
            // so nothing else on the line moves.
            var runOffset = run.offset;
            if (iconScales != null && iconScales.TryGetValue(run.iconId, out var iconScale) && iconScale != 1f)
            {
                runOffset -= run.iconSize * ((iconScale - 1f) * .5f);
                stretch *= iconScale;
            }

            // Text is drawn with a smoothing sampler, so an icon that lands between pixels comes
            // out blurry even when it is drawn at its own size. When the text is not rotated,
            // put the icon's corner on a whole pixel instead.
            if (angle == 0f)
            {
                var corner = position - (origin - runOffset) * scale;
                corner = new Vector2(MathF.Round(corner.X), MathF.Round(corner.Y));
                sb.Draw(tex, corner, src, iconColor, 0f, Vector2.Zero, scale * stretch, effects, order,
                    default(SpriteTexCoord1));
                continue;
            }

            var iconOrigin = (origin - runOffset) / stretch;
            sb.Draw(tex, position, src, iconColor, angle, iconOrigin, scale * stretch, effects, order,
                default(SpriteTexCoord1));
        }
    }

    public static void MarkOutputsDirtyForFlags(int outputIdFlags)
    {
        for (var s = 0; s < outputs.Count; s++)
        {
            if (SpriteSystem.DoesFlagContainId(outputs[s].id, outputIdFlags))
                outputs[s].spritesOrderDirty = true;
        }
    }

    public static void GetOutputIndex(int outputId, out int index, out RenderOutput output)
    {
        if (outputId > 63) throw new ArgumentException("the outputId must be less than 63. Sprites use a single int with 64 bits to track which outputs it is rendering on.");
        if (outputId < 1) throw new ArgumentException("outputId must be one or greater. 1 is the default");
        
        if (!_outputMap.TryGetValue(outputId, out index))
        {
            index = _outputMap[outputId] = outputs.Count;
            highestOutputId = outputId > highestOutputId ? outputId : highestOutputId;
            
            output = new RenderOutput
            {
                id = outputId,
                cameraId = CameraSystem.CAMERA_ID_NONE, // identity view, so existing games are untouched
                blendState = BlendState.NonPremultiplied, // what every output did before this was settable
                blendMode = 0,                            // and the mode that produced it
                targets = null, // null is magic, and defaults to drawing on the screen
                // target = null, // default to drawing to the screen
                // targetTextureId = -1,
                clearTarget = true,
                clearColor = Color.Black,
                orderedItems = new List<RenderOutputItem>(),
                spritesOrderDirty = true
            };
            outputs.Add(output);
        }
        else
        {
            output = outputs[index];
        }
    }

    public static void Test()
    {
        Effect e = null;
        var p = e.Parameters["a"];
        var a = p.Annotations["b"];
    }


    public static void AddSpriteToOutput(int spriteIndex, int outputId, int existingFlags)
    {
        if (SpriteSystem.DoesFlagContainId(outputId, existingFlags))
        {
            // the stage already knows about this sprite, and if we do it again, the counts will be incorrect.
            return;
        }
        
        GetOutputIndex(outputId, out var index, out var output);
        output.orderedItems.AddSprite(spriteIndex);
        output.spritesOrderDirty = true; // mark this as dirty, so that the list is ordered before the next draw. 
    }
    
    public static void SetSpriteToOutput(int spriteIndex, int outputId, int existingFlags)
    {
        { // remove the sprite from any stages it may be a part of.
            for (var s = 0; s < outputs.Count; s++)
            {
                var id = outputs[s].id;
                if (SpriteSystem.DoesFlagContainId(id, existingFlags))
                {
                    outputs[s].orderedItems.RemoveSprite(spriteIndex); 
                }
            }
        }
        AddSpriteToOutput(spriteIndex, outputId, 0); // at this point, the sprite is not in any stages. We just removed them all!!
    }
    

    
    public static void AddSpriteTextToOutput(int spriteTextIndex, int outputId, int existingFlags)
    {
        if (SpriteSystem.DoesFlagContainId(outputId, existingFlags))
        {
            // the stage already knows about this sprite, and if we do it again, the counts will be incorrect.
            return;
        }
        
        GetOutputIndex(outputId, out var index, out var output);
        output.orderedItems.AddText(spriteTextIndex);
        output.spritesOrderDirty = true;
    }
    public static void SetSpriteTextToOutput(int spriteTextIndex, int outputId, int existingFlags)
    {
        { // remove the sprite from any stages it may be a part of.
            for (var s = 0; s < outputs.Count; s++)
            {
                var id = outputs[s].id;
                if (SpriteSystem.DoesFlagContainId(id, existingFlags))
                {
                    outputs[s].orderedItems.RemoveText(spriteTextIndex); // TODO: this is an expensive operation :( 
                }
            }
        }
        AddSpriteTextToOutput(spriteTextIndex, outputId, 0); // at this point, the sprite is not in any stages. We just removed them all!!
    }
    
    public static void SetMainRenderSize(int width, int height)
    {
        renderWidth = width;
        renderHeight = height;
        mainBuffer?.Dispose();
        mainBuffer = new RenderTarget2D(GameSystem.graphicsDeviceManager.GraphicsDevice,
            width * renderScale, height * renderScale);
        ResetRenderPositioning();
    }

    /// <summary>
    /// Draw the game with <paramref name="scale"/> buffer pixels to each of its own. The main
    /// buffer is made again at the new size; render targets are not, so this belongs before the
    /// first `render target`, next to `set render size`.
    /// </summary>
    public static void SetRenderScale(int scale)
    {
        renderScale = Math.Max(1, scale);
        if (mainBuffer != null) SetMainRenderSize(renderWidth, renderHeight);
    }

    /// <summary>
    /// What a sprite's position becomes in an output: the camera's view, then the stretch from
    /// game pixels to buffer pixels. The camera works out its middle from the target's size in
    /// GAME pixels, so that a camera looks at the same spot whatever the scale is. The scale is
    /// the output's own (<see cref="RenderOutput.scale"/>), or the render scale when it has none.
    /// </summary>
    public static Matrix GetOutputMatrix(int cameraId, int targetWidth, int targetHeight, int scale)
    {
        var view = CameraSystem.GetMatrix(cameraId, targetWidth / scale, targetHeight / scale);
        return scale == 1 ? view : view * Matrix.CreateScale(scale, scale, 1f);
    }

    /// <summary>
    /// The scale an output is drawn at: its own, or the render scale when it has none.
    /// </summary>
    public static int OutputScale(RenderOutput output) => output.scale > 0 ? output.scale : renderScale;

    public static void ResetRenderPositioning()
    {
        GetLetterboxTransform(
            GameSystem.graphicsDeviceManager.PreferredBackBufferWidth,
            GameSystem.graphicsDeviceManager.PreferredBackBufferHeight,
            renderWidth, renderHeight,
            out mainBufferPosition, out mainBufferScale, out mainBufferSize);
    }

    /// <summary>
    /// Set the screen-edge padding and re-fit. Clamped so the padding can never consume the whole
    /// back buffer: a zero-sized image would divide by zero in the mouse mapping and put every
    /// click at infinity, which is a worse outcome than ignoring an absurd value.
    /// </summary>
    public static void SetScreenPadding(int left, int right, int top, int bottom)
    {
        var w = GameSystem.graphicsDeviceManager.PreferredBackBufferWidth;
        var h = GameSystem.graphicsDeviceManager.PreferredBackBufferHeight;

        screenPadLeft = Math.Max(0, left);
        screenPadRight = Math.Max(0, right);
        screenPadTop = Math.Max(0, top);
        screenPadBottom = Math.Max(0, bottom);

        if (screenPadLeft + screenPadRight >= w) screenPadLeft = screenPadRight = 0;
        if (screenPadTop + screenPadBottom >= h) screenPadTop = screenPadBottom = 0;

        ResetRenderPositioning();
    }

    public static void GetLetterboxTransform(
        int screenWidth, int screenHeight,
        int renderTargetWidth, int renderTargetHeight,
        out Vector2 position, out float scale)
        => GetLetterboxTransform(screenWidth, screenHeight, renderTargetWidth, renderTargetHeight,
                                 out position, out scale, out _);

    /// <summary>
    /// Fit the render target inside the back buffer, honouring the screen padding.
    /// </summary>
    /// <remarks>
    /// The image is centred within what the padding LEAVES, not within the whole back buffer, so
    /// padding on one side pushes it to the other. That is the point -- a right-hand gutter for
    /// docked panels is uneven by definition -- and it is exactly why the on-screen size is an
    /// out-param now instead of something callers reconstruct from the offset.
    /// </remarks>
    public static void GetLetterboxTransform(
        int screenWidth, int screenHeight,
        int renderTargetWidth, int renderTargetHeight,
        out Vector2 position, out float scale, out Vector2 size)
    {
        // What is left for the image once the padding is taken out.
        var availableWidth = Math.Max(1, screenWidth - screenPadLeft - screenPadRight);
        var availableHeight = Math.Max(1, screenHeight - screenPadTop - screenPadBottom);

        // Compute scale factors to fit render target into the available area
        float scaleX = availableWidth / (float)renderTargetWidth;
        float scaleY = availableHeight / (float)renderTargetHeight;

        // Use the smaller scale to ensure the render target fits
        scale = MathF.Min(scaleX, scaleY);

        // Compute the size of the scaled render target
        float displayWidth = renderTargetWidth * scale;
        float displayHeight = renderTargetHeight * scale;
        size = new Vector2(displayWidth, displayHeight);

        // Centre within the AVAILABLE area, then shift past the leading padding.
        float offsetX = screenPadLeft + (availableWidth - displayWidth) / 2f;
        float offsetY = screenPadTop + (availableHeight - displayHeight) / 2f;

        position = new Vector2(offsetX, offsetY);
    }
    
    // Hashing function to generate pseudo-random values
    private static double Hash(int x)
    {
        x = (x << 13) ^ x;
        return (1.0 - ((x * (x * x * 15731 + 789221) + 1376312589) & 0x7fffffff) / 1073741824.0);
    }

    public static void RefreshEffects(FadeSpriteEffect fadeFx)
    {
#if !BROWSER
        // Desktop: ContentWatcher's FileSystemWatcher fires when an .fx file
        // on disk changes; TryRefreshAsset checks the watch slot per frame
        // and swaps in the freshly-compiled Effect when the bytes change.
        for (var i = 0 ; i < effects.Count; i ++)
        {
            var fx = effects[i];
            // Effect ids are sparse, so this list has default-valued holes between
            // the slots a program actually filled, and a hole has no asset name.
            // TryRefreshAsset would Path.Combine(root, null) and take the process
            // down from Update with an ArgumentNullException naming only 'path2'.
            // The browser branch below has always had this guard; desktop did not.
            if (string.IsNullOrEmpty(fx.watchedEffect.assetName)) continue;
            if (GameSystem.game.ContentWatcher.TryRefreshAsset(ref fx.watchedEffect))
            {
                effects[i] = fx;
            }

        }
#elif KNI
        // Browser: the playground recompiles .fx → MGFX XNB on file save and
        // re-registers the bytes via BrowserContentManager. RegisterAsset
        // marks the name as "reloaded" when it's replacing existing bytes;
        // ConsumeReloadedAssets drains that set so we only re-Load effects
        // whose underlying asset actually changed.
        var reloaded = GameSystem.game.BrowserContent.ConsumeReloadedAssets();
        if (reloaded.Count > 0)
        {
            for (var i = 0; i < effects.Count; i++)
            {
                var fx = effects[i];
                if (string.IsNullOrEmpty(fx.filePath)) continue;
                if (!reloaded.Contains(fx.filePath)) continue;
                try
                {
                    var fresh = GameSystem.game.Content.Load<Effect>(fx.filePath);
                    fx.watchedEffect = new WatchedAsset<Effect>
                    {
                        Asset = fresh,
                        UpdatedAt = DateTimeOffset.Now,
                        assetName = fx.filePath,
                    };
                    effects[i] = fx;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[fade] hot-reload failed for effect '{fx.filePath}': {ex.Message}");
                }
            }
        }
#endif

        foreach (var fx in effects)
        {
            // Same sparse-slot hole as the refresh loop above: an id the program
            // never loaded leaves a default entry whose Asset is null.
            if (fx.effect == null) continue;

            if (fx.effect.Parameters.ContainsParameter("Time"))
                fx.effect.Parameters["Time"].SetValue((float)GameSystem.latestTime.TotalGameTime.TotalSeconds);
            
            if (fx.effect.Parameters.ContainsParameter("Resolution"))
                fx.effect.Parameters["Resolution"].SetValue(new Vector2(mainBuffer.Width, mainBuffer.Height));
            
        }
    }


    public static bool flip = false;
    public static Matrix shakeMat;

    // where the shake goes next. a recording starts it over from the same seed, so that a shot
    // shakes the same way every time it is recorded. see RecordSystem.
    public static Random shakeRandom = new Random();

    // RenderAll2 sorts every frame without making garbage: these are kept from one frame to the next.
    // (it was LINQ's OrderBy and ToList, about 1 MB a second of lists and arrays in Fish Fish Pop.)
    private static readonly List<RenderOutput> _sortedOutputs = new List<RenderOutput>();
    private static long[] _sortKeys = new long[256];
    private static RenderOutputItem[] _sortItems = new RenderOutputItem[256];

    // the outputs by their order, in place. a stable insertion sort: ties keep the order they were made in, as
    // OrderBy did. there are a few dozen at most.
    private static List<RenderOutput> SortedOutputs()
    {
        _sortedOutputs.Clear();
        _sortedOutputs.AddRange(outputs);
        for (var i = 1; i < _sortedOutputs.Count; i++)
        {
            var o = _sortedOutputs[i];
            var j = i - 1;
            while (j >= 0 && _sortedOutputs[j].order > o.order)
            {
                _sortedOutputs[j + 1] = _sortedOutputs[j];
                j--;
            }
            _sortedOutputs[j + 1] = o;
        }
        return _sortedOutputs;
    }

    // the items of an output by z order, in place, the same as OrderBy (stable: ties keep their order in the list).
    // the key is the z order in the high half and the place in the list in the low half, so equal z orders keep
    // their places, and Array.Sort, which is not stable on its own, gives the same order OrderBy did.
    private static void SortItemsByZ(List<RenderOutputItem> items)
    {
        var n = items.Count;
        if (n < 2) return;
        if (_sortKeys.Length < n)
        {
            var size = _sortKeys.Length;
            while (size < n) size *= 2;
            _sortKeys = new long[size];
            _sortItems = new RenderOutputItem[size];
        }
        for (var i = 0; i < n; i++)
        {
            var x = items[i];
            int z;
            switch (x.type)
            {
                case RenderOutputItem.TYPE_SPRITE:
                    z = SpriteSystem.sprites[x.index].zOrder;
                    break;
                case RenderOutputItem.TYPE_TEXT:
                    z = TextSystem.textSprites[x.index].sprite.zOrder;
                    break;
                default:
                    throw new InvalidOperationException("Invalid render item type.");
            }
            _sortKeys[i] = ((long)z << 32) | (uint)i;
            _sortItems[i] = x;
        }
        Array.Sort(_sortKeys, _sortItems, 0, n);
        for (var i = 0; i < n; i++) items[i] = _sortItems[i];
    }

    /// <summary>
    /// The sprite that is put where the mouse is, every frame that is drawn, or 0 for none. See `pointer sprite`.
    /// </summary>
    public static int pointerSpriteId;

    /// <summary>
    /// True while the mouse is over an ImGui window: the pointer sprite is not drawn then, since the computer's pointer is.
    /// </summary>
    public static bool pointerOverDebug;

    /// <summary>
    /// FADE_SKIP_EMPTY_OUTPUTS: an output with no visible sprite or text, that was already drawn empty, is not bound or
    /// cleared again. A phone's GPU writes the whole of a target out to memory on every switch, so a dozen idle targets
    /// (menus, credits, the shop...) cost it a frame's worth of bandwidth for nothing.
    /// </summary>
    public static bool skipEmptyOutputs = Environment.GetEnvironmentVariable("FADE_SKIP_EMPTY_OUTPUTS") is { } v && v != "0";
    public static int outputsSkipped;

    static bool OutputHasVisible(RenderOutput output)
    {
        var items = output.orderedItems;
        for (var j = 0; j < items.Count; j++)
        {
            var item = items[j];
            var hidden = item.type == RenderOutputItem.TYPE_TEXT
                ? TextSystem.textSprites[item.index].sprite.hidden
                : SpriteSystem.sprites[item.index].hidden;
            if (!hidden) return true;
        }
        return false;
    }

    public static void RenderAll2(SpriteBatch sb)
    {
        var localOutputs = SortedOutputs();

        screenShakeOffsetTarget.X = (shakeRandom.NextSingle()-.5f) * screenShakeMag;
        screenShakeOffsetTarget.Y = (shakeRandom.NextSingle()-.5f) * screenShakeMag;
        var screenDelta = screenShakeOffsetTarget - screenShakeOffset;
        screenShakeOffset += screenDelta * screenShakeElastic;
        // The amount is in pixels of the game's own screen (the main buffer), so it is scaled up
        // by however much the window scales that screen. Without this a shake that looks right
        // in a small window all but vanishes in a big one, or in full screen on a 4K display.
        var shakeScale = mainBufferScale > 0 ? mainBufferScale : 1f;
        shakeMat = Matrix.Identity * Matrix.CreateTranslation(new Vector3(screenShakeOffset.X * shakeScale, screenShakeOffset.Y * shakeScale, 0));

        for (var i = 0; i < localOutputs.Count; i++)
        {
            var output = localOutputs[i];

            if (skipEmptyOutputs && output.targets != null)
            {
                var visible = OutputHasVisible(output);
                if (!visible && (output.emptyDrawn || !output.clearTarget))
                {
                    outputsSkipped++;
                    continue;
                }
                output.emptyDrawn = !visible;
            }
            
            // initialize the output.
            if (output.targets == null)
            {
                sb.GraphicsDevice.SetRenderTarget(mainBuffer);
            }
            else
            {
                // TODO pull this out of the hot loop- no need to allocate an array every time; we could just use a pool. 
                var bindings = new RenderTargetBinding[output.targets.Length];
                for (var b = 0; b < output.targets.Length; b++)
                {
                    bindings[b] = output.targets[b];
                }
                sb.GraphicsDevice.SetRenderTargets(bindings);
            }

            // The output's view matrix, derived ONCE here rather than inside the item loop:
            // that loop re-Begins whenever the effect changes, and every one of those batches
            // has to be handed the same matrix or the scene tears along effect boundaries.
            //
            // Derived from this output's own dimensions, so a camera shared with a
            // differently-sized target still describes the same world view.
            var cameraTargetWidth = output.targets == null ? mainBuffer.Width : output.targets[0].Width;
            var cameraTargetHeight = output.targets == null ? mainBuffer.Height : output.targets[0].Height;
            var outputMatrix = GetOutputMatrix(output.cameraId, cameraTargetWidth, cameraTargetHeight, OutputScale(output));

            // the pointer: a sprite that the game wants where the mouse is, put there now, on every frame that is drawn,
            // even the frames of a loop of the game's that does not move it. through the camera of this output, so that it
            // is where the mouse is on the screen whatever the camera looks at. see `pointer sprite`.
            if (pointerSpriteId > 0)
            {
                SpriteSystem.GetSpriteIndex(pointerSpriteId, out var pointerIndex, out var pointer);
                if (!pointer.hidden && SpriteSystem.DoesFlagContainId(output.id, pointer.outputIdFlags))
                {
                    var outputScale = OutputScale(output);
                    var view = CameraSystem.GetTranslation(output.cameraId, cameraTargetWidth / outputScale, cameraTargetHeight / outputScale);
                    var mouseX = (InputSystem.mouseState.X - mainBufferPosition.X) / mainBufferSize.X * renderWidth;
                    var mouseY = (InputSystem.mouseState.Y - mainBufferPosition.Y) / mainBufferSize.Y * renderHeight;
                    pointer.position = new Vector2((int)mouseX - view.X, (int)mouseY - view.Y);
                    // over an ImGui window, it is out of the way: the computer's own pointer is there
                    if (pointerOverDebug) pointer.position = new Vector2(-10000, -10000);
                    SpriteSystem.sprites[pointerIndex] = pointer;
                }
            }

            // Resolved once here for the same reason as the matrix above: the item loop
            // re-Begins on every effect change, and each of those batches needs the same
            // state. Both return null for id 0, which the sprite batch reads as its own
            // default -- so an output that was never given either behaves as it always did.
            var outputDepthStencil = DepthStencilSystem.Resolve(output.depthStencilId);
            var outputRasterizer = RasterizerSystem.Resolve(output.rasterizerId);

            if (output.clearTarget)
            {
                sb.GraphicsDevice.Clear(output.clearColor);
            }
            
            // do we need to order the sprites?
            if (output.spritesOrderDirty)
            {
                output.spritesOrderDirty = false;
                SortItemsByZ(output.orderedItems);
            }

            // draw all the sprites in this output...
            var hasBatch = false;
            var needBatch = true;
            
            Effect effect = null;

            // foreach (var spriteIndex in output.orderedSpriteIds)
            Sprite sprite = default;
            TextSprite text = default;
            for (var j = 0; j < output.orderedItems.Count; j ++)
            {
                var item = output.orderedItems[j];
                switch (item.type)
                {
                    case RenderOutputItem.TYPE_SPRITE:
                        sprite = SpriteSystem.sprites[item.index];
                        text = default;
                        break;
                    case RenderOutputItem.TYPE_TEXT:
                        text = TextSystem.textSprites[item.index];
                        sprite = text.sprite;
                        if (sprite.effectId == 0)
                        {
                            // Text has no effect of its own, so it takes the one its font was given
                            // with `set font effect`, if any.
                            TextureSystem.GetSpriteFontIndex(sprite.imageId, out _, out var fontForEffect);
                            sprite.effectId = fontForEffect.effectId;
                        }
                        break;
                }
                
                if (sprite.hidden) continue;
                
                Effect spriteEffect = default; // start by assuming the sprite has no effect.
                if (_effectMap.TryGetValue(sprite.effectId, out var effectIndex))
                {
                    spriteEffect = effects[effectIndex].effect;
                }

                if (spriteEffect != effect)
                {
                    // we need to create a new batch!
                    needBatch = true;
                    effect = spriteEffect;
                }

                if (needBatch)
                {
                    if (hasBatch)
                    {
                        // need to end the old batch.
                        sb.End();
                    }

                    sb.Begin(
                        sortMode: SpriteSortMode.BackToFront,
                        blendState: output.blendState ?? BlendState.NonPremultiplied,
                        samplerState: SamplerState.PointClamp, // TODO: allow sprites to set their own sampler state
                        depthStencilState: outputDepthStencil,
                        rasterizerState: outputRasterizer,
                        effect: effect,
                        transformMatrix: outputMatrix);
                    hasBatch = true;
                    needBatch = false;
                }

                switch (item.type)
                {
                    case RenderOutputItem.TYPE_TEXT:
                    {

                        TextureSystem.GetSpriteFontIndex(text.sprite.imageId, out _, out var runtimeFont);
                        var font = runtimeFont.font;

                        // cannot render text without a default font.
                        if (font == null) continue;

                        // Text with icons or wrapping is laid out once and cached on the sprite,
                        // so ask for it through the array instead of through the local copy.
                        RichTextLayout layout = null;
                        Vector2 size;
                        if (RichTextSystem.UsesLayout(ref text))
                        {
                            layout = RichTextSystem.GetLayout(ref TextSystem.textSprites[item.index], ref runtimeFont);
                            size = layout.size;
                        }
                        else
                        {
                            size = font.MeasureString(text.text);
                        }
                        var origin = new Vector2(size.X * text.sprite.origin.X, size.Y * text.sprite.origin.Y);

                        var position = text.sprite.position;
                        var angle = text.sprite.rotation;
                        var scale = text.sprite.scale;


                        if (text.sprite.anchorTransformId > 0)
                        {
                            var localMat = TransformSystem.CreateMatrix(position, angle, scale);

                            TransformSystem.GetTransformIndex(text.sprite.anchorTransformId, out _, out var transform);
                            var mat = transform.computedWorld;
                            mat = localMat * mat;

                            TransformSystem.DecomposeMatrix(mat, out var matPos, out var matRot, out var matScale);
                            position.X = matPos.X;
                            position.Y = matPos.Y;
                            angle = matRot.Z;
                            scale.X = matScale.X;
                            scale.Y = matScale.Y;
                        }

                        // var order = 1 - ((text.sprite.zOrder / 200f) + (text.sprite.id / 500f));
                        var order = 1 - ((sprite.zOrder / 500f) +
                                         .001f * (sprite.id /
                                                  500f)); //TODO: Why doesn't deferred rendering work here????
                        Dictionary<int, float> textIconScales = null;
                        if (layout != null && TextSystem.iconScales.Count > 0)
                        {
                            TextSystem.iconScales.TryGetValue(item.index, out textIconScales);
                        }

                        if (layout != null)
                        {
                            // Icons keep their own colors, but fade along with the text.
                            var iconColor = new Color(255, 255, 255, (int)text.sprite.color.A);
                            DrawRichText(sb, font, layout, position, text.sprite.color, iconColor, angle, origin,
                                scale, text.sprite.effects, order, text.revealOn ? text.reveal : -1, textIconScales);
                        }
                        else
                        {
                            sb.DrawString(font, text.text, position, text.sprite.color, angle, origin, scale,
                                text.sprite.effects, order);
                        }

                        if (text.dropShadowEnabled)
                        {
                            position -= text.dropShadowOffset;
                            // order += (2f / 200f);
                            order += .001f;
                            var color = text.dropShadowColor;
                            if (text.sprite.color.A <= 1)
                            {
                            }

                            color.A = text.sprite.color.A;

                            if (layout != null)
                            {
                                // The shadow of an icon is the icon's shape in the shadow color.
                                DrawRichText(sb, font, layout, position, color, color, angle, origin, scale,
                                    text.sprite.effects, order, text.revealOn ? text.reveal : -1, textIconScales,
                                    runColors: false);
                            }
                            else
                            {
                                sb.DrawString(font, text.text, position, color, angle, origin, scale,
                                    text.sprite.effects, order);
                            }

                        }



                        break;
                    }
                    case RenderOutputItem.TYPE_SPRITE:
                    {
                        TextureSystem.GetTextureIndex(sprite.imageId, out _, out var runtimeTex);

                        var tex = runtimeTex.texture;

                        // A texture that failed to load (see LoadTextureFromContent) draws nothing,
                        // instead of taking the whole game down the first time a sprite uses it.
                        if (tex == null) break;

                        var src = TextureSystem.GetSourceRect(ref runtimeTex, ref sprite);
                        var origin = new Vector2(src.Width * sprite.origin.X, src.Height * sprite.origin.Y);

                        var position = sprite.position;
                        var angle = sprite.rotation;
                        var scale = sprite.scale;


                        if (sprite.anchorTransformId > 0)
                        {
                            var localMat = TransformSystem.CreateMatrix(position, angle, scale);

                            TransformSystem.GetTransformIndex(sprite.anchorTransformId, out _, out var transform);
                            var mat = transform.computedWorld;
                            mat = localMat * mat;

                            TransformSystem.DecomposeMatrix(mat, out var matPos, out var matRot, out var matScale);
                            position.X = matPos.X;
                            position.Y = matPos.Y;
                            angle = matRot.Z;
                            scale.X = matScale.X;
                            scale.Y = matScale.Y;
                        }

                        // var order = 1 - ((sprite.zOrder / 200f) + (sprite.id / 500f));
                        // var order = 1 - ((sprite.zOrder / 500f) + .001f * (sprite.id / 500f));
                        //float order = 1f -(sprite.zOrder / 500f);
                        var order = 1 - ((sprite.zOrder / 500f) +
                                         .001f * (sprite.id /
                                                  500f)); //TODO: Why doesn't deferred rendering work here????

                        sb.Draw(tex, position, src, sprite.color, angle, origin, scale, sprite.effects, order,
                            sprite.texCoord1, sprite.texCoord2);
                        break;
                    }
                }
                
            }

            if (hasBatch)
            {
                sb.End();
            }
        }
            
        
    }
    
    // public static void RenderAllStages(SpriteBatch sb)
    // {
    //     // var localStages = stages; // TODO: maybe this gets sorted someday?
    //
    //     var localStages = stages.ToList().OrderBy(x => x.id).ToList();
    //     // for (var i = 0; i < localStages.Count; i++)
    //     
    //     sb.GraphicsDevice.SetRenderTarget(mainBuffer);
    //     sb.GraphicsDevice.Clear(backgroundColor);
    //     
    //     for (var i = localStages.Count - 1; i >= 0; i --)
    //     {
    //         var stage = localStages[i];
    //         
    //         // control the output of this stage. "null" means main buffer.
    //         var target = stage.target ?? mainBuffer;
    //         var targetMatrix = Matrix.CreateScale(
    //             target.Width/(float)sb.GraphicsDevice.PresentationParameters.BackBufferWidth, 
    //             target.Height/(float)sb.GraphicsDevice.PresentationParameters.BackBufferHeight, 
    //             1);
    //         sb.GraphicsDevice.SetRenderTarget(target);
    //
    //         if (stage.clearTarget)
    //         {
    //             sb.GraphicsDevice.Clear(stage.clearColor);
    //         }
    //
    //         screenShakeOffsetTarget.X = (Random.Shared.NextSingle()-.5f) * screenShakeMag;
    //         screenShakeOffsetTarget.Y = (Random.Shared.NextSingle()-.5f) * screenShakeMag;
    //         var screenDelta = screenShakeOffsetTarget - screenShakeOffset;
    //         screenShakeOffset += screenDelta * screenShakeElastic;
    //         var mat2 = Matrix.Identity * Matrix.CreateTranslation(new Vector3(screenShakeOffset.X, screenShakeOffset.Y, 0));
    //
    //         Effect stageEffect = null;
    //         if (_effectMap.TryGetValue(stage.effectId, out var stageEffectIndex))
    //         {
    //             stageEffect = effects[stageEffectIndex].effect;
    //         }
    //
    //         var vp = sb.GraphicsDevice.Viewport;
    //         if (stageEffect?.Parameters.ContainsParameter("MatrixTransform") ?? false)
    //         {
    //             Matrix.CreateOrthographicOffCenter(0, vp.Width, vp.Height, 0, 0, -100, out var projection);
    //             stageEffect.Parameters["MatrixTransform"].SetValue(mat2 * projection);
    //
    //         }
    //
    //         
    //         // start a sprite batch with the given settings
    //         sb.Begin(
    //             sortMode: SpriteSortMode.BackToFront,
    //             blendState: stage.blendState, 
    //             effect: stageEffect,
    //             samplerState: stage.samplerState, 
    //             // samplerState: SamplerState.AnisotropicClamp, 
    //             
    //             // TODO: I had this in at one point for the card game with multiple render passes... But it wrecks pixel graphics
    //             transformMatrix: targetMatrix
    //             // transformMatrix: mat2
    //             );
    //
    //         var x = 0;
    //         // draw all the texts
    //         foreach (var spriteTextIndex in stage.stagedSpriteTextIndexes)
    //         {
    //             var text = TextSystem.textSprites[spriteTextIndex];
    //             if (text.sprite.hidden) continue;
    //             
    //             TextureSystem.GetSpriteFontIndex(text.sprite.imageId, out _, out var runtimeFont);
    //             var font = runtimeFont.font;
    //             
    //             // cannot render text without a default font.
    //             if (font == null) continue;
    //
    //             var size = font.MeasureString(text.text);
    //             var origin = new Vector2(size.X * text.sprite.origin.X, size.Y * text.sprite.origin.Y);
    //
    //             var position = text.sprite.position;
    //             var angle = text.sprite.rotation;
    //             var scale = text.sprite.scale;
    //
    //             
    //             if (text.sprite.anchorTransformId > 0)
    //             {
    //                 var localMat = TransformSystem.CreateMatrix(position, angle, scale);
    //                 
    //                 TransformSystem.GetTransformIndex(text.sprite.anchorTransformId, out _, out var transform);
    //                 var mat = transform.computedWorld;
    //                 mat = localMat * mat;
    //             
    //                 TransformSystem.DecomposeMatrix(mat, out var matPos, out var matRot, out var matScale);
    //                 position.X = matPos.X;
    //                 position.Y = matPos.Y;
    //                 angle = matRot.Z;
    //                 scale.X = matScale.X;
    //                 scale.Y = matScale.Y;
    //             }
    //
    //             var order = 1 - ((text.sprite.zOrder / 200f) + (text.sprite.id / 500f));
    //             sb.DrawString(font, text.text, position, text.sprite.color, angle, origin, scale, text.sprite.effects, order);
    //
    //             if (text.dropShadowEnabled)
    //             {
    //                 position -= text.dropShadowOffset;
    //                 order += (2f / 200f);
    //                 var color = text.dropShadowColor;
    //                 if (text.sprite.color.A <= 1)
    //                 {
    //                 }
    //                 color.A = text.sprite.color.A;
    //
    //                 sb.DrawString(font, text.text, position, color, angle, origin, scale, text.sprite.effects, order);
    //                 
    //             }
    //             
    //             
    //         }
    //         
    //         // find all sprites that should be drawn in this stage
    //         foreach (var spriteIndex in stage.stagedSpriteIndexes)
    //         {
    //             var sprite = SpriteSystem.sprites[spriteIndex];
    //             // Console.WriteLine($"DRAWING SPRITE {sprite.id}");
    //
    //             if (sprite.hidden) continue;
    //
    //             TextureSystem.GetTextureIndex(sprite.imageId, out _, out var runtimeTex);
    //
    //             var tex = runtimeTex.texture;
    //
    //             var src = TextureSystem.GetSourceRect(ref runtimeTex, ref sprite);
    //             var origin = new Vector2(src.Width * sprite.origin.X, src.Height * sprite.origin.Y);
    //             
    //             var position = sprite.position;
    //             var angle = sprite.rotation;
    //             var scale = sprite.scale;
    //             
    //             
    //             if (sprite.anchorTransformId > 0)
    //             {
    //                 var localMat = TransformSystem.CreateMatrix(position, angle, scale);
    //                 
    //                 TransformSystem.GetTransformIndex(sprite.anchorTransformId, out _, out var transform);
    //                 var mat = transform.computedWorld;
    //                 mat = localMat * mat;
    //             
    //                 TransformSystem.DecomposeMatrix(mat, out var matPos, out var matRot, out var matScale);
    //                 position.X = matPos.X;
    //                 position.Y = matPos.Y;
    //                 angle = matRot.Z;
    //                 scale.X = matScale.X;
    //                 scale.Y = matScale.Y;
    //             }
    //
    //             // var order = 1 - ((sprite.zOrder / 200f) + (sprite.id / 500f));
    //              var order = 1 - ((sprite.zOrder / 500f) + .001f * (sprite.id / 500f));
    //             //float order = 1f -(sprite.zOrder / 500f);
    //
    //             
    //             sb.Draw(tex, position, src, sprite.color, angle, origin, scale, sprite.effects, order, sprite.texCoord1); 
    //         }
    //         
    //         sb.End();
    //         
    //     }
    //     
    // }
    
}