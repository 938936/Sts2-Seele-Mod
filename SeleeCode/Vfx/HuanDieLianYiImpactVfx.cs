using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Hit frame of 「幻蝶涟漪」: a warm golden-white radial flash with an ice-blue fringe, a fading
/// echo of the golden slash, expanding elliptical water-ripple rings, a circular halo, radial
/// streaks and a burst of cyan/gold sparkles. Spawned on the same frame the damage is dealt.
/// All sizes are fixed so the hit reads identically against every enemy.
/// </summary>
public partial class HuanDieLianYiImpactVfx : Node2D
{
    private const string FlashPath = MainFile.ResPath + "/images/scenes/vfx/huan_die_impact.png";
    private const string SlashPath = MainFile.ResPath + "/images/scenes/vfx/huan_die_slash.png";
    private const string SlashBloomPath = MainFile.ResPath + "/images/scenes/vfx/huan_die_slash_bloom.png";
    private const string GlowPath = MainFile.ResPath + "/images/scenes/vfx/soft_glow.png";
    private const string SparkPath = MainFile.ResPath + "/images/scenes/vfx/huan_die_spark.png";

    /// <summary>How long the hit effects live; the director outlives them by a short tail.</summary>
    public const float LifetimeSeconds = 0.50f;

    private const float FlashWidth = 430f;
    private const float CoolFlashWidth = 640f;
    private const float SlashEchoWidth = 540f;
    private const float RippleRadiusX = 190f;
    private const float RippleRadiusY = 108f;
    private const int RippleSegments = 64;
    private const int HaloSegments = 56;
    private const int SparkCount = 12;

    private Vector2 _point;

    public static HuanDieLianYiImpactVfx Create(Vector2 point)
    {
        return new HuanDieLianYiImpactVfx { _point = point };
    }

