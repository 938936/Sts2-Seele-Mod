using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// The single shared damage burst of 「羽落映花」: one pale-blue splash burst (a tall narrow spire
/// in the middle with jagged flowing streaks spreading far to the left and right) snaps open from
/// the point where the sky beam landed, wide enough to blanket the whole enemy row. There is only
/// one burst node for the whole play, no matter how many enemies are on screen.
///
/// Everything is additive, so the black background of the render vanishes. Sizes are fixed by the
/// row width passed in (never by an individual enemy's hitbox).
/// </summary>
public partial class YuLuoYingHuaBurstVfx : Node2D
{
    private const float OpenSeconds = 0.20f;
    private const float HoldSeconds = 0.12f;
    private const float FadeSeconds = 0.52f;

    /// <summary>Total lifetime of the burst.</summary>
    public const float LifetimeSeconds = OpenSeconds + HoldSeconds + FadeSeconds;

    /// <summary>Fraction of the texture height where the splash base sits; aligned with the row.</summary>
    private const float BaseAnchor = 0.88f;

    private Vector2 _center;
    private float _width;

    /// <param name="center">Impact point (middle of the enemy row).</param>
    /// <param name="width">On-screen width in pixels; the splash spans this much, left to right.</param>
    public static YuLuoYingHuaBurstVfx Create(Vector2 center, float width)
    {
        return new YuLuoYingHuaBurstVfx
        {
            _center = center,
            _width = Mathf.Max(width, 700f),
        };
    }

    public override void _Ready()
    {
        GlobalPosition = _center;

        AddGlow();
        AddBurstLayers();
        AddFlash();
        AddSparkles();
        AddScatterFeathers();

        // Hold briefly, then dissolve everything together and free the node.
        var fade = CreateTween();
        fade.TweenInterval(OpenSeconds + HoldSeconds);
        fade.TweenProperty(this, "modulate:a", 0f, FadeSeconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.In);
        fade.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    private void AddBurstLayers()
    {
        var coreTexture = YuLuoYingHuaArt.Load(YuLuoYingHuaArt.BurstPath);
        if (coreTexture == null) return;

        var bloomTexture = YuLuoYingHuaArt.Load(YuLuoYingHuaArt.BurstBloomPath);
        float scale = _width / coreTexture.GetWidth();
        Vector2 finalScale = new(scale, scale);
        float offsetY = -(BaseAnchor - 0.5f) * coreTexture.GetHeight() * scale;
        Vector2 anchor = new(0f, offsetY);

        if (bloomTexture != null)
        {
            var bloom = new Sprite2D
            {
                Texture = bloomTexture,
                Material = YuLuoYingHuaArt.Additive(),
                Position = anchor,
                Scale = finalScale * 0.30f,
                Modulate = new Color(0.52f, 0.80f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(bloom);

            var bloomTween = CreateTween();
            bloomTween.SetParallel(true);
            bloomTween.TweenProperty(bloom, "scale", finalScale * 1.10f, OpenSeconds * 1.45f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            bloomTween.TweenProperty(bloom, "modulate:a", 0.46f, 0.06f);
        }

        var burst = new Sprite2D
        {
            Texture = coreTexture,
            Material = YuLuoYingHuaArt.Additive(),
            Position = anchor,
            Scale = finalScale * new Vector2(0.26f, 0.42f),
            Modulate = new Color(0.88f, 0.97f, 1f, 0f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(burst);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(burst, "scale", finalScale, OpenSeconds)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(burst, "modulate:a", 0.96f, 0.05f);
    }

    private void AddGlow()
    {
        var texture = YuLuoYingHuaArt.Load(YuLuoYingHuaArt.GlowPath);
        if (texture == null) return;

        float scale = 980f / texture.GetWidth();
        var glow = new Sprite2D
        {
            Texture = texture,
            Material = YuLuoYingHuaArt.Additive(),
            Position = new Vector2(0f, -90f),
            Modulate = new Color(0.42f, 0.74f, 1f, 0f),
            Scale = Vector2.One * (scale * 0.45f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(glow);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(glow, "scale", Vector2.One * scale, 0.30f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(glow, "modulate:a", 0.24f, 0.06f);
    }

    private void AddFlash()
    {
        var texture = YuLuoYingHuaArt.Load(YuLuoYingHuaArt.FlashPath);
        if (texture == null) return;

        // One short white punch at the impact point; gone before it can wash out the splash.
        var flash = new Sprite2D
        {
            Texture = texture,
            Material = YuLuoYingHuaArt.Additive(),
            Position = new Vector2(0f, -46f),
            Scale = Vector2.One * 0.42f,
            Modulate = new Color(0.90f, 0.98f, 1f, 0.85f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(flash);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(flash, "scale", Vector2.One * 0.86f, 0.12f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(flash, "modulate:a", 0f, 0.16f);
    }

    private void AddSparkles()
    {
        var texture = YuLuoYingHuaArt.Load(YuLuoYingHuaArt.SparkPath);
        if (texture == null) return;

        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0.92f, 0.99f, 1f, 0f));
        gradient.AddPoint(0.08f, new Color(0.98f, 1f, 1f, 1f));
        gradient.AddPoint(0.45f, new Color(0.62f, 0.88f, 1f, 0.85f));
        gradient.SetColor(1, new Color(0.36f, 0.70f, 1f, 0f));

        AddChild(new CpuParticles2D
        {
            Texture = texture,
            Material = YuLuoYingHuaArt.Additive(),
            Position = new Vector2(0f, -70f),
            Emitting = true,
            OneShot = true,
            Explosiveness = 0.90f,
            Amount = 30,
            Lifetime = 0.62f,
            LocalCoords = true,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 30f,
            Direction = new Vector2(0f, -1f),
            Spread = 180f,
            Gravity = new Vector2(0f, 120f),
            InitialVelocityMin = 170f,
            InitialVelocityMax = 460f,
            DampingMin = 60f,
            DampingMax = 150f,
            AngularVelocityMin = -180f,
            AngularVelocityMax = 180f,
            ScaleAmountMin = 0.22f,
            ScaleAmountMax = 0.50f,
            ColorRamp = gradient,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        });
    }

    /// <summary>A few loose feathers scatter sideways from the burst as drifting petals.</summary>
    private void AddScatterFeathers()
    {
        var texture = YuLuoYingHuaArt.Load(YuLuoYingHuaArt.FeatherPath);
        if (texture == null) return;

        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0.86f, 0.97f, 1f, 0f));
        gradient.AddPoint(0.10f, new Color(0.92f, 0.98f, 1f, 0.9f));
        gradient.AddPoint(0.60f, new Color(0.66f, 0.88f, 1f, 0.75f));
        gradient.SetColor(1, new Color(0.42f, 0.74f, 1f, 0f));

        AddChild(new CpuParticles2D
        {
            Texture = texture,
            Material = YuLuoYingHuaArt.Additive(),
            Position = new Vector2(0f, -70f),
            Emitting = true,
            OneShot = true,
            Explosiveness = 0.86f,
            Amount = 9,
            Lifetime = 0.66f,
            LocalCoords = true,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 26f,
            Direction = new Vector2(0f, -1f),
            Spread = 180f,
            Gravity = new Vector2(0f, 110f),
            InitialVelocityMin = 140f,
            InitialVelocityMax = 340f,
            DampingMin = 50f,
            DampingMax = 120f,
            AngularVelocityMin = -150f,
            AngularVelocityMax = 150f,
            ScaleAmountMin = 0.055f,
            ScaleAmountMax = 0.095f,
            ColorRamp = gradient,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        });
    }
}
