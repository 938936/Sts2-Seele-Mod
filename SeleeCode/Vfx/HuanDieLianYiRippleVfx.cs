using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// 「叠加」 draw feedback of 「幻蝶涟漪」: a second wave of ice-blue ripples spreads from the target
/// while two small glowing butterflies (one ice-blue, one gold-white) peel off the impact and
/// flutter back to the caster's hand, landing together at <see cref="TravelSeconds"/>. Spawned only
/// when the card's 叠加 draw actually triggers.
/// </summary>
public partial class HuanDieLianYiRippleVfx : Node2D
{
    private const string WingPath = MainFile.ResPath + "/images/scenes/vfx/huan_die_wing.png";
    private const string WingBloomPath = MainFile.ResPath + "/images/scenes/vfx/huan_die_wing_bloom.png";
    private const string GlowPath = MainFile.ResPath + "/images/scenes/vfx/soft_glow.png";
    private const string SparkPath = MainFile.ResPath + "/images/scenes/vfx/huan_die_spark.png";

    /// <summary>Time for the two butterflies to reach the caster's hand.</summary>
    public const float TravelSeconds = 0.42f;

    private const float ButterflyWidthA = 96f;
    private const float ButterflyWidthB = 80f;
    private const float RippleRadiusX = 170f;
    private const float RippleRadiusY = 98f;
    private const int RippleSegments = 64;

    private sealed class DrawButterfly
    {
        public Node2D Root = null!;
        public Sprite2D? Core;
        public Sprite2D? Bloom;
        public CpuParticles2D? Trail;
        public Vector2 Control;
        public float Delay;
        public float Phase;
        public Color Tint;
    }

    private Vector2 _from;
    private Vector2 _to;
    private Vector2 _controlA;
    private Vector2 _controlB;
    private float _duration;

    private readonly List<DrawButterfly> _butterflies = new();
    private float _age;

    public static HuanDieLianYiRippleVfx Create(Vector2 from, Vector2 to, float duration)
    {
        Vector2 delta = to - from;
        Vector2 mid = (from + to) * 0.5f;
        Vector2 up = new Vector2(-delta.Y, delta.X).Normalized();
        if (up.Y > 0f)
        {
            up = -up;
        }

        float distance = delta.Length();
        return new HuanDieLianYiRippleVfx
        {
            _from = from,
            _to = to,
            _controlA = mid + up * Mathf.Clamp(distance * 0.22f, 70f, 150f),
            _controlB = mid - up * Mathf.Clamp(distance * 0.14f, 40f, 90f),
            _duration = Mathf.Max(duration, 0.10f),
        };
    }

