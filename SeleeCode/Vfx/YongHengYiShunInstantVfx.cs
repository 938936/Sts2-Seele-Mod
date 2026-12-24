using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// The single instant of 「永恒=一瞬」, spawned at the target on the damage frame. A razor-thin
/// blue-white starlight line flashes from the caster's supernova straight through the target, a
/// huge refracted supernova bursts on the target, and the frozen astrolabe shatters into ring arcs
/// and crystal shards that fly outward and hang in the stopped time before fading. Also spawns one
/// short white cut glint, shock rings, radial rays and frozen glint particles. Everything is fixed
/// size and additive; the node frees itself after <see cref="LifetimeSeconds"/>.
/// </summary>
public partial class YongHengYiShunInstantVfx : Node2D
{
    public const float LifetimeSeconds = 1.0f;

    private const int RingSegments = 72;
    private const int ClockArcCount = 6;
    private const int ShardCount = 14;
    private const int RayCount = 12;

    private Vector2 _targetPoint;
    private Vector2 _beamStart;

    public static YongHengYiShunInstantVfx Create(Vector2 starPoint, Vector2 targetPoint)
    {
        return new YongHengYiShunInstantVfx
        {
            _targetPoint = targetPoint,
            _beamStart = starPoint - targetPoint,
        };
    }

    public override void _Ready()
    {
        GlobalPosition = _targetPoint;
        var random = new RandomNumberGenerator();
        random.Randomize();

        AddInstantBeam();
        AddHalo();
        AddTargetStar(random);
        AddFlash();
        AddCutGlints();
        AddShockRings();
        AddClockShards(random);
        AddCrystalShards(random);
        AddRays(random);
        AddGlintParticles();

        var freeTween = CreateTween();
        freeTween.TweenInterval(LifetimeSeconds);
        freeTween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    /// <summary>The instantaneous blade: full-length star line from the caster's sky to the target.</summary>
    private void AddInstantBeam()
    {
        AddBeamLayer(28f, new Color(0.20f, 0.50f, 1f, 1f), 0.20f, 0.36f, 0.34f);
        AddBeamLayer(11f, new Color(0.48f, 0.82f, 1f, 1f), 0.58f, 0.38f, 0.32f);
        AddBeamLayer(4.2f, new Color(0.96f, 0.99f, 1f, 1f), 1.0f, 0.40f, 0.30f);
    }

    private void AddBeamLayer(float width, Color color, float peakAlpha, float fadeDuration, float fadeDelay)
    {
        var gradient = new Gradient();
        gradient.SetColor(0, new Color(color.R, color.G, color.B, 0f));
        gradient.AddPoint(0.16f, new Color(color.R, color.G, color.B, peakAlpha * 0.28f));
        gradient.AddPoint(0.58f, new Color(color.R, color.G, color.B, peakAlpha * 0.72f));
        gradient.SetColor(1, new Color(color.R, color.G, color.B, peakAlpha));

        var line = new Line2D
        {
            Points = new[] { _beamStart, Vector2.Zero },
            Width = width,
            Gradient = gradient,
            DefaultColor = color,
            Material = YongHengYiShunArt.Additive(),
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            Antialiased = true,
            Modulate = new Color(1f, 1f, 1f, 1f),
        };
        AddChild(line);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(line, "modulate:a", 0f, fadeDuration)
            .SetDelay(fadeDelay)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.In);
        tween.TweenProperty(line, "width", width * 0.25f, fadeDuration + fadeDelay)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
    }

