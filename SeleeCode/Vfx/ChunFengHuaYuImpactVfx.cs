using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Blessing frame of 「春风化雨」: a soft cyan-green flash, two halo rings expanding around the
/// caster, rain ripples spreading across the ground, fresh sprouts growing at her feet, plus
/// sparkles, tiny splashes and leaves thrown up by the spring breeze. Spawned by the director on
/// the same frame the card gains its Block and Ring Energy.
/// </summary>
public partial class ChunFengHuaYuImpactVfx : Node2D
{
    private const string FlashPath = MainFile.ResPath + "/images/scenes/vfx/liang_zi_aura.png";
    private const string GlowPath = MainFile.ResPath + "/images/scenes/vfx/soft_glow.png";
    private const string StarPath = MainFile.ResPath + "/images/scenes/vfx/chun_feng_star.png";
    private const string DropPath = MainFile.ResPath + "/images/scenes/vfx/chun_feng_drop.png";
    private const string LeafPath = MainFile.ResPath + "/images/scenes/vfx/chun_feng_leaf.png";

    /// <summary>How long the blessing effects live; the director outlives them by a short tail.</summary>
    public const float LifetimeSeconds = 1.05f;

    /// <summary>Fixed halo radius around the caster (does not depend on any creature's size).</summary>
    private const float HaloRadius = 128f;

    private const int SproutCount = 7;

    private Vector2 _center;
    private float _feetOffsetY;

    public static ChunFengHuaYuImpactVfx Create(Vector2 center, Vector2 feet)
    {
        return new ChunFengHuaYuImpactVfx
        {
            _center = center,
            _feetOffsetY = feet.Y - center.Y,
        };
    }

