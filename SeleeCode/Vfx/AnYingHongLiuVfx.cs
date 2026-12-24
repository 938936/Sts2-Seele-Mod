using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Caster-side visual timeline of 「暗影洪流」:
///
/// 0.00–0.34s : a crimson-white scythe ring vortex (the card art's ring) spins up around the caster
///              with a violet counter-rotating inner ring, a crimson back glow and small hearts
///              orbiting her.
/// waves      : the ring keeps spinning and pulses on every wave impact (driven by
///              <see cref="NotifyImpact"/>).
/// resonance  : when the card is in 共鸣, the ring snaps inward and bursts outward; a violet-white
///              pulse ring, two counter-rotating quantum diamonds, a crimson flash, drifting
///              hearts and spark particles flare around the caster, then everything fades by the
///              end of the run.
///
/// The back glow lives on <see cref="NCombatRoom.BackCombatVfxContainer"/> so the caster stays
/// crisp; every other layer is a child of this node. The presentation director frees this node on
/// completion or interruption, and <see cref="_ExitTree"/> frees the back glow with it.
/// </summary>
public partial class AnYingHongLiuVfx : Node2D
{
    public const float GatherSeconds = 0.34f;
    public const float NoResonanceTotalSeconds = 1.52f;
    public const float ResonanceTotalSeconds = 1.78f;

    private const float FadeSeconds = 0.42f;
    private const float RingWidth = 640f;
    private const float BackGlowWidth = 640f;
    private const float FlashWidth = 440f;
    private const float RingY = -12f;
    private const float CenterY = -18f;
    private const int RingSegments = 64;

    private sealed class OrbitHeart
    {
        public Sprite2D Sprite = null!;
        public float BaseAngle;
        public float Speed;
        public float Radius;
        public float Size;
        public float Phase;
        public Color Tint;
    }

    private sealed class BurstHeart
    {
        public Sprite2D Sprite = null!;
        public Vector2 Start;
        public Vector2 Direction;
        public float Travel;
        public float Delay;
        public float Size;
        public Color Tint;
        public float Phase;
    }

    private Vector2 _center;
    private float _elapsed;
    private float _resonanceAt = -1f;
    private float _lastImpactAt = -10f;
    private bool _freed;

    private Node2D? _backRoot;
    private Sprite2D? _backGlow;

    private Sprite2D? _ringBloom;
    private Sprite2D? _ringBody;
    private Sprite2D? _ringViolet;

    private Sprite2D? _resFlash;
    private Line2D? _sigilA;
    private Line2D? _sigilB;
    private Line2D? _resRing;

    private readonly List<OrbitHeart> _orbitHearts = [];
    private readonly List<BurstHeart> _burstHearts = [];

    public static AnYingHongLiuVfx Create(Vector2 center)
    {
        return new AnYingHongLiuVfx { _center = center };
    }

    public override void _Ready()
    {
        if (_freed)
        {
            this.QueueFreeSafely();
            return;
        }

        GlobalPosition = _center;
        BuildBackLayer();
        BuildRing();
        BuildOrbitHearts();
        BuildResonance();
        ApplyTimeline();
        if (_resonanceAt >= 0f)
        {
            // Resonance started before this node entered the tree: add its spark burst now.
            AddResonanceSparks();
        }
    }

    public override void _ExitTree()
    {
        _freed = true;
        FreeBackLayer();
    }

    /// <summary>One torrent wave landed: pulse the ring and glow on this frame.</summary>
    public void NotifyImpact(int waveIndex)
    {
        if (_freed) return;
        _lastImpactAt = _elapsed;
    }

    /// <summary>共鸣 triggered: snap and burst the ring, flash, sigils, hearts and sparks. Idempotent.</summary>
    public void StartResonance()
    {
        if (_freed || _resonanceAt >= 0f) return;
        _resonanceAt = _elapsed;
        if (IsInsideTree())
        {
            AddResonanceSparks();
        }
    }

    public override void _Process(double delta)
    {
        if (_freed) return;
        _elapsed += (float)delta;
        ApplyTimeline();
    }