    private void AddHalo()
    {
        var texture = YongHengYiShunArt.Load(YongHengYiShunArt.GlowPath);
        if (texture == null) return;

        float scale = 980f / texture.GetWidth();
        var glow = new Sprite2D
        {
            Texture = texture,
            Material = YongHengYiShunArt.Additive(),
            Modulate = new Color(0.40f, 0.70f, 1f, 0f),
            Scale = Vector2.One * (scale * 0.42f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(glow);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(glow, "scale", Vector2.One * scale, 0.30f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(glow, "modulate:a", 0.30f, 0.05f);
        tween.TweenProperty(glow, "modulate:a", 0f, 0.56f).SetDelay(0.08f);
    }

    private void AddTargetStar(RandomNumberGenerator random)
    {
        var core = YongHengYiShunArt.Load(YongHengYiShunArt.StarPath);
        var bloomTexture = YongHengYiShunArt.Load(YongHengYiShunArt.StarBloomPath);
        if (core == null) return;

        float rotation = random.RandfRange(-0.18f, 0.18f) + 0.22f;
        float coreScale = 660f / core.GetWidth();

        if (bloomTexture != null)
        {
            float bloomScale = 740f / bloomTexture.GetWidth();
            var bloom = new Sprite2D
            {
                Texture = bloomTexture,
                Material = YongHengYiShunArt.Additive(),
                Modulate = new Color(0.36f, 0.66f, 1f, 0.64f),
                Scale = Vector2.One * (bloomScale * 0.46f),
                Rotation = rotation - 0.10f,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(bloom);

            var bloomTween = CreateTween();
            bloomTween.SetParallel(true);
            bloomTween.TweenProperty(bloom, "scale", Vector2.One * (bloomScale * 1.08f), 0.16f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            bloomTween.TweenProperty(bloom, "rotation", rotation - 0.03f, 0.30f)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
            bloomTween.TweenProperty(bloom, "modulate:a", 0f, 0.66f)
                .SetDelay(0.12f)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.In);
        }

        var star = new Sprite2D
        {
            Texture = core,
            Material = YongHengYiShunArt.Additive(),
            Modulate = new Color(0.94f, 0.98f, 1f, 1f),
            Scale = Vector2.One * (coreScale * 0.40f),
            Rotation = rotation,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(star);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(star, "scale", Vector2.One * coreScale, 0.13f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(star, "rotation", rotation + 0.11f, 0.75f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(star, "modulate:a", 0f, 0.64f)
            .SetDelay(0.12f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.In);
    }

    private void AddFlash()
    {
        var texture = YongHengYiShunArt.Load(YongHengYiShunArt.FlashPath);
        if (texture == null) return;

        float scale = 600f / texture.GetWidth();
        var flash = new Sprite2D
        {
            Texture = texture,
            Material = YongHengYiShunArt.Additive(),
            Modulate = new Color(0.88f, 0.96f, 1f, 0.86f),
            Scale = Vector2.One * (scale * 0.46f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(flash);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(flash, "scale", Vector2.One * (scale * 1.04f), 0.14f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(flash, "modulate:a", 0f, 0.18f);
    }

    /// <summary>A long horizontal blade glint and a short crossing cut through the target.</summary>
    private void AddCutGlints()
    {
        AddCutLine(288f, -0.10f, 6.0f, new Color(0.94f, 0.99f, 1f, 1f), 0.94f, 0.24f, 0.04f);
        AddCutLine(322f, -0.10f, 15.0f, new Color(0.34f, 0.68f, 1f, 1f), 0.38f, 0.28f, 0.04f);
        AddCutLine(150f, 0.62f, 3.2f, new Color(0.80f, 0.93f, 1f, 1f), 0.78f, 0.18f, 0.02f);
    }

    private void AddCutLine(float halfLength, float rotation, float width, Color color, float peakAlpha, float fadeDuration, float fadeDelay)
    {
        var gradient = new Gradient();
        gradient.SetColor(0, new Color(color.R, color.G, color.B, 0f));
        gradient.AddPoint(0.32f, new Color(color.R, color.G, color.B, peakAlpha * 0.55f));
        gradient.AddPoint(0.5f, new Color(color.R, color.G, color.B, peakAlpha));
        gradient.AddPoint(0.68f, new Color(color.R, color.G, color.B, peakAlpha * 0.55f));
        gradient.SetColor(1, new Color(color.R, color.G, color.B, 0f));

        var line = new Line2D
        {
            Points = new[] { new Vector2(-halfLength, 0f), new Vector2(halfLength, 0f) },
            Width = width,
            Gradient = gradient,
            DefaultColor = color,
            Material = YongHengYiShunArt.Additive(),
            Rotation = rotation,
            Scale = new Vector2(0.18f, 1f),
            Modulate = new Color(1f, 1f, 1f, 1f),
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            Antialiased = true,
        };
        AddChild(line);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(line, "scale:x", 1f, 0.09f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(line, "modulate:a", 0f, fadeDuration)
            .SetDelay(fadeDelay)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.In);
        tween.TweenProperty(line, "width", width * 0.35f, fadeDuration + fadeDelay);
    }

    private void AddShockRings()
    {
        AddRing(38f, 4.4f, new Color(0.78f, 0.94f, 1f, 1f), 0.90f, 0f, 0.42f, 0.0f);
        AddRing(34f, 3.2f, new Color(0.58f, 0.64f, 1f, 1f), 0.72f, 0.045f, 0.40f, 0.0f);
        AddRing(28f, 2.0f, new Color(0.46f, 0.76f, 1f, 1f), 0.46f, 0.09f, 0.48f, 0.0f);
    }

    private void AddRing(float baseRadius, float width, Color color, float peakAlpha, float delay, float duration, float offsetY)
    {
        float toScale = baseRadius < 30f ? 6.4f : baseRadius < 36f ? 4.4f : 3.9f;
        var ring = new Line2D
        {
            Points = YongHengYiShunArt.CirclePoints(baseRadius, RingSegments),
            Closed = true,
            Width = width,
            DefaultColor = color,
            Material = YongHengYiShunArt.Additive(),
            Position = new Vector2(0f, offsetY),
            Scale = Vector2.One * 0.72f,
            Modulate = new Color(1f, 1f, 1f, 0f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        AddChild(ring);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(ring, "scale", Vector2.One * toScale, duration)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(ring, "modulate:a", peakAlpha, 0.04f).SetDelay(delay);
        tween.TweenProperty(ring, "modulate:a", 0f, duration - 0.05f).SetDelay(delay + 0.05f);
        tween.TweenProperty(ring, "width", width * 0.3f, duration)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
    }

    /// <summary>Broken arcs of the frozen clock fly outward and hang in the stopped instant.</summary>
    private void AddClockShards(RandomNumberGenerator random)
    {
        for (int i = 0; i < ClockArcCount; i++)
        {
            float angle = Mathf.Tau * i / ClockArcCount + random.RandfRange(-0.22f, 0.22f);
            var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            bool cool = i % 2 == 0;
            var color = cool ? new Color(0.52f, 0.82f, 1f, 1f) : new Color(0.86f, 0.95f, 1f, 1f);
            var arc = new Line2D
            {
                Points = YongHengYiShunArt.ArcPoints(98f, -0.40f, 0.80f, 16),
                Width = 3.8f,
                DefaultColor = color,
                Material = YongHengYiShunArt.Additive(),
                Rotation = angle,
                Scale = Vector2.One * 0.58f,
                Modulate = new Color(1f, 1f, 1f, 0f),
                JointMode = Line2D.LineJointMode.Round,
                BeginCapMode = Line2D.LineCapMode.Round,
                EndCapMode = Line2D.LineCapMode.Round,
                Antialiased = true,
            };
            AddChild(arc);

            float distance = random.RandfRange(46f, 96f);
            float spin = random.RandfRange(-0.62f, 0.62f);
            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(arc, "position", dir * distance, 0.17f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(arc, "rotation", angle + spin, 0.24f)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(arc, "scale", Vector2.One, 0.13f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(arc, "modulate:a", 0.86f, 0.03f);
            tween.TweenProperty(arc, "modulate:a", 0f, 0.46f)
                .SetDelay(0.36f)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.In);
        }
    }

    private void AddCrystalShards(RandomNumberGenerator random)
    {
        var texture = YongHengYiShunArt.Load(YongHengYiShunArt.ShardPath);
        if (texture == null) return;

        for (int i = 0; i < ShardCount; i++)
        {
            float angle = Mathf.Tau * i / ShardCount + random.RandfRange(-0.20f, 0.20f);
            var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            float size = random.RandfRange(0.30f, 0.60f);
            float distance = random.RandfRange(104f, 214f);
            float startRot = angle + Mathf.Pi * 0.5f + random.RandfRange(-0.35f, 0.35f);
            float spin = random.RandfRange(-0.70f, 0.70f);

            var shard = new Sprite2D
            {
                Texture = texture,
                Material = YongHengYiShunArt.Additive(),
                Modulate = new Color(0.78f, 0.93f, 1f, 0.92f),
                Position = dir * 18f,
                Rotation = startRot,
                Scale = Vector2.One * (size * 0.24f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(shard);

            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(shard, "position", dir * distance, 0.16f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(shard, "rotation", startRot + spin, 0.22f)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(shard, "scale", Vector2.One * size, 0.11f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(shard, "modulate:a", 0f, 0.44f)
                .SetDelay(0.38f)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.In);
        }
    }

    private void AddRays(RandomNumberGenerator random)
    {
        for (int i = 0; i < RayCount; i++)
        {
            float angle = Mathf.Tau * i / RayCount + random.RandfRange(-0.13f, 0.13f);
            var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            float length = random.RandfRange(128f, 236f);
            float width = random.RandfRange(2.0f, 3.6f);
            Color color = i % 3 == 0
                ? new Color(0.66f, 0.62f, 1f, 1f)
                : i % 3 == 1
                    ? new Color(0.54f, 0.84f, 1f, 1f)
                    : new Color(0.96f, 0.99f, 1f, 1f);

            var line = new Line2D
            {
                Points = new[] { Vector2.Zero, new Vector2(length, 0f) },
                Width = width,
                DefaultColor = color,
                Material = YongHengYiShunArt.Additive(),
                Rotation = angle,
                Position = dir * 24f,
                Scale = new Vector2(0.08f, 1f),
                Modulate = new Color(1f, 1f, 1f, 0f),
                JointMode = Line2D.LineJointMode.Round,
                BeginCapMode = Line2D.LineCapMode.Round,
                EndCapMode = Line2D.LineCapMode.Round,
                Antialiased = true,
            };
            AddChild(line);

            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(line, "scale:x", 1f, 0.13f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(line, "modulate:a", 0.86f, 0.025f);
            tween.TweenProperty(line, "modulate:a", 0f, 0.28f).SetDelay(0.13f);
        }
    }

    private void AddGlintParticles()
    {
        var texture = YongHengYiShunArt.Load(YongHengYiShunArt.GlintPath);
        if (texture == null) return;

        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0.84f, 0.95f, 1f, 0f));
        gradient.AddPoint(0.06f, new Color(0.98f, 1f, 1f, 1f));
        gradient.AddPoint(0.58f, new Color(0.62f, 0.86f, 1f, 0.88f));
        gradient.SetColor(1, new Color(0.40f, 0.66f, 1f, 0f));

        AddChild(new CpuParticles2D
        {
            Texture = texture,
            Material = YongHengYiShunArt.Additive(),
            Position = Vector2.Zero,
            Emitting = true,
            OneShot = true,
            Explosiveness = 0.98f,
            Amount = 26,
            Lifetime = 0.80f,
            LocalCoords = true,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 24f,
            Direction = new Vector2(0f, -1f),
            Spread = 180f,
            Gravity = Vector2.Zero,
            // High damping makes the glints shoot out and then hang almost still: time has stopped.
            InitialVelocityMin = 240f,
            InitialVelocityMax = 520f,
            DampingMin = 1150f,
            DampingMax = 1650f,
            AngularVelocityMin = -180f,
            AngularVelocityMax = 180f,
            ScaleAmountMin = 0.16f,
            ScaleAmountMax = 0.34f,
            ColorRamp = gradient,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        });
    }
}