    public override void _Ready()
    {
        GlobalPosition = _center;

        AddFlash();
        AddHaloRing(HaloRadius, 5f, new Color(0.72f, 0.97f, 1f, 1f), 0.42f, 1.34f, 0f, 0.56f, 0.70f);
        AddHaloRing(100f, 3f, new Color(0.68f, 1f, 0.78f, 1f), 0.45f, 1.24f, 0.07f, 0.50f, 0.46f);
        AddGroundRipple(185f, 42f, 4f, new Color(0.68f, 1f, 0.78f, 1f), 0.35f, 1.34f, 0f, 0.68f, 0.68f);
        AddGroundRipple(145f, 32f, 3f, new Color(0.66f, 0.95f, 1f, 1f), 0.40f, 1.46f, 0.14f, 0.62f, 0.46f);
        AddSprouts();
        AddSparkles();
        AddSplashDrops();
        AddLeafBurst();

        var tween = CreateTween();
        tween.TweenInterval(LifetimeSeconds + 0.22f);
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    private void AddFlash()
    {
        var flashTexture = LoadTexture(FlashPath);
        if (flashTexture != null)
        {
            float scale = 700f / flashTexture.GetWidth();
            var flash = new Sprite2D
            {
                Texture = flashTexture,
                Material = AdditiveMaterial(),
                Modulate = new Color(0.74f, 1f, 0.84f, 0f),
                Scale = Vector2.One * scale * 0.55f,
                Position = new Vector2(0f, 4f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(flash);

            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(flash, "scale", Vector2.One * scale, 0.42f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(flash, "modulate:a", 0.38f, 0.06f);
            tween.TweenProperty(flash, "modulate:a", 0f, 0.40f).SetDelay(0.08f);
        }

        var glowTexture = LoadTexture(GlowPath);
        if (glowTexture != null)
        {
            float scale = 1000f / glowTexture.GetWidth();
            var glow = new Sprite2D
            {
                Texture = glowTexture,
                Material = AdditiveMaterial(),
                Modulate = new Color(0.52f, 1f, 0.74f, 0f),
                Scale = Vector2.One * scale * 0.40f,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(glow);

            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(glow, "scale", Vector2.One * scale, 0.55f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(glow, "modulate:a", 0.16f, 0.07f);
            tween.TweenProperty(glow, "modulate:a", 0f, 0.48f).SetDelay(0.10f);
        }
    }

    private void AddHaloRing(float radius, float width, Color color, float fromScale, float toScale, float delay, float duration, float peakAlpha)
    {
        var ring = new Line2D
        {
            Points = CirclePoints(radius, 72),
            Closed = true,
            Width = width,
            DefaultColor = color,
            Material = AdditiveMaterial(),
            Position = new Vector2(0f, 2f),
            Scale = Vector2.One * fromScale,
            Modulate = new Color(1f, 1f, 1f, 0f),
            Antialiased = true,
        };
        AddChild(ring);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(ring, "scale", Vector2.One * toScale, duration)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(ring, "modulate:a", peakAlpha, 0.05f).SetDelay(delay);
        tween.TweenProperty(ring, "modulate:a", 0f, duration - 0.06f).SetDelay(delay + 0.06f);
        tween.TweenProperty(ring, "width", width * 0.35f, duration)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
    }

    private void AddGroundRipple(float radiusX, float radiusY, float width, Color color, float fromScale, float toScale, float delay, float duration, float peakAlpha)
    {
        var ripple = new Line2D
        {
            Points = EllipsePoints(radiusX, radiusY, 72),
            Closed = true,
            Width = width,
            DefaultColor = color,
            Material = AdditiveMaterial(),
            Position = new Vector2(0f, _feetOffsetY - 2f),
            Scale = Vector2.One * fromScale,
            Modulate = new Color(1f, 1f, 1f, 0f),
            Antialiased = true,
        };
        AddChild(ripple);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(ripple, "scale", Vector2.One * toScale, duration)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(ripple, "modulate:a", peakAlpha, 0.05f).SetDelay(delay);
        tween.TweenProperty(ripple, "modulate:a", 0f, duration - 0.06f).SetDelay(delay + 0.06f);
        tween.TweenProperty(ripple, "width", width * 0.30f, duration)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
    }

    /// <summary>
    /// Fresh green sprouts around the caster's feet. Each sprout is a fan of three leaves anchored
    /// at its base (the leaf texture's stem sits on its bottom centre) and grows out of the ground
    /// as the rain soaks in.
    /// </summary>
    private void AddSprouts()
    {
        var texture = LoadTexture(LeafPath);
        if (texture == null) return;

        var random = new RandomNumberGenerator();
        random.Randomize();

        // Base x positions spread left and right around the feet; y follows the feet line.
        float[] xs = [-138f, -92f, -48f, -4f, 44f, 92f, 140f];
        for (int i = 0; i < SproutCount; i++)
        {
            var sprout = new Node2D
            {
                Position = new Vector2(xs[i] + random.RandfRange(-8f, 8f), _feetOffsetY + random.RandfRange(-8f, 8f)),
                Rotation = random.RandfRange(-0.12f, 0.12f),
                Scale = new Vector2(0.25f, 0.05f),
                Modulate = new Color(1f, 1f, 1f, 0f),
            };
            AddChild(sprout);

            float size = random.RandfRange(0.56f, 0.80f);
            float[] angles = [-0.55f, 0.04f, 0.58f];
            float[] heights = [0.72f, 1.0f, 0.68f];
            for (int j = 0; j < angles.Length; j++)
            {
                var leaf = new Sprite2D
                {
                    Texture = texture,
                    // Pivot on the stem base (bottom centre of the leaf texture).
                    Offset = new Vector2(0f, -texture.GetHeight() * 0.5f),
                    Rotation = angles[j] + random.RandfRange(-0.08f, 0.08f),
                    Scale = new Vector2(0.78f, heights[j]),
                    TextureFilter = CanvasItem.TextureFilterEnum.Linear,
                };
                sprout.AddChild(leaf);
            }

            float delay = random.RandfRange(0.02f, 0.18f);
            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(sprout, "scale", Vector2.One * size, 0.40f)
                .SetDelay(delay)
                .SetTrans(Tween.TransitionType.Back)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(sprout, "rotation", sprout.Rotation + random.RandfRange(-0.06f, 0.06f), 0.90f)
                .SetDelay(delay)
                .SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.InOut);
            tween.TweenProperty(sprout, "modulate:a", 1f, 0.10f).SetDelay(delay);
            tween.TweenProperty(sprout, "modulate:a", 0f, 0.34f).SetDelay(0.74f + random.RandfRange(0f, 0.08f));
        }
    }

    private void AddSparkles()
    {
        var texture = LoadTexture(StarPath);
        if (texture == null) return;

        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0.85f, 0.99f, 1f, 0f));
        gradient.AddPoint(0.10f, new Color(1f, 1f, 1f, 0.95f));
        gradient.AddPoint(0.55f, new Color(0.72f, 0.96f, 1f, 0.80f));
        gradient.SetColor(1, new Color(0.60f, 0.92f, 1f, 0f));

        AddChild(new CpuParticles2D
        {
            Texture = texture,
            Material = AdditiveMaterial(),
            Emitting = true,
            OneShot = true,
            Explosiveness = 0.92f,
            Amount = 14,
            Lifetime = 0.75f,
            LocalCoords = true,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 90f,
            Direction = new Vector2(0f, -1f),
            Spread = 180f,
            Gravity = new Vector2(0f, -35f),
            InitialVelocityMin = 140f,
            InitialVelocityMax = 330f,
            DampingMin = 70f,
            DampingMax = 150f,
            AngularVelocityMin = -80f,
            AngularVelocityMax = 80f,
            ScaleAmountMin = 0.14f,
            ScaleAmountMax = 0.34f,
            ColorRamp = gradient,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        });
    }

    /// <summary>Tiny cyan splashes kicked up from the wet grass at the caster's feet.</summary>
    private void AddSplashDrops()
    {
        var texture = LoadTexture(DropPath);
        if (texture == null) return;

        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0.82f, 0.98f, 1f, 0f));
        gradient.AddPoint(0.10f, new Color(0.94f, 1f, 1f, 0.95f));
        gradient.AddPoint(0.65f, new Color(0.68f, 0.94f, 1f, 0.80f));
        gradient.SetColor(1, new Color(0.60f, 0.90f, 1f, 0f));

        AddChild(new CpuParticles2D
        {
            Texture = texture,
            Position = new Vector2(0f, _feetOffsetY - 4f),
            Emitting = true,
            OneShot = true,
            Explosiveness = 0.95f,
            Amount = 10,
            Lifetime = 0.55f,
            LocalCoords = true,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle,
            EmissionRectExtents = new Vector2(150f, 6f),
            Direction = new Vector2(0f, -1f),
            Spread = 50f,
            Gravity = new Vector2(0f, 560f),
            InitialVelocityMin = 200f,
            InitialVelocityMax = 320f,
            AngularVelocityMin = -20f,
            AngularVelocityMax = 20f,
            ScaleAmountMin = 0.14f,
            ScaleAmountMax = 0.24f,
            ColorRamp = gradient,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        });
    }

    /// <summary>Leaves lifted off the ground by the blessing pulse.</summary>
    private void AddLeafBurst()
    {
        var texture = LoadTexture(LeafPath);
        if (texture == null) return;

        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0.86f, 1f, 0.72f, 0f));
        gradient.AddPoint(0.12f, new Color(0.94f, 1f, 0.82f, 0.95f));
        gradient.AddPoint(0.68f, new Color(0.74f, 0.96f, 0.66f, 0.80f));
        gradient.SetColor(1, new Color(0.62f, 0.92f, 0.62f, 0f));

