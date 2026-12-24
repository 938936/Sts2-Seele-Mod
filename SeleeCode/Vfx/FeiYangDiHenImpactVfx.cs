using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Hit frame of one 「飞漾涤痕」 wave: a cyan-white radial flash, an echo of the crescent wave,
/// expanding elliptical water ripples, radial streaks, splashing droplets and diamond sparkles.
/// The third wave is the purifying finisher: larger flash, a second wide wave echo, four ripple
/// rings and a heavier splash. Spawned on the same frame the damage is dealt; every size is fixed
/// so the hit reads identically against every enemy.
/// </summary>
public partial class FeiYangDiHenImpactVfx : Node2D
{
    private const string FlashPath = MainFile.ResPath + "/images/scenes/vfx/fei_yang_impact.png";
    private const string WavePath = MainFile.ResPath + "/images/scenes/vfx/fei_yang_wave.png";
    private const string WaveBloomPath = MainFile.ResPath + "/images/scenes/vfx/fei_yang_wave_bloom.png";
    private const string GlowPath = MainFile.ResPath + "/images/scenes/vfx/soft_glow.png";
    private const string DropPath = MainFile.ResPath + "/images/scenes/vfx/fei_yang_drop.png";
    private const string SparkPath = MainFile.ResPath + "/images/scenes/vfx/fei_yang_spark.png";

    /// <summary>How long the hit effects live; the director outlives them by a short tail.</summary>
    public const float LifetimeSeconds = 0.58f;
    private const float FinisherLifetimeSeconds = 0.66f;

    private const float FlashWidth = 400f;
    private const float CoolFlashWidth = 600f;
    private const float FinisherFlashWidth = 560f;
    private const float FinisherCoolFlashWidth = 840f;
    private const float EchoWidth = 640f;
    private const float FinisherEchoWidth = 880f;

    private const int RippleSegments = 64;
    private const int HaloSegments = 56;

    private Vector2 _point;
    private int _hitIndex;
    private bool _finisher;
    private float _lifetime;

    public static FeiYangDiHenImpactVfx Create(Vector2 point, int hitIndex, bool finisher)
    {
        return new FeiYangDiHenImpactVfx { _point = point, _hitIndex = hitIndex, _finisher = finisher };
    }

