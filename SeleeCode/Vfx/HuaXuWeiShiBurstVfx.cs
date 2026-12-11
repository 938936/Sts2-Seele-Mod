using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Spherical impact of "化虚为实", following the card art: a glassy cyan-blue sphere with a white
/// hot core and white spikes radiating outward (texture generated with Meowa, see
/// tools/vfx/make_hua_xu_wei_shi.py).
///
/// The sphere snaps open in 0.10s, holds for a beat, then the whole burst dissolves in 0.45s —
/// 0.60s in total, matching the tail the card waits for. Everything is additive so the black
/// background of the source render disappears instead of tinting the scene.
/// </summary>
public partial class HuaXuWeiShiBurstVfx : Node2D
{
    private const string OrbPath = MainFile.ResPath + "/images/scenes/vfx/hua_xu_wei_shi_orb.png";
    private const string BloomPath = MainFile.ResPath + "/images/scenes/vfx/hua_xu_wei_shi_orb_bloom.png";
    private const string FlashPath = MainFile.ResPath + "/images/scenes/vfx/liang_zi_aura.png";

    /// <summary>Sphere body diameter is ~0.65 of the texture; this makes it ~340px on screen.</summary>
    private const float FullScale = 0.52f;

    private const float ExpandSeconds = 0.10f;
    private const float HoldSeconds = 0.05f;
    private const float FadeSeconds = 0.45f;

    /// <summary>Total lifetime: exactly the 0.6s the card waits before ending the play.</summary>
    public const float LifetimeSeconds = ExpandSeconds + HoldSeconds + FadeSeconds;

    private Vector2 _center;

    public static HuaXuWeiShiBurstVfx Create(Vector2 center)
    {
        return new HuaXuWeiShiBurstVfx { _center = center };
    }

    public override void _Ready()
    {
        GlobalPosition = _center;

        var orbTexture = LoadTexture(OrbPath);
        var bloomTexture = LoadTexture(BloomPath);
        var flashTexture = LoadTexture(FlashPath);

        Sprite2D? bloom = null;
        if (bloomTexture != null)
        {
            bloom = new Sprite2D
            {
                Texture = bloomTexture,
                Material = Additive(),
                Scale = Vector2.One * FullScale * 0.34f,
                Modulate = new Color(0.75f, 0.9f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(bloom);
        }

        Sprite2D? orb = null;
        if (orbTexture != null)
        {
            orb = new Sprite2D
            {
                Texture = orbTexture,
                Material = Additive(),
                Scale = Vector2.One * FullScale * 0.3f,
                Rotation = -0.18f,
                Modulate = new Color(1f, 1f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(orb);
        }

        Sprite2D? flash = null;
        if (flashTexture != null)
        {
            flash = new Sprite2D
            {
                Texture = flashTexture,
                Material = Additive(),
                Scale = Vector2.One * 0.55f,
                Modulate = new Color(1f, 1f, 1f, 0.9f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(flash);
        }

        var tween = CreateTween();
        tween.SetParallel(true);

        if (orb != null)
        {
            tween.TweenProperty(orb, "scale", Vector2.One * FullScale, ExpandSeconds)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(orb, "modulate:a", 0.92f, 0.05f);
            tween.TweenProperty(orb, "rotation", 0.16f, ExpandSeconds + HoldSeconds + FadeSeconds);
        }

        if (bloom != null)
        {
            tween.TweenProperty(bloom, "scale", Vector2.One * FullScale * 1.35f, ExpandSeconds * 1.6f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(bloom, "modulate:a", 0.55f, 0.05f);
        }

        if (flash != null)
        {
            // Short white punch right at the impact frame, gone before it can wash out the orb.
            tween.TweenProperty(flash, "scale", Vector2.One * 0.95f, 0.12f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(flash, "modulate:a", 0f, 0.13f);
        }

        // Dissolve the whole burst together after the short hold.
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
