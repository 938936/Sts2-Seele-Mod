using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Visual timeline of 「初醒新芽」.
///
/// 0.00–0.92s: a bud of pale blue-white petals swells at the caster's feet while small blue
///             blossoms sprout on the ground and a column of blue-violet ribbons with a warm
///             golden core rises behind her. Diagonal blue/white rays and rising sparkles make
///             the night-garden bloom; the lotus unfolds from the outside in.
/// 0.92s      : <see cref="Impact"/> — the bloom is fully open: a warm flash and gold pulse ring
///             burst from the heart, the rays surge, and four violet / gold / mint / cyan boon
///             motes spiral up around the caster (Quantum Superposition, Energy, Heal, Ring
///             Energy). The card grants its boons on this same frame.
/// 0.92–1.74s : the lotus, ribbon column and drifting light hold and breathe.
/// 1.74–2.35s : everything fades; the flowers drift open a little and the ribbon column dims.
///
/// The back ribbon column lives on <see cref="NCombatRoom.BackCombatVfxContainer"/> so the
/// caster stays crisp against the light; every other layer is under the presentation director
/// on <see cref="NCombatRoom.CombatVfxContainer"/>. The director frees this node (and its back
/// layer) on completion or interruption, so an interrupted play cannot leave light behind.
/// </summary>
public partial class ChuXingXinYaVfx : Node2D
{
    public const float TotalSeconds = 2.35f;
    public const float BloomSeconds = 0.92f;

    private const float FadeStartSeconds = 1.74f;
    private const float FadeSeconds = 0.56f;

    private const string RibbonPath = MainFile.ResPath + "/images/scenes/vfx/chu_xing_xin_ya_ribbon.png";
    private const string RibbonBloomPath = MainFile.ResPath + "/images/scenes/vfx/chu_xing_xin_ya_ribbon_bloom.png";
    private const string BlossomPath = MainFile.ResPath + "/images/scenes/vfx/chu_xing_xin_ya_blossom.png";
    private const string GlowPath = MainFile.ResPath + "/images/scenes/vfx/soft_glow.png";
    private const string AuraPath = MainFile.ResPath + "/images/scenes/vfx/liang_zi_aura.png";
    private const string SparklePath = MainFile.ResPath + "/images/scenes/vfx/diao_ling_sparkle.png";
    private const string WidePetalPath = MainFile.ResPath + "/images/scenes/vfx/diao_ling_petal_a.png";
    private const string WideGlowPath = MainFile.ResPath + "/images/scenes/vfx/diao_ling_petal_a_glow.png";
    private const string SlenderPetalPath = MainFile.ResPath + "/images/scenes/vfx/diao_ling_petal_c.png";
    private const string SlenderGlowPath = MainFile.ResPath + "/images/scenes/vfx/diao_ling_petal_c_glow.png";

    // Transparent borders baked into the shared petal textures by tools/vfx/make_diao_ling.py.
    private const float PetalPad = 6f;
    private const float GlowPad = 72f;

    // Fixed effect sizes: nothing here scales with the caster's hitbox or with an enemy.
    private const float BaseAboveFeet = 12f;
    private const float RibbonTargetHeight = 740f;
    private const float RibbonSink = 20f;
    private const float HaloWidth = 920f;
    private const float HeartGlowSize = 540f;
    private const float AuraFlashSize = 560f;
    private const float RingRadiusX = 205f;
    private const float RingRadiusY = 78f;
    private const int RingSegments = 56;

    // Petal choreography (fractions of BloomSeconds).
    private const float AppearSpan = 0.10f;
    private const float OpenStagger = 0.22f;
    private const float OpenSpan = 0.64f;
    private const float InnerDelay = 0.04f;
    private const float ClosedRatio = 0.13f;
    private const float BudScale = 0.22f;
    private const float FadeDrift = 0.06f;
    private const float FadeGrow = 0.055f;
    private const float PetalGlowAlpha = 0.30f;

    private sealed class Petal
    {
        public Sprite2D Body = null!;
        public Sprite2D? Glow;
        public float AngleDeg;
        public float BaseScale;
        public float Start;
        public Color Tint;
        public Color GlowTint;
    }

    private sealed class GroundFlower
    {
        public Sprite2D Sprite = null!;
        public Vector2 Offset;
        public float TargetScale;
        public float Delay;
        public float Phase;
        public Color Tint;
    }

    private sealed class Ray
    {
        public Node2D Pivot = null!;
        public Sprite2D Beam = null!;
        public float BaseAngle;
        public float Delay;
        public float PeakAlpha;
        public Color Tint;
    }

    private sealed class Ring
    {
        public Line2D Line = null!;
        public float BaseWidth;
        public float Delay;
        public float Duration;
        public float FromScale;
        public float ToScale;
        public float PeakAlpha;
        public Color Tint;
        public bool FromImpact;
    }

    private sealed class Sparkle
    {
        public Sprite2D Sprite = null!;
        public Vector2 Origin;
        public Vector2 Drift;
        public float Delay;
        public float Duration;
        public float Size;
        public float Phase;
        public float Spin;
        public Color Tint;
        public bool Burst;
        public Vector2 BurstDir;
        public float BurstFrom;
        public float BurstTravel;
    }

    private sealed class BoonMote
    {
        public Sprite2D Glow = null!;
        public Sprite2D Core = null!;
        public Color Tint;
        public float Delay;
        public float Duration;
        public float StartAngle;
        public float Radius;
        public float Rise;
    }

