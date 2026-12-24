using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Back-layer sky of 「永恒=一瞬」, mounted on the room's back VFX container so the caster stays in
/// front of it. During the windup a giant white-blue supernova grows above the caster while an
/// astrolabe of concentric rings and tick marks spins around it, a clock hand sweeps two full turns,
/// and streaks of starlight converge into the core. On <see cref="Burst"/> the clock hand snaps to
/// twelve and everything freezes: the star punches once, flashes, and slowly fades. Sizes are fixed.
/// </summary>
public partial class YongHengYiShunSkyVfx : Node2D
{
    private const float WindupSeconds = YongHengYiShunPresentation.WindupSeconds;
    public const float StarOffsetY = -146f;
    private const float StarTargetWidth = 820f;
    private const float HaloWidth = 700f;
    private const float OuterRadius = 286f;
    private const float InnerRadius = 214f;
    private const float HandLength = 228f;
    private const int CircleSegments = 96;
    private const int TickCount = 12;

    private Vector2 _point;
    private float _age;
    private float _burstAt = -1f;
    private float _dissolveAt = -1f;
    private float _spinAtBurst;

    private Node2D? _starRoot;
    private Node2D? _clockRoot;
    private Node2D? _ticksRoot;
    private Node2D? _handRoot;
    private Sprite2D? _star;
    private Sprite2D? _starBloom;
    private Sprite2D? _halo;
    private Line2D? _outerRing;
    private Line2D? _innerRing;

    public static YongHengYiShunSkyVfx Create(Vector2 point)
    {
        return new YongHengYiShunSkyVfx { _point = point };
    }

    public override void _Ready()
    {
        GlobalPosition = _point;
        var random = new RandomNumberGenerator();
        random.Randomize();

        BuildStar();
        BuildClock(random);
        UpdateMotion(0f);
    }