    public override void _Ready()
    {
        GlobalPosition = _from;

        AddRippleFlash();
        AddRipples();

        var wingTexture = LoadTexture(WingPath);
        var bloomTexture = LoadTexture(WingBloomPath);
        var sparkTexture = LoadTexture(SparkPath);

        if (wingTexture != null)
        {
            // Two glowing butterflies: ice-blue (foreground) and gold-white (echoing the slash).
            BuildButterfly(
                wingTexture,
                bloomTexture,
                sparkTexture,
                _controlA,
                0f,
                0f,
                ButterflyWidthA,
                new Color(0.78f, 0.94f, 1f, 1f));
            BuildButterfly(
                wingTexture,
                bloomTexture,
                sparkTexture,
                _controlB,
                0.05f,
                2.1f,
                ButterflyWidthB,
                new Color(1f, 0.92f, 0.72f, 1f));
        }

        AddArrivalGlow();

        var tween = CreateTween();
        tween.TweenInterval(TravelSeconds + 0.36f);
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    private void AddRippleFlash()
    {
        var texture = LoadTexture(GlowPath);
        if (texture == null) return;

        float scale = 560f / texture.GetWidth();
        var glow = new Sprite2D
        {
            Texture = texture,
            Material = Additive(),
            Modulate = new Color(0.46f, 0.78f, 1f, 0f),
            Scale = Vector2.One * scale * 0.45f,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(glow);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(glow, "scale", Vector2.One * scale, 0.42f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(glow, "modulate:a", 0.24f, 0.06f);
        tween.TweenProperty(glow, "modulate:a", 0f, 0.36f).SetDelay(0.08f);
    }

    private void AddRipples()
    {
        AddRipple(4.0f, new Color(0.62f, 0.88f, 1f, 1f), 0.45f, 1.85f, 0f, 0.46f, 0.80f, 0f);
        AddRipple(3.0f, new Color(1f, 0.93f, 0.74f, 1f), 0.42f, 1.50f, 0.06f, 0.42f, 0.58f, -4f);
    }

    private void AddRipple(float width, Color color, float fromScale, float toScale, float delay, float duration, float peakAlpha, float offsetY)
    {
        var points = new Vector2[RippleSegments];
        for (int i = 0; i < RippleSegments; i++)
        {
            float angle = Mathf.Tau * i / RippleSegments;
            points[i] = new Vector2(Mathf.Cos(angle) * RippleRadiusX, Mathf.Sin(angle) * RippleRadiusY);
        }

        var ring = new Line2D
        {
            Points = points,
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

    private void BuildButterfly(
        Texture2D wingTexture,
        Texture2D? bloomTexture,
        Texture2D? sparkTexture,
        Vector2 control,
        float delay,
        float phase,
        float width,
        Color tint)
    {
        var root = new Node2D { Visible = false };
        AddChild(root);

        float scale = width / wingTexture.GetWidth();

        CpuParticles2D? trail = null;
        if (sparkTexture != null)
        {
            var gradient = new Gradient();
            gradient.SetColor(0, new Color(tint.R, tint.G, tint.B, 0f));
            gradient.AddPoint(0.15f, new Color(tint.R, tint.G, tint.B, 0.85f));
            gradient.AddPoint(0.60f, new Color(tint.R, tint.G, tint.B, 0.50f));
            gradient.SetColor(1, new Color(tint.R, tint.G, tint.B, 0f));

            trail = new CpuParticles2D
            {
                Texture = sparkTexture,
                Emitting = false,
                Amount = 14,
                Lifetime = 0.24f,
                LocalCoords = false,
                Explosiveness = 0.10f,
                Randomness = 0.6f,
                EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
                EmissionSphereRadius = 8f,
                Direction = new Vector2(0f, -1f),
                Spread = 180f,
                Gravity = new Vector2(0f, -25f),
                InitialVelocityMin = 10f,
                InitialVelocityMax = 40f,
                DampingMin = 20f,
                DampingMax = 45f,
                ScaleAmountMin = 0.12f,
                ScaleAmountMax = 0.26f,
                ColorRamp = gradient,
                Material = Additive(),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            root.AddChild(trail);
        }

        Sprite2D? bloom = null;
        if (bloomTexture != null)
        {
            bloom = new Sprite2D
            {
                Texture = bloomTexture,
                Material = Additive(),
                Modulate = new Color(0.40f, 0.72f, 1f, 0f),
                Scale = Vector2.One * scale * 1.06f,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            root.AddChild(bloom);
        }

        var core = new Sprite2D
        {
            Texture = wingTexture,
            Material = Additive(),
            Modulate = new Color(tint.R, tint.G, tint.B, 0f),
            Scale = Vector2.One * scale,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        root.AddChild(core);

        _butterflies.Add(new DrawButterfly
        {
            Root = root,
            Core = core,
            Bloom = bloom,
            Trail = trail,
            Control = control,
            Delay = delay,
            Phase = phase,
            Tint = tint,
        });
    }

    /// <summary>Soft glow at the caster's hand when the butterflies arrive.</summary>
    private void AddArrivalGlow()
    {
        var texture = LoadTexture(GlowPath);
        if (texture == null) return;

        float scale = 260f / texture.GetWidth();
        var glow = new Sprite2D
        {
            Texture = texture,
            Material = Additive(),
            Modulate = new Color(0.70f, 0.90f, 1f, 0f),
            Scale = Vector2.One * scale * 0.55f,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(glow);
        glow.GlobalPosition = _to;

        float delay = Mathf.Max(_duration - 0.06f, 0f);
        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(glow, "scale", Vector2.One * scale, 0.24f)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(glow, "modulate:a", 0.34f, 0.08f).SetDelay(delay);
        tween.TweenProperty(glow, "modulate:a", 0f, 0.26f).SetDelay(delay + 0.08f);
    }

    public override void _Process(double delta)
    {
        _age += (float)delta;

        foreach (var butterfly in _butterflies)
        {
            if (!GodotObject.IsInstanceValid(butterfly.Root)) continue;

            float travel = _duration - 0.05f;
            float t = (_age - butterfly.Delay) / Mathf.Max(travel, 0.05f);
            if (t < 0f)
            {
                butterfly.Root.Visible = false;
                if (butterfly.Trail != null) butterfly.Trail.Emitting = false;
                continue;
            }

            float clamped = Mathf.Clamp(t, 0f, 1f);
            // Smooth start and arrival, with a tiny flutter wobble on top.
            float eased = clamped * clamped * (3f - 2f * clamped);
            Vector2 pos = Bezier(_from, butterfly.Control, _to, eased)
                + new Vector2(0f, Mathf.Sin(_age * 19f + butterfly.Phase) * 9f);
            Vector2 tangent = BezierTangent(_from, butterfly.Control, _to, eased);
            Vector2 direction = tangent.LengthSquared() > 0.0001f ? tangent.Normalized() : Vector2.Right;

            butterfly.Root.Visible = true;
            butterfly.Root.GlobalPosition = pos;
            butterfly.Root.Rotation = Mathf.Atan2(direction.Y, direction.X) * 0.22f
                + Mathf.Sin(_age * 24f + butterfly.Phase) * 0.12f;
            float flap = 0.55f + 0.45f * Mathf.Abs(Mathf.Cos(_age * 28f + butterfly.Phase));
            butterfly.Root.Scale = new Vector2(flap, 1f);

            float fadeIn = Mathf.Clamp((_age - butterfly.Delay) / 0.05f, 0f, 1f);
            float fadeOut = Mathf.Clamp((1f - clamped) / 0.22f, 0f, 1f);
            float alpha = fadeIn * fadeOut;

            if (butterfly.Trail != null)
            {
                butterfly.Trail.Emitting = alpha > 0.15f;
            }

            if (butterfly.Core != null)
            {
                butterfly.Core.Modulate = new Color(butterfly.Tint.R, butterfly.Tint.G, butterfly.Tint.B, alpha * 0.95f);
            }

            if (butterfly.Bloom != null)
            {
                butterfly.Bloom.Modulate = new Color(0.40f, 0.72f, 1f, alpha * 0.58f);
            }
        }
    }

    private static Vector2 Bezier(Vector2 a, Vector2 b, Vector2 c, float t)
    {
        float u = 1f - t;
        return u * u * a + 2f * u * t * b + t * t * c;
    }

    private static Vector2 BezierTangent(Vector2 a, Vector2 b, Vector2 c, float t)
    {
        return 2f * (1f - t) * (b - a) + 2f * t * (c - b);
    }

    private static CanvasItemMaterial Additive()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    private static Texture2D? LoadTexture(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("Missing HuanDieLianYi ripple VFX texture: " + path);
            return null;
        }

        return ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
    }
}