        AddChild(new CpuParticles2D
        {
            Texture = texture,
            Position = new Vector2(0f, _feetOffsetY - 20f),
            Emitting = true,
            OneShot = true,
            Explosiveness = 0.85f,
            Amount = 7,
            Lifetime = 0.95f,
            LocalCoords = true,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 100f,
            Direction = new Vector2(0.2f, -1f),
            Spread = 110f,
            Gravity = new Vector2(-15f, -15f),
            InitialVelocityMin = 100f,
            InitialVelocityMax = 240f,
            DampingMin = 20f,
            DampingMax = 50f,
            AngularVelocityMin = -160f,
            AngularVelocityMax = 160f,
            ScaleAmountMin = 0.22f,
            ScaleAmountMax = 0.38f,
            ColorRamp = gradient,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        });
    }

    private static Vector2[] CirclePoints(float radius, int segments)
    {
        var points = new Vector2[segments];
        for (int i = 0; i < segments; i++)
        {
            float angle = Mathf.Tau * i / segments;
            points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }
        return points;
    }

    private static Vector2[] EllipsePoints(float radiusX, float radiusY, int segments)
    {
        var points = new Vector2[segments];
        for (int i = 0; i < segments; i++)
        {
            float angle = Mathf.Tau * i / segments;
            points[i] = new Vector2(Mathf.Cos(angle) * radiusX, Mathf.Sin(angle) * radiusY);
        }
        return points;
    }

    private static Texture2D? LoadTexture(string path)
    {
        var texture = ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
        if (texture == null)
        {
            MainFile.Logger.Warn("春风化雨特效缺少贴图 " + path);
        }

        return texture;
    }

    private static CanvasItemMaterial AdditiveMaterial()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }
}