    private readonly List<Petal> _petals = [];
    private readonly List<GroundFlower> _groundFlowers = [];
    private readonly List<Ray> _rays = [];
    private readonly List<Ring> _rings = [];
    private readonly List<Sparkle> _sparkles = [];
    private readonly List<BoonMote> _boonMotes = [];

    private Vector2 _center;
    private Vector2 _heartLocal;
    private Vector2 _heartGlobal;

    private Node2D? _backRoot;
    private Node2D? _ribbonPivot;
    private Sprite2D? _ribbonBody;
    private Sprite2D? _ribbonBloom;
    private Sprite2D? _halo;

    private Sprite2D? _heartGlow;
    private Sprite2D? _auraFlash;
    private CpuParticles2D? _motes;
    private CpuParticles2D? _petalParticles;

    private float _elapsed;
    private float _blessAt = -1f;
    private bool _impacted;
    private bool _freed;

    public static ChuXingXinYaVfx Create(Vector2 center, Vector2 feet)
    {
        var heart = feet + new Vector2(0f, -BaseAboveFeet);
        return new ChuXingXinYaVfx
        {
            _center = center,
            _heartGlobal = heart,
            _heartLocal = heart - center,
        };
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
        BuildHeartGlow();
        BuildRays();
        BuildGroundRings();
        BuildFlower();
        BuildGroundFlowers();
        BuildAuraFlash();
        BuildBoonMotes();
        BuildParticles();
        BuildSparkles();

        ApplyTimeline();
    }

    public override void _ExitTree()
    {
        _freed = true;
        FreeBackLayer();
    }

    /// <summary>
    /// The bloom is fully open: flash, golden pulse ring, ray surge, burst stars and the four
    /// boon motes start from this frame. Idempotent.
    /// </summary>
    public void Impact()
    {
        if (_impacted) return;
        _impacted = true;
        _blessAt = _elapsed;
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
        float p = Clamp01(t / BloomSeconds);
        float fade = SmoothStep((t - FadeStartSeconds) / FadeSeconds);
        float masterAlpha = 1f - fade;

        // Root alpha fades both containers together. Back-layer children get the back root's
        // alpha via the same value, so the ribbon never outlives the front lotus.
        Modulate = new Color(1f, 1f, 1f, masterAlpha);
        if (_backRoot != null && GodotObject.IsInstanceValid(_backRoot))
        {
            _backRoot.Modulate = new Color(1f, 1f, 1f, masterAlpha);
        }

        float sinceImpact = _impacted ? Mathf.Max(t - _blessAt, 0f) : -1f;
        float impactPulse = sinceImpact >= 0f ? Mathf.Exp(-sinceImpact * 5.2f) : 0f;

        ApplyBackLayer(t, p, fade, impactPulse);
        ApplyHeart(t, p, sinceImpact, impactPulse);
        ApplyFlower(p, fade);
        ApplyRays(t, p, fade, sinceImpact, impactPulse);
        ApplyRings(t, fade);
        ApplyGroundFlowers(t, fade);
        ApplyBoonMotes(t, fade);
        ApplySparkles(t, fade);

        if (_motes != null) _motes.Emitting = t > 0.12f && t < 1.68f;
        if (_petalParticles != null) _petalParticles.Emitting = t > 0.16f && t < 1.62f;
    }

    // ---------------------------------------------------------------------------------------
    // Back layer: ribbon column, halo, pillar, on the room's back VFX container.
    // ---------------------------------------------------------------------------------------