    public override void _Ready()
    {
        GlobalPosition = _point;

        var random = new RandomNumberGenerator();
        random.Randomize();

        AddFlash(random);
        AddSlashEcho(random);
        AddGlow();
        AddRippleRings();
        AddHaloRing();
        AddSparks(random);
        AddSparkles();

        var tween = CreateTween();
        tween.TweenInterval(LifetimeSeconds + 0.14f);
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    private void AddFlash(RandomNumberGenerator random)
    {
        var texture = LoadTexture(FlashPath);
        if (texture == null) return;

        // White-gold core with a wider, cooler ice-blue echo behind it.
        AddFlashSprite(
            texture,
            FlashWidth,
            new Color(1f, 0.95f, 0.82f, 0f),
            1f,
            random.RandfRange(-0.30f, 0.30f),
            0.10f);
        AddFlashSprite(
            texture,
            CoolFlashWidth,
            new Color(0.52f, 0.80f, 1f, 0f),
            0.62f,
            random.RandfRange(-0.45f, 0.45f),
            0.14f);
    }

    private void AddFlashSprite(Texture2D texture, float targetWidth, Color tint, float peakAlpha, float rotation, float expandSeconds)
    {
        float scale = targetWidth / texture.GetWidth();
        var sprite = new Sprite2D
        {
            Texture = texture,
            Material = Additive(),
            Modulate = tint,
            Scale = Vector2.One * (scale * 0.40f),
            Rotation = rotation,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(sprite);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(sprite, "scale", Vector2.One * scale, expandSeconds)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(sprite, "modulate:a", peakAlpha, 0.03f);
        tween.TweenProperty(sprite, "modulate:a", 0f, LifetimeSeconds - 0.08f).SetDelay(0.06f);
    }

    /// <summary>The golden slash bursts through the target: it stretches wide and thin as it fades.</summary>
    private void AddSlashEcho(RandomNumberGenerator random)
    {
        var texture = LoadTexture(SlashPath);
        if (texture == null) return;

        float scale = SlashEchoWidth / texture.GetWidth();
        float rotation = random.RandfRange(-0.08f, 0.08f);

        AddSlashLayer(LoadTexture(SlashBloomPath), new Color(1f, 0.78f, 0.40f, 0f), 0.58f, scale * 1.04f, rotation);
        AddSlashLayer(texture, new Color(1f, 0.97f, 0.88f, 0f), 1f, scale, rotation);
    }

    private void AddSlashLayer(Texture2D? texture, Color tint, float peakAlpha, float scale, float rotation)
    {
        if (texture == null) return;

        var sprite = new Sprite2D
        {
            Texture = texture,
            Material = Additive(),
            Modulate = tint,
            Scale = new Vector2(scale * 0.72f, scale * 0.88f),
            Rotation = rotation,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(sprite);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(sprite, "scale", new Vector2(scale * 1.14f, scale * 0.40f), 0.26f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(sprite, "modulate:a", peakAlpha, 0.03f);
        tween.TweenProperty(sprite, "modulate:a", 0f, 0.26f).SetDelay(0.05f);
    }

    private void AddGlow()
    {
        var texture = LoadTexture(GlowPath);
        if (texture == null) return;

        float scale = 780f / texture.GetWidth();
        var glow = new Sprite2D
        {
            Texture = texture,
            Material = Additive(),
            Modulate = new Color(0.46f, 0.76f, 1f, 0f),
            Scale = Vector2.One * scale * 0.42f,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(glow);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(glow, "scale", Vector2.One * scale, 0.52f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(glow, "modulate:a", 0.26f, 0.06f);
        tween.TweenProperty(glow, "modulate:a", 0f, 0.42f).SetDelay(0.08f);
    }

    private void AddRippleRings()
    {
        // Three elliptical rings read as ripples spreading across a water surface.
        AddRipple(new Vector2(RippleRadiusX, RippleRadiusY), 5.0f, new Color(0.68f, 0.90f, 1f, 1f), 0.35f, 1.55f, 0f, 0.46f, 0.90f, 6f);
        AddRipple(new Vector2(RippleRadiusX, RippleRadiusY), 3.5f, new Color(1f, 0.92f, 0.70f, 1f), 0.30f, 1.35f, 0.045f, 0.40f, 0.70f, 2f);
        AddRipple(new Vector2(RippleRadiusX, RippleRadiusY), 3.0f, new Color(0.78f, 0.96f, 1f, 1f), 0.28f, 1.80f, 0.10f, 0.50f, 0.55f, 10f);
    }

    private void AddRipple(Vector2 radius, float width, Color color, float fromScale, float toScale, float delay, float duration, float peakAlpha, float offsetY)
    {
        var ring = new Line2D
        {
            Points = EllipsePoints(radius.X, radius.Y, RippleSegments),
            Closed = true,
            Width = width,
            DefaultColor = color,
            Material = Additive(),
            Position = new Vector2(0f, offsetY),
            Scale = Vector2.One * fromScale,
            Modulate = new Color(1f, 1f, 1f, 0f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        AddChild(ring);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(ring, "scale", Vector2.One * toScale, duration)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(ring, "modulate:a", peakAlpha, 0.05f).SetDelay(delay);
        tween.TweenProperty(ring, "modulate:a", 0f, duration - 0.06f).SetDelay(delay + 0.06f);
        tween.TweenProperty(ring, "width", width * 0.30f, duration)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.Chain().TweenCallback(Callable.From(() => ring.QueueFreeSafely()));
    }

    private void AddHaloRing()
    {
        const float radius = 128f;
        const float width = 4.0f;
        const float duration = 0.42f;

        var points = new Vector2[HaloSegments];
        for (int i = 0; i < HaloSegments; i++)
        {
            float angle = Mathf.Tau * i / HaloSegments;
            points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }

        var ring = new Line2D
        {
            Points = points,
            Closed = true,
            Width = width,
            DefaultColor = new Color(0.64f, 0.88f, 1f, 1f),
            Material = Additive(),
            Scale = Vector2.One * 0.25f,
            Modulate = new Color(1f, 1f, 1f, 0f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        AddChild(ring);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(ring, "scale", Vector2.One * 1.55f, duration)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(ring, "modulate:a", 0.70f, 0.04f);
        tween.TweenProperty(ring, "modulate:a", 0f, duration - 0.06f).SetDelay(0.06f);
        tween.TweenProperty(ring, "width", width * 0.35f, duration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.Chain().TweenCallback(Callable.From(() => ring.QueueFreeSafely()));
    }

    private void AddSparks(RandomNumberGenerator random)
    {
        for (int i = 0; i < SparkCount; i++)
        {
            float angle = Mathf.Tau * i / SparkCount + random.RandfRange(-0.16f, 0.16f);
            float length = random.RandfRange(72f, 150f);
            float width = random.RandfRange(3f, 6f);
            Color color = i % 2 == 0
                ? new Color(1f, 0.86f, 0.55f, 1f)
                : new Color(0.62f, 0.88f, 1f, 1f);

            var spark = new Line2D
            {
                Points = new[] { new Vector2(0f, 0f), new Vector2(length, 0f) },
                Width = width,
                DefaultColor = color,
                Material = Additive(),
                Rotation = angle,
                Scale = new Vector2(0.30f, 1f),
                Antialiased = true,
            };
            AddChild(spark);

            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            spark.Position = direction * 18f;
            var finish = direction * random.RandfRange(90f, 170f);

            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(spark, "position", finish, LifetimeSeconds - 0.10f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(spark, "scale:x", 1f, 0.08f);
            tween.TweenProperty(spark, "modulate:a", 0f, LifetimeSeconds - 0.16f).SetDelay(0.12f);
        }
    }

    private void AddSparkles()
    {
        var texture = LoadTexture(SparkPath);
        if (texture == null) return;

        var gradient = new Gradient();
        gradient.SetColor(0, new Color(1f, 0.95f, 0.75f, 0f));
        gradient.AddPoint(0.08f, new Color(1f, 0.98f, 0.88f, 1f));
        gradient.AddPoint(0.45f, new Color(0.72f, 0.92f, 1f, 0.85f));
        gradient.SetColor(1, new Color(0.50f, 0.80f, 1f, 0f));

        AddChild(new CpuParticles2D
        {
            Texture = texture,
            Material = Additive(),
            Emitting = true,
            OneShot = true,
            Explosiveness = 0.92f,
            Amount = 26,
            Lifetime = 0.62f,
            LocalCoords = true,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 24f,
            Direction = new Vector2(0f, -1f),
            Spread = 180f,
            Gravity = new Vector2(0f, 140f),
            InitialVelocityMin = 150f,
            InitialVelocityMax = 380f,
            DampingMin = 50f,
            DampingMax = 130f,
            AngularVelocityMin = -180f,
            AngularVelocityMax = 180f,
            ScaleAmountMin = 0.22f,
            ScaleAmountMax = 0.52f,
            ColorRamp = gradient,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        });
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

    private static CanvasItemMaterial Additive()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    private static Texture2D? LoadTexture(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("Missing HuanDieLianYi impact VFX texture: " + path);
            return null;
        }

        return ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
    }
}