    public override void _Ready()
    {
        GlobalPosition = _point;
        _lifetime = _finisher ? FinisherLifetimeSeconds : LifetimeSeconds;

        var random = new RandomNumberGenerator();
        random.Randomize();

        AddFlash(random);
        AddWaveEcho(random);
        AddGlow();
        AddRippleRings();
        if (_finisher)
        {
            AddHaloRing();
        }
        AddSparks(random);
        AddSplashParticles();
        AddSparkleParticles();

        var tween = CreateTween();
        tween.TweenInterval(_lifetime + 0.16f);
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    private void AddFlash(RandomNumberGenerator random)
    {
        var texture = LoadTexture(FlashPath);
        if (texture == null) return;

        if (_finisher)
        {
            AddFlashSprite(texture, FinisherFlashWidth, new Color(0.90f, 0.99f, 1f, 0f), 1f, random.RandfRange(-0.28f, 0.28f), 0.10f);
            AddFlashSprite(texture, FinisherCoolFlashWidth, new Color(0.34f, 0.74f, 1f, 0f), 0.62f, random.RandfRange(-0.42f, 0.42f), 0.15f);
        }
        else
        {
            AddFlashSprite(texture, FlashWidth, new Color(0.86f, 0.98f, 1f, 0f), 0.95f, random.RandfRange(-0.35f, 0.35f), 0.09f);
            AddFlashSprite(texture, CoolFlashWidth, new Color(0.32f, 0.70f, 1f, 0f), 0.56f, random.RandfRange(-0.50f, 0.50f), 0.13f);
        }
    }

    private void AddFlashSprite(Texture2D texture, float targetWidth, Color tint, float peakAlpha, float rotation, float expandSeconds)
    {
        float scale = targetWidth / texture.GetWidth();
        var sprite = new Sprite2D
        {
            Texture = texture,
            Material = Additive(),
            Modulate = tint,
            Scale = Vector2.One * (scale * 0.38f),
            Rotation = rotation,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(sprite);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(sprite, "scale", Vector2.One * scale, expandSeconds)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(sprite, "modulate:a", peakAlpha, 0.03f);
        tween.TweenProperty(sprite, "modulate:a", 0f, _lifetime - 0.08f).SetDelay(0.06f);
    }

    private void AddWaveEcho(RandomNumberGenerator random)
    {
        var texture = LoadTexture(WavePath);
        var bloom = LoadTexture(WaveBloomPath);
        if (texture == null) return;

        float rotation = _finisher
            ? 0.02f
            : _hitIndex % 2 == 0 ? 0.42f : -0.42f;
        rotation += random.RandfRange(-0.035f, 0.035f);

        if (_finisher)
        {
            AddSlashLayer(bloom, new Color(0.28f, 0.70f, 1f, 0f), 0.56f, FinisherEchoWidth, rotation, 0.34f, 0.02f);
            AddSlashLayer(texture, new Color(0.84f, 0.97f, 1f, 0f), 0.96f, FinisherEchoWidth, rotation, 0.34f, 0f);
            AddSlashLayer(bloom, new Color(0.26f, 0.68f, 1f, 0f), 0.42f, FinisherEchoWidth * 0.86f, -0.12f, 0.30f, 0.05f);
            AddSlashLayer(texture, new Color(0.70f, 0.92f, 1f, 0f), 0.64f, FinisherEchoWidth * 0.86f, -0.12f, 0.30f, 0.05f);
        }
        else
        {
            AddSlashLayer(bloom, new Color(0.28f, 0.70f, 1f, 0f), 0.54f, EchoWidth, rotation, 0.27f, 0f);
            AddSlashLayer(texture, new Color(0.84f, 0.97f, 1f, 0f), 0.92f, EchoWidth, rotation, 0.27f, 0f);
        }
    }

    private void AddSlashLayer(Texture2D? texture, Color tint, float peakAlpha, float targetWidth, float rotation, float duration, float delay)
    {
        if (texture == null) return;

        float scale = targetWidth / texture.GetWidth();
        var sprite = new Sprite2D
        {
            Texture = texture,
            Material = Additive(),
            Modulate = tint,
            Scale = Vector2.One * scale * 0.94f,
            Rotation = rotation,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(sprite);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(sprite, "scale", new Vector2(scale * 1.20f, scale * 0.42f), duration)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(sprite, "modulate:a", peakAlpha, 0.03f).SetDelay(delay);
        tween.TweenProperty(sprite, "modulate:a", 0f, duration - 0.05f).SetDelay(delay + 0.05f);
    }

    private void AddGlow()
    {
        var texture = LoadTexture(GlowPath);
        if (texture == null) return;

        float targetWidth = _finisher ? 960f : 760f;
        float scale = targetWidth / texture.GetWidth();
        var glow = new Sprite2D
        {
            Texture = texture,
            Material = Additive(),
            Modulate = new Color(0.34f, 0.74f, 1f, 0f),
            Scale = Vector2.One * scale * 0.42f,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(glow);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(glow, "scale", Vector2.One * scale, 0.50f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(glow, "modulate:a", _finisher ? 0.28f : 0.22f, 0.06f);
        tween.TweenProperty(glow, "modulate:a", 0f, _lifetime - 0.12f).SetDelay(0.08f);
    }

    private void AddRippleRings()
    {
        // Flat elliptical rings read as ripples spreading across a water surface at the target.
        if (_finisher)
        {
            AddRipple(new Vector2(230f, 92f), 5.6f, new Color(0.76f, 0.94f, 1f, 1f), 0.34f, 1.92f, 0f, 0.54f, 0.92f, 6f);
            AddRipple(new Vector2(230f, 92f), 4.0f, new Color(0.46f, 0.84f, 1f, 1f), 0.30f, 1.60f, 0.04f, 0.46f, 0.78f, 2f);
            AddRipple(new Vector2(250f, 100f), 3.2f, new Color(0.86f, 0.98f, 1f, 1f), 0.28f, 2.10f, 0.10f, 0.58f, 0.58f, 10f);
            AddRipple(new Vector2(240f, 96f), 3.0f, new Color(0.38f, 0.76f, 1f, 1f), 0.26f, 1.78f, 0.17f, 0.52f, 0.52f, -4f);
        }
        else
        {
            AddRipple(new Vector2(196f, 82f), 5.0f, new Color(0.74f, 0.94f, 1f, 1f), 0.34f, 1.56f, 0f, 0.44f, 0.90f, 5f);
            AddRipple(new Vector2(196f, 82f), 3.4f, new Color(0.46f, 0.82f, 1f, 1f), 0.30f, 1.34f, 0.04f, 0.39f, 0.70f, 1f);
        }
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
        tween.TweenProperty(ring, "width", width * 0.28f, duration)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.Chain().TweenCallback(Callable.From(() => ring.QueueFreeSafely()));
    }

    private void AddHaloRing()
    {
        const float radius = 150f;
        const float width = 4.6f;
        const float duration = 0.50f;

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
            DefaultColor = new Color(0.72f, 0.93f, 1f, 1f),
            Material = Additive(),
            Scale = Vector2.One * 0.25f,
            Modulate = new Color(1f, 1f, 1f, 0f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        AddChild(ring);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(ring, "scale", Vector2.One * 1.68f, duration)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(ring, "modulate:a", 0.72f, 0.04f);
        tween.TweenProperty(ring, "modulate:a", 0f, duration - 0.06f).SetDelay(0.06f);
        tween.TweenProperty(ring, "width", width * 0.32f, duration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.Chain().TweenCallback(Callable.From(() => ring.QueueFreeSafely()));
    }

    private void AddSparks(RandomNumberGenerator random)
    {
        int count = _finisher ? 16 : 10;
        for (int i = 0; i < count; i++)
        {
            float angle = Mathf.Tau * i / count + random.RandfRange(-0.15f, 0.15f);
            float length = _finisher ? random.RandfRange(96f, 205f) : random.RandfRange(68f, 146f);
            float width = _finisher ? random.RandfRange(4f, 7.5f) : random.RandfRange(3f, 5.5f);
            Color color = i % 2 == 0
                ? new Color(0.82f, 0.97f, 1f, 1f)
                : new Color(0.42f, 0.80f, 1f, 1f);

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
            spark.Position = direction * (_finisher ? 24f : 18f);
            var finish = direction * (_finisher ? random.RandfRange(120f, 230f) : random.RandfRange(88f, 168f));

            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(spark, "position", finish, _lifetime - 0.12f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(spark, "scale:x", 1f, 0.08f);
            tween.TweenProperty(spark, "modulate:a", 0f, _lifetime - 0.18f).SetDelay(0.14f);
        }
    }

    private void AddSplashParticles()
    {
        var texture = LoadTexture(DropPath);
        if (texture == null) return;

        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0.88f, 0.98f, 1f, 0f));
        gradient.AddPoint(0.08f, new Color(0.96f, 1f, 1f, 1f));
        gradient.AddPoint(0.45f, new Color(0.58f, 0.88f, 1f, 0.90f));
        gradient.SetColor(1, new Color(0.32f, 0.68f, 1f, 0f));

        AddChild(new CpuParticles2D
        {
            Texture = texture,
            Material = Additive(),
            Emitting = true,
            OneShot = true,
            Explosiveness = 0.94f,
            Amount = _finisher ? 22 : 12,
            Lifetime = 0.64f,
            LocalCoords = true,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = _finisher ? 34f : 24f,
            Direction = new Vector2(0f, -1f),
            Spread = 180f,
            Gravity = new Vector2(0f, 520f),
            InitialVelocityMin = _finisher ? 190f : 150f,
            InitialVelocityMax = _finisher ? 470f : 380f,
            DampingMin = 40f,
            DampingMax = 110f,
            AngularVelocityMin = -140f,
            AngularVelocityMax = 140f,
            ScaleAmountMin = _finisher ? 0.24f : 0.18f,
            ScaleAmountMax = _finisher ? 0.48f : 0.38f,
            ColorRamp = gradient,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        });
    }

    private void AddSparkleParticles()
    {
        var texture = LoadTexture(SparkPath);
        if (texture == null) return;

        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0.92f, 0.99f, 1f, 0f));
        gradient.AddPoint(0.08f, new Color(0.98f, 1f, 1f, 1f));
        gradient.AddPoint(0.45f, new Color(0.66f, 0.92f, 1f, 0.85f));
        gradient.SetColor(1, new Color(0.38f, 0.74f, 1f, 0f));

        AddChild(new CpuParticles2D
        {
            Texture = texture,
            Material = Additive(),
            Emitting = true,
            OneShot = true,
            Explosiveness = 0.92f,
            Amount = _finisher ? 28 : 16,
            Lifetime = 0.60f,
            LocalCoords = true,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = _finisher ? 30f : 22f,
            Direction = new Vector2(0f, -1f),
            Spread = 180f,
            Gravity = new Vector2(0f, 90f),
            InitialVelocityMin = 160f,
            InitialVelocityMax = 420f,
            DampingMin = 60f,
            DampingMax = 150f,
            AngularVelocityMin = -180f,
            AngularVelocityMax = 180f,
            ScaleAmountMin = _finisher ? 0.24f : 0.18f,
            ScaleAmountMax = _finisher ? 0.54f : 0.44f,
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
            MainFile.Logger.Warn("Missing FeiYangDiHen impact VFX texture: " + path);
            return null;
        }

        return ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
    }
}