    private void BuildBackLayer()
    {
        var room = NCombatRoom.Instance;
        if (room == null) return;

        var root = new Node2D();
        root.Name = "ChuXingXinYaBackLayer";
        room.BackCombatVfxContainer.AddChildSafely(root);
        root.GlobalPosition = _heartGlobal;
        _backRoot = root;

        var glowTexture = LoadTexture(GlowPath);
        if (glowTexture != null)
        {
            float haloScale = HaloWidth / glowTexture.GetWidth();
            _halo = new Sprite2D
            {
                Texture = glowTexture,
                Material = Additive(),
                Position = new Vector2(0f, -175f),
                Scale = Vector2.One * haloScale,
                Modulate = new Color(0.58f, 0.72f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            root.AddChild(_halo);
        }

        var ribbonTexture = LoadTexture(RibbonPath);
        var ribbonBloomTexture = LoadTexture(RibbonBloomPath);
        if (ribbonTexture == null && ribbonBloomTexture == null) return;

        var reference = ribbonTexture ?? ribbonBloomTexture!;
        float ribbonScale = RibbonTargetHeight / reference.GetHeight();
        var pivot = new Node2D { Name = "RibbonPivot" };
        root.AddChild(pivot);
        _ribbonPivot = pivot;

        if (ribbonBloomTexture != null)
        {
            float h = ribbonBloomTexture.GetHeight() * ribbonScale;
            _ribbonBloom = new Sprite2D
            {
                Texture = ribbonBloomTexture,
                Material = Additive(),
                Position = new Vector2(0f, -h * 0.5f + RibbonSink),
                Scale = Vector2.One * ribbonScale,
                Modulate = new Color(0.72f, 0.80f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            pivot.AddChild(_ribbonBloom);
        }

        if (ribbonTexture != null)
        {
            float h = ribbonTexture.GetHeight() * ribbonScale;
            _ribbonBody = new Sprite2D
            {
                Texture = ribbonTexture,
                Material = Additive(),
                Position = new Vector2(0f, -h * 0.5f + RibbonSink),
                Scale = Vector2.One * ribbonScale,
                Modulate = new Color(0.97f, 0.97f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            pivot.AddChild(_ribbonBody);
        }
    }

    private void ApplyBackLayer(float t, float p, float fade, float impactPulse)
    {
        float grow = EaseOutCubic(Clamp01((t - 0.06f) / 0.42f));

        if (_halo != null)
        {
            float alpha = SmoothStep((t - 0.02f) / 0.5f) * (1f - fade) * (0.30f + 0.14f * impactPulse);
            _halo.Modulate = new Color(0.58f, 0.72f, 1f, alpha);
        }

        if (_ribbonPivot != null)
        {
            // Unfurls from the heart: narrow and short at first, full height by ~0.45s.
            float pulseScale = 1f + 0.035f * impactPulse;
            _ribbonPivot.Scale = new Vector2(
                Mathf.Lerp(0.52f, 1f, grow) * pulseScale,
                Mathf.Lerp(0.10f, 1f, grow) * Mathf.Lerp(1f, 1.06f, impactPulse));
            _ribbonPivot.Rotation = Mathf.Sin(t * 1.4f) * 0.012f * grow;
            _ribbonPivot.Position = new Vector2(0f, -18f * fade);
        }

        if (_ribbonBody != null)
        {
            float alpha = SmoothStep((t - 0.08f) / 0.34f) * (0.90f + 0.10f * impactPulse);
            _ribbonBody.Modulate = new Color(0.97f, 0.97f, 1f, alpha);
        }

        if (_ribbonBloom != null)
        {
            float alpha = SmoothStep((t - 0.04f) / 0.40f) * (0.52f + 0.26f * impactPulse);
            _ribbonBloom.Modulate = new Color(0.72f, 0.80f, 1f, alpha);
        }

    }

    private void FreeBackLayer()
    {
        if (_backRoot != null && GodotObject.IsInstanceValid(_backRoot))
        {
            _backRoot.QueueFreeSafely();
        }
        _backRoot = null;
        _ribbonPivot = null;
        _ribbonBody = null;
        _ribbonBloom = null;
        _halo = null;
    }

    // ---------------------------------------------------------------------------------------
    // Front layer: glow, rays, rings, lotus, ground blossoms, motes, sparkles.
    // ---------------------------------------------------------------------------------------

    private void BuildHeartGlow()
    {
        var texture = LoadTexture(GlowPath);
        if (texture == null) return;

        float scale = HeartGlowSize / texture.GetWidth();
        _heartGlow = new Sprite2D
        {
            Texture = texture,
            Material = Additive(),
            Position = _heartLocal,
            Scale = Vector2.One * scale,
            Modulate = new Color(1f, 0.92f, 0.78f, 0f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(_heartGlow);
    }

    private void BuildAuraFlash()
    {
        var texture = LoadTexture(AuraPath);
        if (texture == null) return;

        float scale = AuraFlashSize / texture.GetWidth();
        _auraFlash = new Sprite2D
        {
            Texture = texture,
            Material = Additive(),
            Position = _heartLocal,
            Scale = Vector2.One * (scale * 0.4f),
            Modulate = new Color(1f, 0.96f, 0.84f, 0f),
            Visible = false,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(_auraFlash);
    }

    private void BuildRays()
    {
        var texture = LoadTexture(GlowPath);
        if (texture == null) return;

        // Angles in degrees, 0 = right, -90 = straight up. Beams fan out of the flower heart;
        // matched to the card art's blue light streaks sweeping diagonally up from the blossom.
        (float angle, float length, float width, float alpha, float delay, Color tint)[] specs =
        [
            (-160f, 370f, 28f, 0.58f, 0.16f, new Color(0.40f, 0.60f, 1f)),
            (-138f, 440f, 34f, 0.66f, 0.10f, new Color(0.48f, 0.74f, 1f)),
            (-116f, 510f, 38f, 0.72f, 0.06f, new Color(0.62f, 0.78f, 1f)),
            (-94f, 560f, 44f, 0.80f, 0.03f, new Color(1f, 0.90f, 0.70f)),
            (-72f, 510f, 38f, 0.72f, 0.06f, new Color(0.68f, 0.76f, 1f)),
            (-50f, 440f, 34f, 0.66f, 0.10f, new Color(0.48f, 0.74f, 1f)),
            (-20f, 370f, 28f, 0.58f, 0.16f, new Color(0.40f, 0.60f, 1f)),
        ];

        float texW = texture.GetWidth();
        float texH = texture.GetHeight();
        foreach (var spec in specs)
        {
            var pivot = new Node2D
            {
                Position = _heartLocal,
                Rotation = Mathf.DegToRad(spec.angle),
                Scale = new Vector2(0.15f, 1f),
            };
            AddChild(pivot);

            var beam = new Sprite2D
            {
                Texture = texture,
                Material = Additive(),
                Position = new Vector2(spec.length * 0.36f, 0f),
                Scale = new Vector2(spec.length / texW, spec.width / texH),
                Modulate = new Color(spec.tint.R, spec.tint.G, spec.tint.B, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            pivot.AddChild(beam);

            _rays.Add(new Ray
            {
                Pivot = pivot,
                Beam = beam,
                BaseAngle = Mathf.DegToRad(spec.angle),
                Delay = spec.delay,
                PeakAlpha = spec.alpha,
                Tint = spec.tint,
            });
        }
    }

    private void ApplyRays(float t, float p, float fade, float sinceImpact, float impactPulse)
    {
        float surge = _impacted ? EaseOutCubic(Clamp01(sinceImpact / 0.34f)) : 0f;
        foreach (var ray in _rays)
        {
            float grow = EaseOutCubic(Clamp01((t - ray.Delay) / 0.56f));
            float appear = SmoothStep((t - ray.Delay) / 0.20f);
            float sway = Mathf.Sin(t * 2.2f + ray.Delay * 9f) * 0.012f * grow;
            ray.Pivot.Rotation = ray.BaseAngle + sway;
            ray.Pivot.Scale = new Vector2(grow * (1f + 0.22f * surge), 1f + 0.20f * impactPulse);

            // The rays build during the bloom, dim slightly during the hold, then surge at impact.
            float hold = 0.72f + 0.28f * SmoothStep(sinceImpact >= 0f ? sinceImpact / 0.18f : 0f);
            float alpha = appear * ray.PeakAlpha * (1f - fade) * hold * (0.62f + 0.38f * impactPulse);
            ray.Beam.Modulate = new Color(ray.Tint.R, ray.Tint.G, ray.Tint.B, Mathf.Clamp(alpha, 0f, 1f));
        }
    }

    private void BuildGroundRings()
    {
        // One cool ring spreading as the bud opens, then two rings (warm gold + pale blue)
        // bursting out from the heart on the impact frame.
        AddRing(new Color(0.66f, 0.86f, 1f), 5.5f, 0.50f, 0.05f, 0.78f, 0.34f, 1.32f, 0.46f, false);
        AddRing(new Color(1f, 0.88f, 0.62f), 7.0f, 0.62f, 0.00f, 0.72f, 0.46f, 1.58f, 0.62f, true);
        AddRing(new Color(0.62f, 0.82f, 1f), 4.5f, 0.46f, 0.09f, 0.84f, 0.58f, 1.78f, 0.44f, true);
    }

    private void AddRing(Color tint, float width, float peakAlpha, float delay, float duration, float fromScale, float toScale, float offsetY, bool fromImpact)
    {
        var points = new Vector2[RingSegments];
        for (int i = 0; i < RingSegments; i++)
        {
            float angle = Mathf.Tau * i / RingSegments;
            points[i] = new Vector2(Mathf.Cos(angle) * RingRadiusX, Mathf.Sin(angle) * RingRadiusY);
        }

        var line = new Line2D
        {
            Points = points,
            Closed = true,
            Width = width,
            DefaultColor = tint,
            Material = Additive(),
            Position = _heartLocal + new Vector2(0f, offsetY),
            Scale = Vector2.One * fromScale,
            Modulate = new Color(1f, 1f, 1f, 0f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        AddChild(line);

        _rings.Add(new Ring
        {
            Line = line,
            BaseWidth = width,
            Delay = delay,
            Duration = duration,
            FromScale = fromScale,
            ToScale = toScale,
            PeakAlpha = peakAlpha,
            Tint = tint,
            FromImpact = fromImpact,
        });
    }

    private void ApplyRings(float t, float fade)
    {
        foreach (var ring in _rings)
        {
            float start = ring.FromImpact ? (_impacted ? _blessAt + ring.Delay : float.PositiveInfinity) : ring.Delay;
            float u = (t - start) / ring.Duration;
            if (float.IsInfinity(start) || u <= 0f || u >= 1f || fade >= 1f)
            {
                ring.Line.Modulate = new Color(ring.Tint.R, ring.Tint.G, ring.Tint.B, 0f);
                continue;
            }

            float eased = EaseOutCubic(u);
            ring.Line.Scale = Vector2.One * Mathf.Lerp(ring.FromScale, ring.ToScale, eased);
            ring.Line.Width = ring.BaseWidth * Mathf.Lerp(1f, 0.35f, u);

            // Fast fade-in, long fade-out.
            float alpha = SmoothStep(u / 0.10f) * (1f - SmoothStep((u - 0.28f) / 0.72f)) * ring.PeakAlpha * (1f - fade);
            ring.Line.Modulate = new Color(ring.Tint.R, ring.Tint.G, ring.Tint.B, Mathf.Clamp(alpha, 0f, 1f));
        }
    }

    private void BuildFlower()
    {
        // Outer lotus petals: broad, cool blue-white, spread low and wide around the caster's legs.
        var wide = LoadTexture(WidePetalPath);
        if (wide != null)
        {
            var wideGlow = LoadTexture(WideGlowPath);
            var outerTint = new Color(0.82f, 0.90f, 1f);
            var outerGlow = new Color(0.55f, 0.75f, 1f);
            (float angle, float length)[] outer =
            [
                (88f, 196f), (-88f, 196f),
                (72f, 206f), (-72f, 206f),
                (50f, 214f), (-50f, 214f),
                (25f, 204f), (-25f, 204f),
                (0f, 190f),
            ];
            foreach (var (angle, length) in outer)
            {
                AddPetal(wide, wideGlow, angle, length, outerTint, outerGlow, 0f);
            }
        }

        // Inner petals: slender, shorter, warm white-gold, opening a beat after the outer cup.
        var slender = LoadTexture(SlenderPetalPath);
        if (slender != null)
        {
            var slenderGlow = LoadTexture(SlenderGlowPath);
            var innerTint = new Color(1.0f, 0.96f, 0.86f);
            var innerGlow = new Color(1.0f, 0.84f, 0.56f);
            (float angle, float length)[] inner =
            [
                (84f, 128f), (-84f, 128f),
                (62f, 136f), (-62f, 136f),
                (38f, 128f), (-38f, 128f),
                (12f, 116f), (-12f, 116f),
            ];
            foreach (var (angle, length) in inner)
            {
                AddPetal(slender, slenderGlow, angle, length, innerTint, innerGlow, InnerDelay);
            }
        }
    }

    private void AddPetal(Texture2D body, Texture2D? glow, float angleDeg, float length, Color tint, Color glowTint, float extraDelay)
    {
        bool flip = angleDeg < 0f;
        var petal = new Petal
        {
            AngleDeg = angleDeg,
            BaseScale = length / (body.GetHeight() - 2f * PetalPad),
            Start = 0.02f + OpenStagger * (1f - Mathf.Min(Mathf.Abs(angleDeg) / 90f, 1f)) + extraDelay,
            Tint = tint,
            GlowTint = glowTint,
        };

        if (glow != null)
        {
            petal.Glow = new Sprite2D
            {
                Texture = glow,
                Material = Additive(),
                Position = _heartLocal,
                Centered = false,
                Offset = new Vector2(-glow.GetWidth() * 0.5f, -(glow.GetHeight() - PetalPad - GlowPad)),
                FlipH = flip,
                Modulate = new Color(glowTint.R, glowTint.G, glowTint.B, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            AddChild(petal.Glow);
        }

        petal.Body = new Sprite2D
        {
            Texture = body,
            Position = _heartLocal,
            Centered = false,
            Offset = new Vector2(-body.GetWidth() * 0.5f, -(body.GetHeight() - PetalPad)),
            FlipH = flip,
            Modulate = new Color(tint.R, tint.G, tint.B, 0f),
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        };
        AddChild(petal.Body);

        _petals.Add(petal);
    }

    private void ApplyFlower(float p, float fade)
    {
        float appear = SmoothStep(p / AppearSpan);

        foreach (var petal in _petals)
        {
            float open = EaseOutQuad((p - petal.Start) / OpenSpan);
            float rotation = Mathf.DegToRad(petal.AngleDeg * (ClosedRatio + (1f - ClosedRatio) * open + FadeDrift * fade));
            float scale = petal.BaseScale * Mathf.Lerp(BudScale, 1f, SmoothStep(open)) * (1f + FadeGrow * fade);
            float alpha = appear;

            petal.Body.Rotation = rotation;
            petal.Body.Scale = Vector2.One * scale;
            petal.Body.Modulate = new Color(petal.Tint.R, petal.Tint.G, petal.Tint.B, alpha);

            if (petal.Glow != null)
            {
                petal.Glow.Rotation = rotation;
                petal.Glow.Scale = Vector2.One * scale;
                float glowAlpha = appear * PetalGlowAlpha * (0.9f + 0.4f * open);
                petal.Glow.Modulate = new Color(petal.GlowTint.R, petal.GlowTint.G, petal.GlowTint.B, Mathf.Clamp(glowAlpha, 0f, 1f));
            }
        }
    }

    private void ApplyHeart(float t, float p, float sinceImpact, float impactPulse)
    {
        float build = SmoothStep((t - 0.02f) / 0.52f);
        float fade = SmoothStep((t - FadeStartSeconds) / FadeSeconds);
        if (_heartGlow != null)
        {
            float alpha = Mathf.Clamp(build * (1f - fade) * (0.42f + 0.30f * impactPulse), 0f, 1f);
            float pulse = 1f + 0.10f * Mathf.Sin(t * 5.2f) * build + 0.12f * impactPulse;
            float baseScale = HeartGlowSize / _heartGlow.Texture!.GetWidth();
            _heartGlow.Scale = Vector2.One * (baseScale * Mathf.Lerp(0.55f, 1f, build) * pulse);
            _heartGlow.Modulate = new Color(1f, 0.92f, 0.78f, alpha);
        }

        if (_auraFlash != null)
        {
            if (!_impacted || sinceImpact < 0f || sinceImpact > 0.42f)
            {
                _auraFlash.Visible = false;
                _auraFlash.Modulate = new Color(1f, 0.96f, 0.84f, 0f);
            }
            else
            {
                float u = Clamp01(sinceImpact / 0.42f);
                float alpha = SmoothStep(u / 0.08f) * (1f - SmoothStep((u - 0.15f) / 0.85f));
                float scale = AuraFlashSize / _auraFlash.Texture!.GetWidth();
                _auraFlash.Visible = true;
                _auraFlash.Scale = Vector2.One * (scale * Mathf.Lerp(0.45f, 1.18f, EaseOutCubic(u)));
                _auraFlash.Rotation = u * 0.5f;
                _auraFlash.Modulate = new Color(1f, 0.96f, 0.84f, Mathf.Clamp(alpha, 0f, 1f));
            }
        }
    }

    private void BuildGroundFlowers()
    {
        var texture = LoadTexture(BlossomPath);
        if (texture == null) return;

        // Fixed night-garden layout around the lotus base; the two sides are near-mirrored with
        // small differences so it feels grown rather than copied.
        (float x, float y, float size, float delay, float phase, float shade)[] spots =
        [
            (-286f, -34f, 42f, 0.04f, 0.3f, 0.86f),
            (276f, -38f, 46f, 0.06f, 1.7f, 0.90f),
            (-232f, -20f, 52f, 0.10f, 2.6f, 0.96f),
            (218f, -18f, 48f, 0.09f, 0.9f, 0.92f),
            (-172f, -36f, 40f, 0.16f, 3.9f, 0.84f),
            (160f, -30f, 44f, 0.14f, 2.2f, 0.88f),
            (-112f, -18f, 46f, 0.22f, 5.1f, 0.94f),
            (106f, -22f, 38f, 0.20f, 4.3f, 0.86f),
            (-58f, -34f, 36f, 0.28f, 0.7f, 0.82f),
            (62f, -34f, 42f, 0.26f, 3.1f, 0.90f),
            (-238f, -38f, 34f, 0.13f, 5.6f, 0.80f),
            (244f, -28f, 36f, 0.12f, 2.9f, 0.84f),
        ];

        foreach (var spot in spots)
        {
            var sprite = new Sprite2D
            {
                Texture = texture,
                Position = _heartLocal + new Vector2(spot.x, spot.y),
                Scale = Vector2.Zero,
                Modulate = new Color(spot.shade * 0.90f, spot.shade * 0.95f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            AddChild(sprite);
            _groundFlowers.Add(new GroundFlower
            {
                Sprite = sprite,
                Offset = new Vector2(spot.x, spot.y),
                TargetScale = spot.size / texture.GetWidth(),
                Delay = spot.delay,
                Phase = spot.phase,
                Tint = new Color(spot.shade * 0.90f, spot.shade * 0.95f, 1f),
            });
        }
    }

    private void ApplyGroundFlowers(float t, float fade)
    {
        foreach (var flower in _groundFlowers)
        {
            float u = Clamp01((t - flower.Delay) / 0.36f);
            float grow = EaseOutBack(u);
            float alpha = SmoothStep(u / 0.5f) * (1f - fade * 0.85f);
            float sway = Mathf.Sin(t * 2.4f + flower.Phase) * 0.085f;
            flower.Sprite.Scale = Vector2.One * (flower.TargetScale * Mathf.Max(grow, 0f));
            flower.Sprite.Rotation = sway * u;
            flower.Sprite.Position = _heartLocal + flower.Offset + new Vector2(0f, -3f * SmoothStep(u));
            flower.Sprite.Modulate = new Color(flower.Tint.R, flower.Tint.G, flower.Tint.B, Mathf.Clamp(alpha, 0f, 1f));
        }
    }

    private void BuildBoonMotes()
    {
        var glowTexture = LoadTexture(GlowPath);
        var sparkTexture = LoadTexture(SparklePath);
        if (glowTexture == null || sparkTexture == null) return;

        (Color tint, float startAngle)[] specs =
        [
            (new Color(0.70f, 0.52f, 1.0f), -2.52f), // violet  — 量子叠加
            (new Color(1.0f, 0.82f, 0.42f), -1.84f),  // gold    — 能量
            (new Color(0.52f, 0.95f, 0.77f), -1.26f), // mint    — 愈合
            (new Color(0.46f, 0.82f, 1.0f), -0.62f),  // cyan    — 星环能级
        ];

        for (int i = 0; i < specs.Length; i++)
        {
            var glow = new Sprite2D
            {
                Texture = glowTexture,
                Material = Additive(),
                Scale = Vector2.One * (72f / glowTexture.GetWidth()),
                Modulate = new Color(specs[i].tint.R, specs[i].tint.G, specs[i].tint.B, 0f),
                Visible = false,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(glow);

            var core = new Sprite2D
            {
                Texture = sparkTexture,
                Material = Additive(),
                Scale = Vector2.One * (28f / sparkTexture.GetWidth()),
                Modulate = new Color(1f, 1f, 1f, 0f),
                Visible = false,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(core);

            _boonMotes.Add(new BoonMote
            {
                Glow = glow,
                Core = core,
                Tint = specs[i].tint,
                Delay = 0.03f + i * 0.075f,
                Duration = 0.80f,
                StartAngle = specs[i].startAngle,
                Radius = 86f + 10f * (i % 2),
                Rise = 188f + 14f * i,
            });
        }
    }

    private void ApplyBoonMotes(float t, float fade)
    {
        if (!_impacted || _blessAt < 0f)
        {
            foreach (var mote in _boonMotes)
            {
                mote.Glow.Visible = false;
                mote.Core.Visible = false;
            }
            return;
        }

        foreach (var mote in _boonMotes)
        {
            float u = (t - (_blessAt + mote.Delay)) / mote.Duration;
            if (u <= 0f || u >= 1f)
            {
                mote.Glow.Visible = false;
                mote.Core.Visible = false;
                continue;
            }

            // Spiral up around the caster, narrowing toward the body as the mote is absorbed.
            float eased = EaseOutCubic(u);
            float angle = mote.StartAngle + u * Mathf.Tau * 0.82f;
            float radius = mote.Radius * (1f - 0.52f * eased);
            Vector2 pos = _heartLocal + new Vector2(
                Mathf.Cos(angle) * radius,
                Mathf.Sin(angle) * 22f - mote.Rise * eased);

            float alpha = SmoothStep(u / 0.12f) * (1f - SmoothStep((u - 0.62f) / 0.38f));
            float twinkle = 0.82f + 0.18f * Mathf.Sin(t * 17f + mote.StartAngle * 3f);
            float grow = Mathf.Lerp(0.45f, 1f, SmoothStep(u / 0.3f));

            mote.Glow.Visible = true;
            mote.Glow.Position = pos;
            mote.Glow.Scale = Vector2.One * (72f / mote.Glow.Texture!.GetWidth() * grow * twinkle);
            mote.Glow.Modulate = new Color(mote.Tint.R, mote.Tint.G, mote.Tint.B, 0.68f * alpha);

            mote.Core.Visible = true;
            mote.Core.Position = pos;
            mote.Core.Rotation = angle + u * 1.4f;
            mote.Core.Scale = Vector2.One * (28f / mote.Core.Texture!.GetWidth() * grow);
            mote.Core.Modulate = new Color(1f, 1f, 1f, alpha);
        }
    }

    private void BuildParticles()
    {
        var sparkTexture = LoadTexture(SparklePath);
        if (sparkTexture != null)
        {
            var gradient = new Gradient();
            gradient.SetColor(0, new Color(0.82f, 0.94f, 1f, 0f));
            gradient.AddPoint(0.16f, new Color(0.95f, 0.98f, 1f, 0.95f));
            gradient.AddPoint(0.55f, new Color(0.92f, 0.86f, 1f, 0.85f));
            gradient.AddPoint(0.82f, new Color(1f, 0.88f, 0.62f, 0.72f));
            gradient.SetColor(1, new Color(1f, 0.86f, 0.60f, 0f));

            _motes = new CpuParticles2D
            {
                Texture = sparkTexture,
                Material = Additive(),
                Emitting = false,
                Amount = 18,
                Lifetime = 1.15f,
                LocalCoords = true,
                Position = _heartLocal + new Vector2(0f, -28f),
                EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
                EmissionSphereRadius = 175f,
                Direction = new Vector2(0f, -1f),
                Spread = 48f,
                Gravity = new Vector2(0f, -26f),
                InitialVelocityMin = 32f,
                InitialVelocityMax = 105f,
                AngularVelocityMin = -60f,
                AngularVelocityMax = 60f,
                ScaleAmountMin = 0.075f,
                ScaleAmountMax = 0.21f,
                ColorRamp = gradient,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(_motes);
        }

        var petalTexture = LoadTexture(WidePetalPath);
        if (petalTexture != null)
        {
            var gradient = new Gradient();
            gradient.SetColor(0, new Color(0.82f, 0.90f, 1f, 0f));
            gradient.AddPoint(0.18f, new Color(0.92f, 0.96f, 1f, 0.88f));
            gradient.AddPoint(0.66f, new Color(0.72f, 0.80f, 1f, 0.72f));
            gradient.SetColor(1, new Color(0.62f, 0.70f, 1f, 0f));

            _petalParticles = new CpuParticles2D
            {
                Texture = petalTexture,
                Emitting = false,
                Amount = 6,
                Lifetime = 1.42f,
                LocalCoords = true,
                Position = _heartLocal + new Vector2(0f, -24f),
                EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
                EmissionSphereRadius = 150f,
                Direction = new Vector2(0f, -1f),
                Spread = 68f,
                Gravity = new Vector2(0f, -44f),
                InitialVelocityMin = 36f,
                InitialVelocityMax = 92f,
                AngularVelocityMin = -46f,
                AngularVelocityMax = 46f,
                ScaleAmountMin = 0.024f,
                ScaleAmountMax = 0.042f,
                ColorRamp = gradient,
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            AddChild(_petalParticles);
        }
    }

    private void BuildSparkles()
    {
        var texture = LoadTexture(SparklePath);
        if (texture == null) return;

        // Ambient sparkles: drifting up out of the bloom.
        (float x, float y, float size, float delay, float duration, float phase, Color tint)[] ambient =
        [
            (-198f, -64f, 26f, 0.14f, 1.25f, 0.4f, new Color(0.78f, 0.90f, 1f)),
            (186f, -58f, 22f, 0.20f, 1.20f, 1.9f, new Color(0.82f, 0.92f, 1f)),
            (-128f, -104f, 30f, 0.24f, 1.30f, 3.1f, new Color(1f, 0.96f, 0.82f)),
            (138f, -110f, 20f, 0.28f, 1.18f, 4.4f, new Color(0.80f, 0.88f, 1f)),
            (-62f, -122f, 24f, 0.34f, 1.28f, 5.2f, new Color(1f, 0.92f, 0.72f)),
            (58f, -128f, 28f, 0.38f, 1.22f, 2.3f, new Color(0.88f, 0.92f, 1f)),
            (-232f, -102f, 18f, 0.42f, 1.15f, 0.8f, new Color(0.72f, 0.84f, 1f)),
            (238f, -96f, 20f, 0.46f, 1.20f, 3.8f, new Color(0.86f, 0.94f, 1f)),
            (-164f, -158f, 22f, 0.55f, 1.18f, 1.3f, new Color(0.80f, 0.90f, 1f)),
            (168f, -150f, 26f, 0.62f, 1.12f, 2.8f, new Color(1f, 0.92f, 0.74f)),
            (-88f, -186f, 18f, 0.72f, 1.08f, 4.9f, new Color(0.86f, 0.90f, 1f)),
            (92f, -178f, 22f, 0.80f, 1.02f, 5.9f, new Color(0.78f, 0.88f, 1f)),
            (-252f, -46f, 18f, 0.50f, 1.10f, 2.1f, new Color(0.86f, 0.92f, 1f)),
            (262f, -50f, 16f, 0.58f, 1.08f, 4.1f, new Color(0.72f, 0.84f, 1f)),
            (0f, -92f, 32f, 0.30f, 1.40f, 0.9f, new Color(1f, 0.95f, 0.80f)),
            (-24f, -214f, 20f, 0.88f, 0.96f, 3.4f, new Color(0.80f, 0.90f, 1f)),
        ];
        foreach (var s in ambient)
        {
            AddSparkle(texture, new Vector2(s.x, s.y), new Vector2((s.x < 0f ? -1f : 1f) * 10f, -48f - (s.size * 0.9f)), s.delay, s.duration, s.size, s.phase, 0.7f, s.tint, false, Vector2.Zero, 0f, 0f);
        }

        // Burst sparkles on the impact frame: thrown out radially from the heart.
        (float angleDeg, float size, float delay, float duration, float travel, Color tint)[] burst =
        [
            (-164f, 26f, 0.00f, 0.56f, 250f, new Color(0.72f, 0.86f, 1f)),
            (-142f, 34f, 0.02f, 0.60f, 300f, new Color(0.90f, 0.94f, 1f)),
            (-121f, 28f, 0.00f, 0.54f, 280f, new Color(1f, 0.93f, 0.76f)),
            (-100f, 30f, 0.03f, 0.62f, 320f, new Color(0.82f, 0.92f, 1f)),
            (-79f, 36f, 0.00f, 0.58f, 330f, new Color(1f, 0.90f, 0.68f)),
            (-58f, 28f, 0.02f, 0.56f, 300f, new Color(0.84f, 0.92f, 1f)),
            (-37f, 32f, 0.01f, 0.60f, 290f, new Color(0.88f, 0.84f, 1f)),
            (-17f, 24f, 0.03f, 0.54f, 250f, new Color(0.72f, 0.86f, 1f)),
            (-178f, 20f, 0.04f, 0.52f, 220f, new Color(0.84f, 0.92f, 1f)),
            (-2f, 20f, 0.04f, 0.52f, 220f, new Color(0.84f, 0.92f, 1f)),
            (-131f, 18f, 0.06f, 0.50f, 210f, new Color(0.88f, 0.80f, 1f)),
            (-49f, 18f, 0.06f, 0.50f, 210f, new Color(0.88f, 0.80f, 1f)),
            (-90f, 42f, 0.00f, 0.64f, 360f, new Color(1f, 0.96f, 0.84f)),
        ];
        foreach (var b in burst)
        {
            float rad = Mathf.DegToRad(b.angleDeg);
            AddSparkle(texture, Vector2.Zero, Vector2.Zero, b.delay, b.duration, b.size, b.angleDeg * 0.07f, 1f, b.tint, true, new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)), 34f, b.travel);
        }
    }

    private void AddSparkle(Texture2D texture, Vector2 origin, Vector2 drift, float delay, float duration, float size, float phase, float peakAlpha, Color tint, bool burst, Vector2 burstDir, float burstFrom, float burstTravel)
    {
        var sprite = new Sprite2D
        {
            Texture = texture,
            Material = Additive(),
            Visible = false,
            Modulate = new Color(tint.R, tint.G, tint.B, 0f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(sprite);

        _sparkles.Add(new Sparkle
        {
            Sprite = sprite,
            Origin = origin,
            Drift = drift,
            Delay = delay,
            Duration = duration,
            Size = size,
            Phase = phase,
            Spin = (phase % 1f - 0.5f) * 0.9f,
            Tint = tint,
            Burst = burst,
            BurstDir = burstDir,
            BurstFrom = burstFrom,
            BurstTravel = burstTravel,
        });
    }

    private void ApplySparkles(float t, float fade)
    {
        foreach (var sparkle in _sparkles)
        {
            float start;
            if (sparkle.Burst)
            {
                if (!_impacted || _blessAt < 0f)
                {
                    sparkle.Sprite.Visible = false;
                    continue;
                }
                start = _blessAt + sparkle.Delay;
            }
            else
            {
                start = sparkle.Delay;
            }

            float u = (t - start) / sparkle.Duration;
            if (u <= 0f || u >= 1f || fade >= 1f)
            {
                sparkle.Sprite.Visible = false;
                continue;
            }

            Vector2 pos;
            float scale;
            float alpha;
            if (sparkle.Burst)
            {
                float eased = EaseOutCubic(u);
                pos = _heartLocal + sparkle.BurstDir * (sparkle.BurstFrom + sparkle.BurstTravel * eased);
                scale = sparkle.Size / sparkle.Sprite.Texture!.GetWidth() * Mathf.Lerp(0.35f, 1f, SmoothStep(u / 0.22f));
                alpha = SmoothStep(u / 0.08f) * (1f - SmoothStep((u - 0.22f) / 0.78f));
            }
            else
            {
                float eased = EaseOutQuad(u);
                pos = _heartLocal + sparkle.Origin + sparkle.Drift * eased + new Vector2(Mathf.Sin(u * 4.2f + sparkle.Phase) * 8f, 0f);
                float twinkle = 0.62f + 0.38f * Mathf.Sin(t * 15f + sparkle.Phase);
                float appear = SmoothStep(u / 0.14f);
                alpha = appear * (1f - SmoothStep((u - 0.52f) / 0.48f)) * twinkle;
                scale = sparkle.Size / sparkle.Sprite.Texture!.GetWidth() * Mathf.Lerp(0.55f, 1f, SmoothStep(u / 0.25f));
            }

            sparkle.Sprite.Visible = true;
            sparkle.Sprite.Position = pos;
            sparkle.Sprite.Rotation = sparkle.Phase + sparkle.Spin * u;
            sparkle.Sprite.Scale = Vector2.One * scale;
            sparkle.Sprite.Modulate = new Color(sparkle.Tint.R, sparkle.Tint.G, sparkle.Tint.B, Mathf.Clamp(alpha * 1f, 0f, 1f));
        }
    }

    // ---------------------------------------------------------------------------------------
    // Helpers.
    // ---------------------------------------------------------------------------------------

    private static float Clamp01(float value)
    {
        return Mathf.Clamp(value, 0f, 1f);
    }

    private static float SmoothStep(float t)
    {
        t = Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    private static float EaseOutQuad(float t)
    {
        t = Clamp01(t);
        return 1f - (1f - t) * (1f - t);
    }

    private static float EaseOutCubic(float t)
    {
        t = Clamp01(t);
        return 1f - Mathf.Pow(1f - t, 3f);
    }

    private static float EaseOutBack(float t)
    {
        t = Clamp01(t);
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    private static CanvasItemMaterial Additive()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    private static Texture2D? LoadTexture(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("初醒新芽特效缺少贴图 " + path);
            return null;
        }

        return ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
    }
}