    private void BuildStar()
    {
        _starRoot = new Node2D { Position = new Vector2(0f, StarOffsetY) };
        AddChild(_starRoot);

        var glowTexture = YongHengYiShunArt.Load(YongHengYiShunArt.GlowPath);
        if (glowTexture != null)
        {
            float scale = HaloWidth / glowTexture.GetWidth();
            _halo = new Sprite2D
            {
                Texture = glowTexture,
                Material = YongHengYiShunArt.Additive(),
                Modulate = new Color(0.30f, 0.58f, 1f, 0f),
                Scale = Vector2.One * scale,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            _starRoot.AddChild(_halo);
            var tween = CreateTween();
            tween.TweenProperty(_halo, "modulate:a", 0.28f, 0.22f);
        }

        var starTexture = YongHengYiShunArt.Load(YongHengYiShunArt.StarPath);
        var bloomTexture = YongHengYiShunArt.Load(YongHengYiShunArt.StarBloomPath);
        if (starTexture == null) return;

        float starScale = StarTargetWidth / starTexture.GetWidth();
        if (bloomTexture != null)
        {
            _starBloom = new Sprite2D
            {
                Texture = bloomTexture,
                Material = YongHengYiShunArt.Additive(),
                Modulate = new Color(0.36f, 0.68f, 1f, 0f),
                Scale = Vector2.One * (starScale * 1.08f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            _starRoot.AddChild(_starBloom);
            var tween = CreateTween();
            tween.TweenProperty(_starBloom, "modulate:a", 0.44f, 0.20f);
        }

        _star = new Sprite2D
        {
            Texture = starTexture,
            Material = YongHengYiShunArt.Additive(),
            Modulate = new Color(0.90f, 0.97f, 1f, 0f),
            Scale = Vector2.One * starScale,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        _starRoot.AddChild(_star);
        var starTween = CreateTween();
        starTween.TweenProperty(_star, "modulate:a", 0.94f, 0.16f);
    }

    private void BuildClock(RandomNumberGenerator random)
    {
        _clockRoot = new Node2D { Position = new Vector2(0f, StarOffsetY) };
        AddChild(_clockRoot);

        _outerRing = AddCircle(_clockRoot, OuterRadius, 4.2f, new Color(0.58f, 0.82f, 1f, 1f));
        _innerRing = AddCircle(_clockRoot, InnerRadius, 2.2f, new Color(0.74f, 0.90f, 1f, 1f));
        FadeInRing(_outerRing, 0.54f, 0.62f, 0.38f, 0.04f);
        FadeInRing(_innerRing, 0.46f, 0.72f, 0.38f, 0.08f);

        _ticksRoot = new Node2D { Modulate = new Color(1f, 1f, 1f, 0f) };
        _clockRoot.AddChild(_ticksRoot);
        for (int i = 0; i < TickCount * 2; i++)
        {
            float angle = Mathf.Tau * i / (TickCount * 2);
            bool major = i % 2 == 0;
            float inner = major ? 238f : 248f;
            float outer = major ? 266f : 262f;
            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            var tick = new Line2D
            {
                Points = new[] { direction * inner, direction * outer },
                Width = major ? 3.4f : 1.6f,
                DefaultColor = major ? new Color(0.80f, 0.93f, 1f, 1f) : new Color(0.58f, 0.82f, 1f, 1f),
                Material = YongHengYiShunArt.Additive(),
                Antialiased = true,
                JointMode = Line2D.LineJointMode.Round,
            };
            _ticksRoot.AddChild(tick);
        }
        var tickTween = CreateTween();
        tickTween.TweenProperty(_ticksRoot, "modulate:a", 0.68f, 0.26f).SetDelay(0.06f);

        AddConvergingStreaks(random);
        BuildHand();
    }

    private void FadeInRing(Line2D ring, float peakAlpha, float fromScale, float duration, float delay)
    {
        ring.Scale = Vector2.One * fromScale;
        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(ring, "modulate:a", peakAlpha, 0.22f).SetDelay(delay);
        tween.TweenProperty(ring, "scale", Vector2.One, duration)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
    }

    private Line2D AddCircle(Node2D parent, float radius, float width, Color color)
    {
        var ring = new Line2D
        {
            Points = YongHengYiShunArt.CirclePoints(radius, CircleSegments),
            Closed = true,
            Width = width,
            DefaultColor = color,
            Material = YongHengYiShunArt.Additive(),
            Modulate = new Color(1f, 1f, 1f, 0f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        parent.AddChild(ring);
        return ring;
    }

    private void AddConvergingStreaks(RandomNumberGenerator random)
    {
        if (_clockRoot == null) return;

        for (int i = 0; i < 12; i++)
        {
            float angle = Mathf.Tau * i / 12f + random.RandfRange(-0.18f, 0.18f);
            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            float length = random.RandfRange(48f, 88f);
            float startRadius = random.RandfRange(336f, 404f);
            float endRadius = random.RandfRange(72f, 104f);
            float delay = random.RandfRange(0.01f, 0.10f);
            float duration = random.RandfRange(0.25f, 0.36f);
            var color = i % 3 == 0 ? new Color(0.86f, 0.96f, 1f, 1f) : new Color(0.42f, 0.76f, 1f, 1f);

            var streak = new Line2D
            {
                Points = new[] { Vector2.Zero, new Vector2(-length, 0f) },
                Width = random.RandfRange(2.0f, 3.4f),
                DefaultColor = color,
                Material = YongHengYiShunArt.Additive(),
                Rotation = angle,
                Position = direction * startRadius,
                Modulate = new Color(1f, 1f, 1f, 0f),
                JointMode = Line2D.LineJointMode.Round,
                Antialiased = true,
            };
            _clockRoot.AddChild(streak);

            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(streak, "position", direction * endRadius, duration)
                .SetDelay(delay)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.In);
            tween.TweenProperty(streak, "modulate:a", 0.90f, 0.05f).SetDelay(delay);
            tween.TweenProperty(streak, "modulate:a", 0f, 0.10f).SetDelay(delay + duration - 0.10f);
        }
    }

    private void BuildHand()
    {
        if (_clockRoot == null) return;

        _handRoot = new Node2D { Modulate = new Color(1f, 1f, 1f, 0f) };
        _clockRoot.AddChild(_handRoot);

        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0.78f, 0.92f, 1f, 0.20f));
        gradient.AddPoint(0.42f, new Color(0.96f, 0.99f, 1f, 0.95f));
        gradient.SetColor(1, new Color(1f, 1f, 1f, 1f));

        var hand = new Line2D
        {
            Points = new[] { new Vector2(0f, 8f), new Vector2(0f, -HandLength) },
            Width = 4.4f,
            Gradient = gradient,
            DefaultColor = new Color(0.92f, 0.98f, 1f, 1f),
            Material = YongHengYiShunArt.Additive(),
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            Antialiased = true,
        };
        _handRoot.AddChild(hand);

        var tail = new Line2D
        {
            Points = new[] { new Vector2(0f, 8f), new Vector2(0f, 46f) },
            Width = 5.0f,
            DefaultColor = new Color(0.52f, 0.80f, 1f, 0.70f),
            Material = YongHengYiShunArt.Additive(),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        _handRoot.AddChild(tail);

        var tween = CreateTween();
        tween.TweenProperty(_handRoot, "modulate:a", 0.92f, 0.18f).SetDelay(0.08f);

        var hubTexture = YongHengYiShunArt.Load(YongHengYiShunArt.GlintPath);
        if (hubTexture != null)
        {
            _clockRoot.AddChild(new Sprite2D
            {
                Texture = hubTexture,
                Material = YongHengYiShunArt.Additive(),
                Modulate = new Color(0.90f, 0.97f, 1f, 0.82f),
                Scale = Vector2.One * (92f / hubTexture.GetWidth()),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            });
        }
    }

    public override void _Process(double delta)
    {
        _age += (float)delta;
        UpdateMotion((float)delta);

        if (_burstAt >= 0f && _age > _burstAt + 1.05f && _dissolveAt < 0f)
        {
            this.QueueFreeSafely();
        }
        else if (_dissolveAt >= 0f && _age > _dissolveAt + 0.20f)
        {
            this.QueueFreeSafely();
        }
    }

    private void UpdateMotion(float delta)
    {
        bool burst = _burstAt >= 0f;
        float u = Mathf.Clamp(_age / WindupSeconds, 0f, 1f);
        float ease = 1f - Mathf.Pow(1f - u, 3f);

        // Supernova growth, gentle breathing, then one sharp punch on the freeze frame.
        float scale = Mathf.Lerp(0.22f, 1f, ease);
        if (!burst)
        {
            scale *= 1f + 0.022f * Mathf.Sin(_age * 16f) * ease;
        }
        else
        {
            float sinceBurst = _age - _burstAt;
            scale = 1f + 0.16f * Mathf.Exp(-sinceBurst / 0.075f);
        }
        if (_starRoot != null)
        {
            _starRoot.Scale = Vector2.One * scale;
            // Time freezes at the instant of the cut: only a faint drift remains.
            float targetSpeed = burst ? 0.035f : 0.42f;
            _starRoot.Rotation += targetSpeed * (burst ? delta : delta);
        }

        if (_outerRing != null) _outerRing.Rotation = burst ? _spinAtBurst : 0.50f * _age;
        if (_ticksRoot != null) _ticksRoot.Rotation = burst ? _spinAtBurst : 0.50f * _age;
        if (_innerRing != null) _innerRing.Rotation = burst ? -_spinAtBurst * 1.5f : -0.75f * _age;
        if (_handRoot != null)
        {
            // Two accelerating sweeps that land exactly on twelve as the star bursts.
            _handRoot.Rotation = burst ? 0.18f : 0.18f - Mathf.Tau * 2f * Mathf.Pow(u, 1.65f);
        }
    }

    /// <summary>
    /// The freeze frame: clock hand stops at twelve, starlight flash, rings blown outward, and the
    /// supernova fades over half a second. Idempotent.
    /// </summary>
    public void Burst()
    {
        if (_burstAt >= 0f || _dissolveAt >= 0f) return;
        _burstAt = _age;
        _spinAtBurst = 0.50f * _age;

        if (_clockRoot != null)
        {
            var flashTexture = YongHengYiShunArt.Load(YongHengYiShunArt.FlashPath);
            if (flashTexture != null)
            {
                float flashScale = 600f / flashTexture.GetWidth();
                var flash = new Sprite2D
                {
                    Texture = flashTexture,
                    Material = YongHengYiShunArt.Additive(),
                    Modulate = new Color(0.86f, 0.96f, 1f, 0.88f),
                    Scale = Vector2.One * (flashScale * 0.55f),
                    TextureFilter = CanvasItem.TextureFilterEnum.Linear,
                };
                _clockRoot.AddChild(flash);

                var flashTween = CreateTween();
                flashTween.SetParallel(true);
                flashTween.TweenProperty(flash, "scale", Vector2.One * (flashScale * 1.12f), 0.16f)
                    .SetTrans(Tween.TransitionType.Expo)
                    .SetEase(Tween.EaseType.Out);
                flashTween.TweenProperty(flash, "modulate:a", 0f, 0.18f);
            }
        }

        FadeAfterBurst(_star, 0.58f, 0.08f);
        FadeAfterBurst(_starBloom, 0.62f, 0.08f);
        FadeAfterBurst(_halo, 0.58f, 0.06f);

        ExpandAndFade(_outerRing, 1.42f, 0.48f);
        ExpandAndFade(_innerRing, 1.52f, 0.42f);
        if (_ticksRoot != null) FadeNodeAfterBurst(_ticksRoot, 0.36f, 0.03f);
        FadeNodeAfterBurst(_handRoot, 0.24f, 0.02f);
    }

    private void FadeAfterBurst(CanvasItem? item, float duration, float delay)
    {
        if (item == null || !GodotObject.IsInstanceValid(item)) return;
        var tween = CreateTween();
        tween.TweenProperty(item, "modulate:a", 0f, duration)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.In);
    }

    private void FadeNodeAfterBurst(Node2D? node, float duration, float delay)
    {
        if (node == null || !GodotObject.IsInstanceValid(node)) return;
        var tween = CreateTween();
        tween.TweenProperty(node, "modulate:a", 0f, duration).SetDelay(delay);
    }

    private void ExpandAndFade(Line2D? ring, float targetScale, float duration)
    {
        if (ring == null || !GodotObject.IsInstanceValid(ring)) return;
        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(ring, "scale", Vector2.One * targetScale, duration)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(ring, "modulate:a", 0f, duration)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.In);
    }

    /// <summary>Interrupted before the cut: fade the whole sky out quickly.</summary>
    public void Dissolve()
    {
        if (_dissolveAt >= 0f) return;
        _dissolveAt = _age;
        SetProcess(false);
        var tween = CreateTween();
        tween.TweenProperty(this, "modulate:a", 0f, 0.12f);
    }
}