    private void ApplyTimeline()
    {
        float t = _elapsed;
        float end = _resonanceAt >= 0f ? ResonanceTotalSeconds : NoResonanceTotalSeconds;
        float fadeStart = end - FadeSeconds;
        float fade = AnYingHongLiuArt.SmoothStep((t - fadeStart) / FadeSeconds);

        float impactPulse = t >= _lastImpactAt ? Mathf.Exp(-(t - _lastImpactAt) * 6f) : 0f;
        float resSince = _resonanceAt >= 0f ? Mathf.Max(t - _resonanceAt, 0f) : -1f;
        float resPulse = resSince >= 0f ? Mathf.Exp(-resSince * 4.2f) : 0f;
        float resSnap = resSince >= 0f ? AnYingHongLiuArt.SmoothStep(resSince / 0.10f) : 0f;
        float resBurst = resSince >= 0f ? AnYingHongLiuArt.SmoothStep((resSince - 0.06f) / 0.32f) : 0f;
        float resMix = resSince >= 0f ? AnYingHongLiuArt.SmoothStep(resSince / 0.12f) : 0f;

        ApplyBackGlow(t, fade, impactPulse, resPulse, resMix);
        ApplyRing(t, fade, impactPulse, resPulse, resSnap, resBurst, resSince, resMix);
        ApplyOrbitHearts(t, fade, resSince, resBurst);
        ApplyResonance(t, fade, resSince);
    }

    // ---------------------------------------------------------------------------------------
    // Back glow (BackCombatVfxContainer).
    // ---------------------------------------------------------------------------------------

