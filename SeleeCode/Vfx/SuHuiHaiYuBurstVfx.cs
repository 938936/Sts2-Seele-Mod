using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Impact of "溯回海语的摇篮": a pale-blue water shockwave that snaps open sideways from the point
/// where the tear landed, so overlapping bursts blanket the whole enemy row.
///
/// The whole thing lives for exactly <see cref="LifetimeSeconds"/> (1s): a fast sideways expand, a
/// short hold, then a long dissolve that matches the moment the background brightens back up and
/// the character reappears. Everything is additive, so the black background of the render vanishes.
/// </summary>
public partial class SuHuiHaiYuBurstVfx : Node2D
{
    private const string BurstPath = MainFile.ResPath + "/images/scenes/vfx/su_hui_hai_yu_burst.png";
    private const string BloomPath = MainFile.ResPath + "/images/scenes/vfx/su_hui_hai_yu_burst_bloom.png";
    private const string FlashPath = MainFile.ResPath + "/images/scenes/vfx/liang_zi_aura.png";

    private const float ExpandSeconds = 0.22f;
    private const float HoldSeconds = 0.08f;
    private const float FadeSeconds = 0.70f;

    /// <summary>Total lifetime: exactly the 1s the card waits before ending the presentation.</summary>
    public const float LifetimeSeconds = ExpandSeconds + HoldSeconds + FadeSeconds;

    /// <summary>Source texture width, used to turn a desired on-screen width into a scale.</summary>
    private const float TextureWidth = 1536f;

    /// <summary>On-screen height of the shockwave band (it stays shallow, so it reads as sideways).</summary>
    private const float CoreHeight = 0.50f;

    private const float BloomHeight = 0.62f;

    private Vector2 _center;
    private float _width = 1180f;

    /// <param name="center">Impact point (middle of the enemy row).</param>
    /// <param name="width">On-screen width in pixels; the band spans this much, left to right.</param>
    public static SuHuiHaiYuBurstVfx Create(Vector2 center, float width)
    {
        return new SuHuiHaiYuBurstVfx
        {
            _center = center,
            _width = Mathf.Max(width, 700f),
        };
    }

    public override void _Ready()
    {
        GlobalPosition = _center;

        float widthScale = _width / TextureWidth;
        var coreScale = new Vector2(widthScale, CoreHeight);
        var bloomScale = new Vector2(widthScale * 1.12f, BloomHeight);

        var burstTexture = LoadTexture(BurstPath);
        var bloomTexture = LoadTexture(BloomPath);
        var flashTexture = LoadTexture(FlashPath);

        Sprite2D? bloom = null;
        if (bloomTexture != null)
        {
            bloom = new Sprite2D
            {
                Texture = bloomTexture,
                Material = Additive(),
                Scale = bloomScale * 0.3f,
                Modulate = new Color(0.62f, 0.86f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(bloom);
        }

        Sprite2D? burst = null;
        if (burstTexture != null)
        {
            burst = new Sprite2D
            {
                Texture = burstTexture,
                Material = Additive(),
                Scale = coreScale * new Vector2(0.3f, 0.55f),
                Modulate = new Color(0.9f, 0.97f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(burst);
        }

        Sprite2D? flash = null;
        if (flashTexture != null)
        {
            flash = new Sprite2D
            {
                Texture = flashTexture,
                Material = Additive(),
                Scale = Vector2.One * 0.42f,
                Modulate = new Color(0.9f, 0.98f, 1f, 0.85f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(flash);
        }

        var tween = CreateTween();
        tween.SetParallel(true);

        if (burst != null)
        {
            tween.TweenProperty(burst, "scale", coreScale, ExpandSeconds)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(burst, "modulate:a", 0.95f, 0.06f);
        }

        if (bloom != null)
        {
            tween.TweenProperty(bloom, "scale", bloomScale, ExpandSeconds * 1.5f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(bloom, "modulate:a", 0.5f, 0.06f);
        }

        if (flash != null)
        {
            // One short white punch at the impact frame; gone before it can wash out the shockwave.
            tween.TweenProperty(flash, "scale", Vector2.One * 0.72f, 0.1f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(flash, "modulate:a", 0f, 0.14f);
        }

        // Dissolve everything together after the short hold, then free the node.
        tween.TweenProperty(this, "modulate:a", 0f, FadeSeconds).SetDelay(ExpandSeconds + HoldSeconds);
        tween.Chain().TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    private static CanvasItemMaterial Additive()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    private static Texture2D? LoadTexture(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("Missing burst texture: " + path);
            return null;
        }

        return ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
    }
}