    private void BuildBackLayer()
    {
        var room = NCombatRoom.Instance;
        if (room == null) return;

        var root = new Node2D { Name = "AnYingHongLiuBackLayer" };
        room.BackCombatVfxContainer.AddChildSafely(root);
        root.GlobalPosition = _center;
        _backRoot = root;

        var texture = AnYingHongLiuArt.Load(AnYingHongLiuArt.GlowPath);
        if (texture == null) return;

        _backGlow = new Sprite2D
        {
            Texture = texture,
            Material = AnYingHongLiuArt.Additive(),
            Position = new Vector2(0f, -10f),
            Scale = Vector2.One * (BackGlowWidth / texture.GetWidth()),
            Modulate = new Color(0.96f, 0.12f, 0.20f, 0f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        root.AddChild(_backGlow);
    }

    private void ApplyBackGlow(float t, float fade, float impactPulse, float resPulse, float resMix)
    {
        if (_backGlow == null || _backGlow.Texture == null) return;

        float build = AnYingHongLiuArt.SmoothStep(t / 0.26f);
        float alpha = build * (1f - fade) * (0.26f + 0.08f * impactPulse + 0.18f * resPulse);
        float baseScale = BackGlowWidth / _backGlow.Texture.GetWidth();
        float pulse = 0.88f + 0.05f * Mathf.Sin(t * 4.2f) + 0.08f * impactPulse + 0.12f * resPulse;
        _backGlow.Scale = Vector2.One * (baseScale * pulse);
        _backGlow.Modulate = new Color(
            0.96f - 0.12f * resMix,
            0.12f + 0.14f * resMix,
            0.20f + 0.62f * resMix,
            Mathf.Clamp(alpha, 0f, 1f));
    }

    private void FreeBackLayer()
    {
        if (_backRoot != null && GodotObject.IsInstanceValid(_backRoot))
        {
            _backRoot.QueueFreeSafely();
        }
        _backRoot = null;
        _backGlow = null;
    }

    // ---------------------------------------------------------------------------------------
    // Scythe ring vortex around the caster.
    // ---------------------------------------------------------------------------------------

    private void BuildRing()
    {
        var bodyTexture = AnYingHongLiuArt.Load(AnYingHongLiuArt.RingPath);
        var bloomTexture = AnYingHongLiuArt.Load(AnYingHongLiuArt.RingBloomPath);
        var reference = bodyTexture ?? bloomTexture;
        if (reference == null) return;

        float baseScale = RingWidth / reference.GetWidth();

        if (bloomTexture != null)
        {
            _ringBloom = new Sprite2D
            {
                Texture = bloomTexture,
                Material = AnYingHongLiuArt.Additive(),
                Position = new Vector2(0f, RingY),
                Scale = Vector2.One * (baseScale * 1.07f),
                Modulate = new Color(1f, 0.45f, 0.52f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            AddChild(_ringBloom);
        }

        if (bodyTexture != null)
        {
            _ringBody = new Sprite2D
            {
                Texture = bodyTexture,
                Material = AnYingHongLiuArt.Additive(),
                Position = new Vector2(0f, RingY),
                Scale = Vector2.One * baseScale,
                Modulate = new Color(1f, 0.95f, 0.95f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            AddChild(_ringBody);

            _ringViolet = new Sprite2D
            {
                Texture = bodyTexture,
                Material = AnYingHongLiuArt.Additive(),
                Position = new Vector2(0f, RingY),
                Scale = Vector2.One * (baseScale * 0.76f),
                Modulate = new Color(0.78f, 0.52f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            AddChild(_ringViolet);
        }
    }

    private void ApplyRing(
        float t,
        float fade,
        float impactPulse,
        float resPulse,
        float resSnap,
        float resBurst,
        float resSince,
        float resMix)
    {
        var reference = _ringBody?.Texture ?? _ringBloom?.Texture;
        if (reference == null) return;
        float baseScale = RingWidth / reference.GetWidth();

        float build = AnYingHongLiuArt.EaseOutCubic(AnYingHongLiuArt.Clamp01(t / GatherSeconds));
        float scaleMul = Mathf.Lerp(0.55f, 1.0f, build);
        if (resSince >= 0f)
        {
            scaleMul *= Mathf.Lerp(1f, 0.72f, resSnap) + 0.52f * resBurst;
        }
        scaleMul *= 1f + 0.055f * impactPulse + 0.04f * resPulse;

        float appear = AnYingHongLiuArt.SmoothStep(t / 0.12f);
        float resAlpha = resSince >= 0f ? 1f - AnYingHongLiuArt.SmoothStep((resSince - 0.16f) / 0.36f) : 1f;
        float alpha = appear * (1f - fade) * resAlpha * (0.94f + 0.06f * resPulse);

        if (_ringBloom != null)
        {
            _ringBloom.Scale = Vector2.One * (baseScale * scaleMul * 1.08f);
            _ringBloom.Rotation = -t * 0.85f;
            _ringBloom.Modulate = new Color(
                1f,
                0.45f + 0.22f * resMix,
                0.52f + 0.36f * resMix,
                Mathf.Clamp(alpha * 0.48f, 0f, 1f));
        }

        if (_ringBody != null)
        {
            _ringBody.Scale = Vector2.One * (baseScale * scaleMul);
            _ringBody.Rotation = t * 1.65f;
            _ringBody.Modulate = new Color(1f, 0.95f, 0.95f, Mathf.Clamp(alpha, 0f, 1f));
        }

        if (_ringViolet != null)
        {
            _ringViolet.Scale = Vector2.One * (baseScale * scaleMul * 0.76f);
            _ringViolet.Rotation = -t * 2.10f;
            _ringViolet.Modulate = new Color(0.78f, 0.52f, 1f, Mathf.Clamp(alpha * 0.58f, 0f, 1f));
        }
    }

    // ---------------------------------------------------------------------------------------
    // Small hearts orbiting the caster (echoing the card art's hearts).
    // ---------------------------------------------------------------------------------------

    private void BuildOrbitHearts()
    {
        var texture = AnYingHongLiuArt.Load(AnYingHongLiuArt.HeartPath);
        if (texture == null) return;

        Color[] tints =
        [
            new Color(1f, 0.58f, 0.74f),
            new Color(1f, 0.36f, 0.52f),
            new Color(1f, 0.76f, 0.86f),
        ];

        for (int i = 0; i < 10; i++)
        {
            var sprite = new Sprite2D
            {
                Texture = texture,
                Material = AnYingHongLiuArt.Additive(),
                Modulate = new Color(1f, 0.55f, 0.70f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(sprite);
            _orbitHearts.Add(new OrbitHeart
            {
                Sprite = sprite,
                BaseAngle = i * Mathf.Tau / 10f + 0.24f,
                Speed = 0.86f + 0.07f * (i % 3),
                Radius = 206f + 21f * (i % 3),
                Size = 26f + 5f * (i % 4),
                Phase = i * 1.7f,
                Tint = tints[i % tints.Length],
            });
        }
    }

    private void ApplyOrbitHearts(float t, float fade, float resSince, float resBurst)
    {
        float appear = AnYingHongLiuArt.SmoothStep(t / 0.20f);
        float resAlpha = resSince >= 0f ? 1f - AnYingHongLiuArt.SmoothStep((resSince - 0.12f) / 0.38f) : 1f;

        foreach (var heart in _orbitHearts)
        {
            float angle = heart.BaseAngle + t * heart.Speed;
            float radius = heart.Radius + 130f * resBurst;
            Vector2 pos = new(
                Mathf.Cos(angle) * radius,
                Mathf.Sin(angle) * radius * 0.50f - 24f - 40f * resBurst);

            float twinkle = 0.72f + 0.28f * Mathf.Sin(t * 7f + heart.Phase);
            float alpha = appear * twinkle * (1f - fade) * resAlpha;
            float grow = 0.60f + 0.40f * AnYingHongLiuArt.SmoothStep(t / 0.25f);
            float size = heart.Size * grow * (0.90f + 0.10f * twinkle);

            heart.Sprite.Position = pos;
            heart.Sprite.Rotation = Mathf.Sin(t * 3f + heart.Phase) * 0.25f;
            heart.Sprite.Scale = Vector2.One * (size / heart.Sprite.Texture!.GetWidth());
            heart.Sprite.Modulate = new Color(heart.Tint.R, heart.Tint.G, heart.Tint.B, Mathf.Clamp(alpha, 0f, 1f));
        }
    }

    // ---------------------------------------------------------------------------------------
    // Resonance burst around the caster.
    // ---------------------------------------------------------------------------------------

    private void BuildResonance()
    {
        var flashTexture = AnYingHongLiuArt.Load(AnYingHongLiuArt.FlashPath);
        if (flashTexture != null)
        {
            _resFlash = new Sprite2D
            {
                Texture = flashTexture,
                Material = AnYingHongLiuArt.Additive(),
                Position = new Vector2(0f, CenterY),
                Visible = false,
                Modulate = new Color(0.92f, 0.78f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(_resFlash);
        }

        _sigilA = new Line2D
        {
            Points = AnYingHongLiuArt.DiamondPoints(128f),
            Closed = true,
            Width = 4.2f,
            DefaultColor = new Color(0.82f, 0.66f, 1f),
            Material = AnYingHongLiuArt.Additive(),
            Position = new Vector2(0f, CenterY),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
            Visible = false,
            Modulate = new Color(0.82f, 0.66f, 1f, 0f),
        };
        AddChild(_sigilA);

        _sigilB = new Line2D
        {
            Points = AnYingHongLiuArt.DiamondPoints(172f),
            Closed = true,
            Width = 3.0f,
            DefaultColor = new Color(1f, 0.42f, 0.58f),
            Material = AnYingHongLiuArt.Additive(),
            Position = new Vector2(0f, CenterY),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
            Visible = false,
            Modulate = new Color(1f, 0.42f, 0.58f, 0f),
        };
        AddChild(_sigilB);

        _resRing = new Line2D
        {
            Points = AnYingHongLiuArt.CirclePoints(196f, RingSegments),
            Closed = true,
            Width = 10f,
            DefaultColor = new Color(0.90f, 0.78f, 1f),
            Material = AnYingHongLiuArt.Additive(),
            Position = new Vector2(0f, CenterY),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
            Visible = false,
            Modulate = new Color(0.90f, 0.78f, 1f, 0f),
        };
        AddChild(_resRing);

        var heartTexture = AnYingHongLiuArt.Load(AnYingHongLiuArt.HeartPath);
        if (heartTexture == null) return;

        (float angleDeg, float travel, float size, float delay, float phase, Color tint)[] specs =
        [
            (-170f, 250f, 34f, 0.00f, 0.3f, new Color(1f, 0.52f, 0.70f)),
            (-146f, 282f, 42f, 0.04f, 1.2f, new Color(1f, 0.66f, 0.80f)),
            (-119f, 226f, 30f, 0.01f, 2.1f, new Color(1f, 0.34f, 0.52f)),
            (-93f, 302f, 46f, 0.06f, 3.0f, new Color(1f, 0.58f, 0.76f)),
            (-66f, 238f, 32f, 0.02f, 4.2f, new Color(1f, 0.36f, 0.54f)),
            (-39f, 276f, 40f, 0.05f, 5.1f, new Color(1f, 0.70f, 0.84f)),
            (-11f, 244f, 34f, 0.00f, 0.9f, new Color(1f, 0.48f, 0.66f)),
            (166f, 210f, 28f, 0.07f, 2.7f, new Color(1f, 0.40f, 0.58f)),
            (15f, 216f, 28f, 0.08f, 4.6f, new Color(1f, 0.44f, 0.62f)),
        ];

        for (int i = 0; i < specs.Length; i++)
        {
            var spec = specs[i];
            float rad = Mathf.DegToRad(spec.angleDeg);
            var sprite = new Sprite2D
            {
                Texture = heartTexture,
                Material = AnYingHongLiuArt.Additive(),
                Visible = false,
                Modulate = new Color(spec.tint.R, spec.tint.G, spec.tint.B, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(sprite);
            _burstHearts.Add(new BurstHeart
            {
                Sprite = sprite,
                Start = new Vector2((i % 3 - 1) * 26f, CenterY + (i % 2 == 0 ? 6f : -18f)),
                Direction = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)),
                Travel = spec.travel,
                Delay = spec.delay,
                Size = spec.size,
                Tint = spec.tint,
                Phase = spec.phase,
            });
        }
    }

    private void ApplyResonance(float t, float fade, float resSince)
    {
        if (resSince < 0f)
        {
            HideResonance();
            return;
        }

        // Short crimson-white burst flash.
        if (_resFlash != null && _resFlash.Texture != null)
        {
            float fu = AnYingHongLiuArt.Clamp01(resSince / 0.42f);
            float fa = resSince < 0.42f
                ? AnYingHongLiuArt.SmoothStep(fu / 0.08f) * (1f - AnYingHongLiuArt.SmoothStep((fu - 0.18f) / 0.82f))
                : 0f;
            _resFlash.Visible = fa > 0.002f;
            float baseFlash = FlashWidth / _resFlash.Texture.GetWidth();
            _resFlash.Scale = Vector2.One * (baseFlash * Mathf.Lerp(0.55f, 1.22f, AnYingHongLiuArt.EaseOutCubic(fu)));
            _resFlash.Rotation = fu * 0.5f;
            _resFlash.Modulate = new Color(0.92f, 0.78f, 1f, Mathf.Clamp(fa * 0.92f, 0f, 1f));
        }

        // Two counter-rotating quantum diamonds: violet outer, crimson inner.
        float su = AnYingHongLiuArt.Clamp01(resSince / 0.78f);
        float sa = resSince < 0.78f
            ? AnYingHongLiuArt.SmoothStep(su / 0.14f) * (1f - AnYingHongLiuArt.SmoothStep((su - 0.42f) / 0.58f))
            : 0f;
        bool sigilVisible = sa > 0.002f;

        if (_sigilA != null)
        {
            _sigilA.Visible = sigilVisible;
            _sigilA.Scale = Vector2.One * (0.55f + 0.60f * AnYingHongLiuArt.EaseOutCubic(su));
            _sigilA.Rotation = 0.35f + su * 1.7f;
            _sigilA.Modulate = new Color(0.82f, 0.66f, 1f, Mathf.Clamp(sa * 0.86f, 0f, 1f));
        }

        if (_sigilB != null)
        {
            _sigilB.Visible = sigilVisible;
            _sigilB.Scale = Vector2.One * (0.50f + 0.65f * AnYingHongLiuArt.EaseOutCubic(su));
            _sigilB.Rotation = -0.50f - su * 1.3f;
            _sigilB.Modulate = new Color(1f, 0.42f, 0.58f, Mathf.Clamp(sa * 0.68f, 0f, 1f));
        }

        // Expanding violet-white pulse ring.
        if (_resRing != null)
        {
            float ru = AnYingHongLiuArt.Clamp01(resSince / 0.56f);
            float ra = resSince < 0.56f
                ? AnYingHongLiuArt.SmoothStep(ru / 0.08f) * (1f - AnYingHongLiuArt.SmoothStep((ru - 0.22f) / 0.78f))
                : 0f;
            _resRing.Visible = ra > 0.002f;
            _resRing.Scale = Vector2.One * Mathf.Lerp(0.55f, 1.75f, AnYingHongLiuArt.EaseOutCubic(ru));
            _resRing.Width = Mathf.Lerp(10f, 2.5f, ru);
            _resRing.Modulate = new Color(0.90f, 0.78f, 1f, Mathf.Clamp(ra * 0.90f, 0f, 1f));
        }

        // Hearts fountaining upward around the caster.
        foreach (var heart in _burstHearts)
        {
            float u = (resSince - heart.Delay) / 0.66f;
            if (u <= 0f || u >= 1f || fade >= 1f)
            {
                heart.Sprite.Visible = false;
                continue;
            }

            float eased = AnYingHongLiuArt.EaseOutCubic(u);
            float alpha = AnYingHongLiuArt.SmoothStep(u / 0.12f) * (1f - AnYingHongLiuArt.SmoothStep((u - 0.48f) / 0.52f)) * (1f - fade);
            float size = heart.Size * (0.50f + 0.50f * AnYingHongLiuArt.SmoothStep(u / 0.20f));
            heart.Sprite.Visible = alpha > 0.002f;
            heart.Sprite.Position = heart.Start + heart.Direction * (heart.Travel * eased) + new Vector2(0f, -14f * u);
            heart.Sprite.Rotation = Mathf.Sin(u * 5.6f + heart.Phase) * 0.28f;
            heart.Sprite.Scale = Vector2.One * (size / heart.Sprite.Texture!.GetWidth());
            heart.Sprite.Modulate = new Color(heart.Tint.R, heart.Tint.G, heart.Tint.B, Mathf.Clamp(alpha, 0f, 1f));
        }
    }

    private void HideResonance()
    {
        if (_resFlash != null) _resFlash.Visible = false;
        if (_sigilA != null) _sigilA.Visible = false;
        if (_sigilB != null) _sigilB.Visible = false;
        if (_resRing != null) _resRing.Visible = false;
        foreach (var heart in _burstHearts)
        {
            heart.Sprite.Visible = false;
        }
    }

    private void AddResonanceSparks()
    {
        var texture = AnYingHongLiuArt.Load(AnYingHongLiuArt.SparkPath);
        if (texture == null) return;

        var gradient = new Gradient();
        gradient.SetColor(0, new Color(1f, 0.90f, 0.95f, 0f));
        gradient.AddPoint(0.12f, new Color(1f, 0.96f, 0.98f, 0.96f));
        gradient.AddPoint(0.48f, new Color(0.86f, 0.68f, 1f, 0.88f));
        gradient.AddPoint(0.76f, new Color(1f, 0.44f, 0.58f, 0.72f));
        gradient.SetColor(1, new Color(1f, 0.30f, 0.46f, 0f));

        AddChild(new CpuParticles2D
        {
            Texture = texture,
            Material = AnYingHongLiuArt.Additive(),
            Emitting = true,
            OneShot = true,
            Explosiveness = 0.95f,
            Amount = 26,
            Lifetime = 0.82f,
            LocalCoords = true,
            Position = new Vector2(0f, CenterY),
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 70f,
            Direction = new Vector2(0f, -1f),
            Spread = 180f,
            Gravity = new Vector2(0f, -34f),
            InitialVelocityMin = 140f,
            InitialVelocityMax = 430f,
            DampingMin = 40f,
            DampingMax = 110f,
            AngularVelocityMin = -100f,
            AngularVelocityMax = 100f,
            ScaleAmountMin = 0.08f,
            ScaleAmountMax = 0.22f,
            ColorRamp = gradient,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        });
    }
}
