using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Visual timeline of 「海涌生息」, built from the card art (Selee standing in a rippling cyan
/// shallows while a water stream rises from her raised hand into a glowing star-ring sigil) and
/// the card effect (gain 星环能级 and draw cards). The card's gameplay effect resolves immediately
/// when it is played; this node only owns the 1.5s performance.
///
/// 0.00–0.58s: a cyan tide pool spreads around the caster's feet with expanding ripples, while a
///             luminous crescent wave swells up behind her. From her raised hand a curved stream
///             of seawater spirals up to the upper right, feeding a rotating star-ring sigil that
///             rises out of the hand; bubbles and sparkles drift up from the water.
/// 0.58s      : <see cref="Impact"/> — the star-ring flashes and bursts: circular pulse rings,
///             rays flaring out, a splash of bubbles and star sparkles, two large tide ripples
///             sweeping across the ground and the crescent wave surging. Five star motes spiral
///             from the ring / tide into the caster as 星环能级 is gained.
///             <see cref="StartDraw"/> launches two or three tide-light comets from the ring back
///             over the caster's head into her hand as the drawn cards arrive.
/// 0.58–1.08s : the ring hovers and breathes, the stream keeps flowing, water and sparkles drift
///             while the tide-light comets fly back.
/// 1.08–1.50s : the whole scene fades together (the director keeps a short silent tail afterwards
///             so the chime tail can finish).
///
/// The back layer (deep-sea halo, wave, ground glow and ground ripples) lives on
/// <see cref="NCombatRoom.BackCombatVfxContainer"/> so the caster stays crisp in front of it;
/// the stream, star-ring and every foreground layer are under the presentation director on
/// <see cref="NCombatRoom.CombatVfxContainer"/>. All effect sizes are fixed; nothing scales with
/// the caster's or an enemy's hitbox.
/// </summary>
public partial class HaiYongShengXiVfx : Node2D
{
    public const float TotalSeconds = 1.50f;
    public const float BloomSeconds = 0.58f;

    private const float FadeStartSeconds = 1.08f;
    private const float FadeSeconds = 0.42f;

    // Fixed effect sizes and anchors relative to the caster's feet.
    private const float RingWidth = 290f;
    private const float RingFlashSize = 560f;
    private const float WaveWidth = 460f;
    private const float GroundRadiusX = 280f;
    private const float GroundRadiusY = 82f;
    private const int RingSegments = 64;
    private const int ArcSegments = 28;
    private static readonly Vector2 RingOffset = new(280f, -366f);
    private static readonly Vector2 HandOffset = new(66f, -146f);
    private static readonly Vector2 CoreOffset = new(0f, -154f);

    // The stream render runs bottom-left -> top-right. These are the bright-stream endpoints and
    // the centreline measured from the processed texture by tools/vfx/make_hai_yong_sheng_xi.py.
    private const float StreamStartU = 0.06f;
    private const float StreamStartV = 0.935f;
    private const float StreamEndU = 0.96f;
    private const float StreamEndV = 0.077f;
    private static readonly float[] StreamCurveX = [0.00f, 0.06f, 0.18f, 0.32f, 0.46f, 0.60f, 0.74f, 0.88f, 1.00f];
    private static readonly float[] StreamCurveY = [0.985f, 0.935f, 0.864f, 0.768f, 0.698f, 0.431f, 0.275f, 0.128f, 0.060f];

    private sealed class Ray
    {
        public Sprite2D Beam = null!;
        public float Length;
        public float Width;
        public float PeakAlpha;
        public float Delay;
        public Color Tint;
    }

    private sealed class RingPulse
    {
        public Line2D Line = null!;
        public float BaseWidth;
        public float Delay;
        public float Duration;
        public float FromScale;
        public float ToScale;
        public float PeakAlpha;
        public Color Tint;
    }

    private sealed class Ripple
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

    private sealed class Bubble
    {
        public Sprite2D Sprite = null!;
        public Vector2 Origin;
        public Vector2 Drift;
        public float Rise;
        public float Delay;
        public float Duration;
        public float Size;
        public float Phase;
        public float Sway;
        public Color Tint;
        public bool Burst;
        public Vector2 BurstDir;
        public float BurstFrom;
        public float BurstTravel;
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
        public float Speed;
        public Color Tint;
        public bool Burst;
        public bool Twinkle;
        public Vector2 BurstDir;
        public float BurstFrom;
        public float BurstTravel;
    }

    private sealed class Mote
    {
        public Sprite2D Glow = null!;
        public Sprite2D Core = null!;
        public Vector2 Origin;
        public Vector2 Control;
        public float Delay;
        public float Duration;
        public float StartAngle;
        public float OrbitRadius;
        public float Size;
        public float CoreSize;
        public Color Tint;
    }

    private sealed class DrawComet
    {
        public Sprite2D Glow = null!;
        public Sprite2D Core = null!;
        public Sprite2D Spark = null!;
        public Sprite2D TrailGlow = null!;
        public Sprite2D TrailSpark = null!;
        public Vector2 P0;
        public Vector2 P1;
        public Vector2 P2;
        public Vector2 P3;
        public float Delay;
        public float Duration;
        public float Size;
        public float Phase;
        public Color Tint;
    }

    private readonly List<Ray> _rays = [];
    private readonly List<RingPulse> _ringPulses = [];
    private readonly List<Ripple> _backRipples = [];
    private readonly List<Ripple> _frontArcs = [];
    private readonly List<Bubble> _bubbles = [];
    private readonly List<Sparkle> _sparkles = [];
    private readonly List<Mote> _energyMotes = [];
    private readonly List<DrawComet> _drawComets = [];

    private Vector2 _center;
    private Vector2 _feetLocal;
    private Vector2 _handLocal;
    private Vector2 _ringLocal;
    private Vector2 _coreLocal;

    private Node2D? _backRoot;
    private Sprite2D? _backHalo;
    private Sprite2D? _backGroundGlow;
    private Node2D? _waveRoot;
    private Sprite2D? _waveBody;
    private Sprite2D? _waveBloom;
    private float _waveBaseScale = 1f;
    private float _waveHalfHeight = 281f;

    private Sprite2D? _frontGroundGlow;

    private Node2D? _streamRoot;
    private Sprite2D? _streamBody;
    private Sprite2D? _streamBloom;
    private Sprite2D? _streamHeadGlow;
    private Sprite2D? _streamHeadDrop;
    private Sprite2D? _flowGlowA;
    private Sprite2D? _flowGlowB;
    private Sprite2D? _flowSparkA;
    private Sprite2D? _flowSparkB;
    private float _streamTexW = 1f;
    private float _streamTexH = 1f;
    private float _streamScale = 1f;

    private Node2D? _ringPivot;
    private Sprite2D? _ringBody;
    private Sprite2D? _ringBloom;
    private Node2D? _rayRoot;
    private Sprite2D? _ringFlash;
    private Vector2 _ringCurrentLocal;

    private Sprite2D? _chestGlow;
    private Sprite2D? _drawPulse;

    private float _elapsed;
    private float _impactAt = -1f;
    private float _drawAt = -1f;
    private int _drawCount;
    private bool _impacted;
    private bool _freed;

    public static HaiYongShengXiVfx Create(Vector2 center, Vector2 feet)
    {
        Vector2 feetLocal = feet - center;
        return new HaiYongShengXiVfx
        {
            _center = center,
            _feetLocal = feetLocal,
            _handLocal = feetLocal + HandOffset,
            _ringLocal = feetLocal + RingOffset,
            _ringCurrentLocal = feetLocal + HandOffset,
            _coreLocal = feetLocal + CoreOffset,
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
        BuildFrontGroundGlow();
        BuildStream();
        BuildRing();
        BuildRingRays();
        BuildRingPulses();
        BuildRingFlash();
        BuildBubbles();
        BuildEnergyMotes();
        BuildChestGlow();
        BuildDrawComets();
        BuildSparkles();

        ApplyTimeline();
    }

    public override void _ExitTree()
    {
        _freed = true;
        FreeBackLayer();
    }

    /// <summary>
    /// The star-ring is fully charged: flash, pulse rings, ray surge, splash bubbles, burst
    /// sparkles, tide waves and the five 星环能级 motes start on this frame. Idempotent.
    /// </summary>
    public void Impact()
    {
        if (_impacted) return;
        _impacted = true;
        _impactAt = _elapsed;
    }

    /// <summary>
    /// The cards are about to be drawn: launches the tide-light comets from the ring back into
    /// the caster's hand. <paramref name="count"/> is the number of cards being drawn (2 or 3).
    /// Idempotent.
    /// </summary>
    public void StartDraw(int count)
    {
        if (_drawAt >= 0f || _freed) return;
        _drawAt = _elapsed;
        _drawCount = _drawComets.Count > 0 ? Mathf.Clamp(count, 1, _drawComets.Count) : 0;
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
        float fade = HaiYongShengXiArt.SmoothStep((t - FadeStartSeconds) / FadeSeconds);
        float masterAlpha = 1f - fade;

        Modulate = new Color(1f, 1f, 1f, masterAlpha);
        if (_backRoot != null && GodotObject.IsInstanceValid(_backRoot))
        {
            _backRoot.Modulate = new Color(1f, 1f, 1f, masterAlpha);
        }

        float sinceImpact = _impacted ? Mathf.Max(t - _impactAt, 0f) : -1f;
        float impactPulse = sinceImpact >= 0f ? Mathf.Exp(-sinceImpact * 5.0f) : 0f;
        float surge = sinceImpact >= 0f ? HaiYongShengXiArt.EaseOutCubic(HaiYongShengXiArt.Clamp01(sinceImpact / 0.22f)) : 0f;
        float settle = sinceImpact >= 0f ? HaiYongShengXiArt.SmoothStep((sinceImpact - 0.22f) / 0.52f) : 0f;

        ApplyBackLayer(t, impactPulse);
        ApplyWave(t, impactPulse, surge, settle);
        ApplyGroundGlow(t, impactPulse);
        ApplyRipples(t, fade, sinceImpact);
        ApplyStream(t, impactPulse, fade);
        ApplyRing(t, impactPulse, surge, sinceImpact);
        ApplyRingRays(t, sinceImpact, impactPulse, surge, settle);
        ApplyRingFlash(sinceImpact);
        ApplyRingPulses(sinceImpact);
        ApplyBubbles(t, sinceImpact, fade);
        ApplySparkles(t, sinceImpact, fade);
        ApplyEnergyMotes(t, sinceImpact);
        ApplyChestGlow(t, sinceImpact);
        ApplyDrawComets(t);
    }

    // ---------------------------------------------------------------------------------------
    // Back layer: deep-sea halo, crescent wave, ground glow and ground ripples.
    // ---------------------------------------------------------------------------------------

    private void BuildBackLayer()
    {
        var room = NCombatRoom.Instance;
        if (room == null) return;

        var root = new Node2D { Name = "HaiYongShengXiBackLayer" };
        room.BackCombatVfxContainer.AddChildSafely(root);
        root.GlobalPosition = _center;
        _backRoot = root;

        var glowTexture = HaiYongShengXiArt.Load(HaiYongShengXiArt.GlowPath);
        if (glowTexture != null)
        {
            float haloScale = 920f / glowTexture.GetWidth();
            _backHalo = new Sprite2D
            {
                Texture = glowTexture,
                Material = HaiYongShengXiArt.Additive(),
                Position = _feetLocal + new Vector2(0f, -128f),
                Scale = new Vector2(haloScale, haloScale * 0.82f),
                Modulate = new Color(0.28f, 0.56f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            root.AddChild(_backHalo);

            float groundScale = 820f / glowTexture.GetWidth();
            _backGroundGlow = new Sprite2D
            {
                Texture = glowTexture,
                Material = HaiYongShengXiArt.Additive(),
                Position = _feetLocal + new Vector2(0f, 14f),
                Scale = new Vector2(groundScale, groundScale * 0.34f),
                Modulate = new Color(0.34f, 0.82f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            root.AddChild(_backGroundGlow);
        }

        BuildWave(root);
        BuildRipples(root, _backRipples, front: false);
    }

    private void ApplyBackLayer(float t, float impactPulse)
    {
        float build = HaiYongShengXiArt.SmoothStep((t - 0.02f) / 0.34f);
        if (_backHalo != null)
        {
            float alpha = build * (0.20f + 0.13f * impactPulse);
            _backHalo.Modulate = new Color(0.28f, 0.56f, 1f, Mathf.Clamp(alpha, 0f, 1f));
        }

        if (_backGroundGlow != null)
        {
            float alpha = build * (0.25f + 0.13f * impactPulse);
            _backGroundGlow.Modulate = new Color(0.34f, 0.82f, 1f, Mathf.Clamp(alpha, 0f, 1f));
        }
    }

    private void FreeBackLayer()
    {
        if (_backRoot != null && GodotObject.IsInstanceValid(_backRoot))
        {
            _backRoot.QueueFreeSafely();
        }
        _backRoot = null;
        _backHalo = null;
        _backGroundGlow = null;
        _waveRoot = null;
        _waveBody = null;
        _waveBloom = null;
    }

    private void BuildWave(Node2D root)
    {
        var bodyTexture = HaiYongShengXiArt.Load(HaiYongShengXiArt.WavePath);
        var bloomTexture = HaiYongShengXiArt.Load(HaiYongShengXiArt.WaveBloomPath);
        if (bodyTexture == null && bloomTexture == null) return;

        var reference = bodyTexture ?? bloomTexture!;
        _waveBaseScale = WaveWidth / reference.GetWidth();
        _waveHalfHeight = reference.GetHeight() * _waveBaseScale * 0.5f;

        _waveRoot = new Node2D { Position = _feetLocal + new Vector2(-76f, 18f) };
        root.AddChild(_waveRoot);

        if (bloomTexture != null)
        {
            _waveBloom = new Sprite2D
            {
                Texture = bloomTexture,
                Material = HaiYongShengXiArt.Additive(),
                Position = Vector2.Zero,
                Scale = Vector2.One * _waveBaseScale,
                Modulate = new Color(0.36f, 0.70f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            _waveRoot.AddChild(_waveBloom);
        }

        if (bodyTexture != null)
        {
            _waveBody = new Sprite2D
            {
                Texture = bodyTexture,
                Material = HaiYongShengXiArt.Additive(),
                Position = Vector2.Zero,
                Scale = Vector2.One * _waveBaseScale,
                Modulate = new Color(0.78f, 0.94f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            _waveRoot.AddChild(_waveBody);
        }
    }

    private void ApplyWave(float t, float impactPulse, float surge, float settle)
    {
        if (_waveRoot == null) return;

        // Smooth (not ease-out) growth keeps the wave modest behind the caster until the impact.
        float grow = HaiYongShengXiArt.SmoothStep(HaiYongShengXiArt.Clamp01((t - 0.05f) / 0.50f));
        float appear = HaiYongShengXiArt.SmoothStep(HaiYongShengXiArt.Clamp01((t - 0.04f) / 0.34f));
        float scaleFactor = Mathf.Lerp(0.64f, 1f, grow) * (1f + 0.05f * surge);

        _waveRoot.Scale = Vector2.One * scaleFactor;
        // Anchor the base of the wave at the caster's feet so it swells upward instead of zooming
        // away from her. It sits to her left so the star-ring stays readable on the dark sky.
        _waveRoot.Position = _feetLocal + new Vector2(
            -76f,
            18f - _waveHalfHeight * scaleFactor - 8f * impactPulse - 4f * settle);
        _waveRoot.Rotation = Mathf.Sin(t * 1.3f) * 0.017f * grow;

        float hold = 1f - 0.10f * settle;
        if (_waveBody != null)
        {
            float alpha = appear * (0.46f + 0.24f * impactPulse) * hold;
            _waveBody.Modulate = new Color(0.78f, 0.94f, 1f, Mathf.Clamp(alpha, 0f, 1f));
        }

        if (_waveBloom != null)
        {
            float alpha = appear * (0.26f + 0.24f * impactPulse) * hold;
            _waveBloom.Modulate = new Color(0.36f, 0.70f, 1f, Mathf.Clamp(alpha, 0f, 1f));
        }
    }

    // ---------------------------------------------------------------------------------------
    // Ground glow and ripples.
    // ---------------------------------------------------------------------------------------

    private void BuildFrontGroundGlow()
    {
        var texture = HaiYongShengXiArt.Load(HaiYongShengXiArt.GlowPath);
        if (texture == null) return;

        float scale = 560f / texture.GetWidth();
        _frontGroundGlow = new Sprite2D
        {
            Texture = texture,
            Material = HaiYongShengXiArt.Additive(),
            Position = _feetLocal + new Vector2(0f, 14f),
            Scale = new Vector2(scale, scale * 0.30f),
            Modulate = new Color(0.56f, 0.90f, 1f, 0f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(_frontGroundGlow);
        BuildRipples(this, _frontArcs, front: true);
    }

    private void ApplyGroundGlow(float t, float impactPulse)
    {
        if (_frontGroundGlow == null) return;
        float build = HaiYongShengXiArt.SmoothStep((t - 0.04f) / 0.32f);
        float alpha = build * (0.13f + 0.10f * impactPulse);
        _frontGroundGlow.Modulate = new Color(0.56f, 0.90f, 1f, Mathf.Clamp(alpha, 0f, 1f));
        float baseScale = 560f / _frontGroundGlow.Texture!.GetWidth();
        float pulse = 1f + 0.07f * impactPulse;
        _frontGroundGlow.Scale = new Vector2(baseScale * pulse, baseScale * 0.30f * pulse);
    }

    private void BuildRipples(Node2D parent, List<Ripple> list, bool front)
    {
        if (!front)
        {
            // Tide ripples opening around the feet before the impact, then two larger waves and a
            // warm star-lit ripple bursting out at the impact frame.
            AddRipple(list, parent, new Color(0.66f, 0.90f, 1f), 4.6f, 0.50f, 0.02f, 0.56f, 0.16f, 0.88f, 10f, false, false);
            AddRipple(list, parent, new Color(0.52f, 0.86f, 1f), 4.0f, 0.42f, 0.12f, 0.58f, 0.18f, 1.02f, 10f, false, false);
            AddRipple(list, parent, new Color(0.78f, 0.95f, 1f), 4.4f, 0.46f, 0.22f, 0.56f, 0.22f, 1.14f, 10f, false, false);
            AddRipple(list, parent, new Color(0.50f, 0.84f, 1f), 3.8f, 0.38f, 0.32f, 0.58f, 0.28f, 1.24f, 10f, false, false);
            AddRipple(list, parent, new Color(0.72f, 0.94f, 1f), 4.2f, 0.44f, 0.40f, 0.58f, 0.34f, 1.34f, 10f, false, false);

            AddRipple(list, parent, new Color(0.68f, 0.94f, 1f), 6.4f, 0.66f, 0.00f, 0.56f, 0.55f, 1.40f, 10f, true, false);
            AddRipple(list, parent, new Color(1f, 0.95f, 0.80f), 4.4f, 0.48f, 0.02f, 0.52f, 0.45f, 1.30f, 10f, true, false);
            AddRipple(list, parent, new Color(0.50f, 0.84f, 1f), 5.0f, 0.52f, 0.07f, 0.58f, 0.72f, 1.62f, 10f, true, false);
        }
        else
        {
            // Foreground bottom arcs: the part of the ripple that passes in front of her feet, so
            // the water reads as wrapping around her without covering her body or health bar.
            AddRipple(list, parent, new Color(0.75f, 0.95f, 1f), 5.0f, 0.40f, 0.08f, 0.56f, 0.25f, 1.08f, 13f, false, true);
            AddRipple(list, parent, new Color(0.60f, 0.90f, 1f), 4.0f, 0.34f, 0.26f, 0.54f, 0.35f, 1.22f, 13f, false, true);
            AddRipple(list, parent, new Color(0.74f, 0.95f, 1f), 6.0f, 0.62f, 0.02f, 0.56f, 0.58f, 1.42f, 13f, true, true);
            AddRipple(list, parent, new Color(1f, 0.94f, 0.78f), 4.8f, 0.50f, 0.08f, 0.52f, 0.44f, 1.30f, 13f, true, true);
        }
    }

    private void AddRipple(
        List<Ripple> list,
        Node2D parent,
        Color tint,
        float width,
        float peakAlpha,
        float delay,
        float duration,
        float fromScale,
        float toScale,
        float offsetY,
        bool fromImpact,
        bool arc)
    {
        Vector2[] points;
        if (arc)
        {
            points = new Vector2[ArcSegments + 1];
            for (int i = 0; i <= ArcSegments; i++)
            {
                float angle = Mathf.Lerp(Mathf.Pi * 0.08f, Mathf.Pi * 0.92f, i / (float)ArcSegments);
                points[i] = new Vector2(Mathf.Cos(angle) * GroundRadiusX, Mathf.Sin(angle) * GroundRadiusY);
            }
        }
        else
        {
            points = new Vector2[RingSegments];
            for (int i = 0; i < RingSegments; i++)
            {
                float angle = Mathf.Tau * i / RingSegments;
                points[i] = new Vector2(Mathf.Cos(angle) * GroundRadiusX, Mathf.Sin(angle) * GroundRadiusY);
            }
        }

        var line = new Line2D
        {
            Points = points,
            Closed = !arc,
            Width = width,
            DefaultColor = tint,
            Material = HaiYongShengXiArt.Additive(),
            Position = _feetLocal + new Vector2(0f, offsetY),
            Scale = Vector2.One * fromScale,
            Modulate = new Color(tint.R, tint.G, tint.B, 0f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        parent.AddChild(line);

        list.Add(new Ripple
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

    private void ApplyRipples(float t, float fade, float sinceImpact)
    {
        ApplyRippleList(_backRipples, t, fade, sinceImpact);
        ApplyRippleList(_frontArcs, t, fade, sinceImpact);
    }

    private void ApplyRippleList(List<Ripple> list, float t, float fade, float sinceImpact)
    {
        foreach (var ripple in list)
        {
            float start = ripple.FromImpact ? (_impacted ? _impactAt + ripple.Delay : float.PositiveInfinity) : ripple.Delay;
            float u = (t - start) / ripple.Duration;
            if (float.IsInfinity(start) || u <= 0f || u >= 1f || fade >= 1f)
            {
                ripple.Line.Modulate = new Color(ripple.Tint.R, ripple.Tint.G, ripple.Tint.B, 0f);
                continue;
            }

            float eased = HaiYongShengXiArt.EaseOutCubic(u);
            ripple.Line.Scale = Vector2.One * Mathf.Lerp(ripple.FromScale, ripple.ToScale, eased);
            ripple.Line.Width = ripple.BaseWidth * Mathf.Lerp(1f, 0.38f, u);
            float alpha = HaiYongShengXiArt.SmoothStep(u / 0.10f)
                * (1f - HaiYongShengXiArt.SmoothStep((u - 0.30f) / 0.70f))
                * ripple.PeakAlpha;
            ripple.Line.Modulate = new Color(ripple.Tint.R, ripple.Tint.G, ripple.Tint.B, Mathf.Clamp(alpha, 0f, 1f));
        }
    }

    // ---------------------------------------------------------------------------------------
    // Water stream from the raised hand to the star-ring.
    // ---------------------------------------------------------------------------------------

    private void BuildStream()
    {
        var bodyTexture = HaiYongShengXiArt.Load(HaiYongShengXiArt.StreamPath);
        var bloomTexture = HaiYongShengXiArt.Load(HaiYongShengXiArt.StreamBloomPath);
        if (bodyTexture == null && bloomTexture == null) return;

        var reference = bodyTexture ?? bloomTexture!;
        _streamTexW = reference.GetWidth();
        _streamTexH = reference.GetHeight();

        Vector2 srcSpan = new((StreamEndU - StreamStartU) * _streamTexW, (StreamEndV - StreamStartV) * _streamTexH);
        Vector2 dstSpan = _ringLocal - _handLocal;
        _streamScale = dstSpan.Length() / srcSpan.Length();

        // Rotate the diagonal render around the hand so the stream starts exactly at the raised
        // hand and ends at the centre of the star-ring.
        _streamRoot = new Node2D
        {
            Position = _handLocal,
            Rotation = dstSpan.Angle() - srcSpan.Angle(),
        };
        AddChild(_streamRoot);

        Vector2 spritePos = -new Vector2(StreamStartU * _streamTexW, StreamStartV * _streamTexH) * _streamScale;

        if (bloomTexture != null)
        {
            _streamBloom = new Sprite2D
            {
                Texture = bloomTexture,
                Material = HaiYongShengXiArt.Additive(),
                Centered = false,
                Position = spritePos,
                Scale = Vector2.One * _streamScale,
                RegionEnabled = true,
                RegionRect = new Rect2(0f, 0f, 1f, _streamTexH),
                Modulate = new Color(0.52f, 0.82f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            _streamRoot.AddChild(_streamBloom);
        }

        if (bodyTexture != null)
        {
            _streamBody = new Sprite2D
            {
                Texture = bodyTexture,
                Material = HaiYongShengXiArt.Additive(),
                Centered = false,
                Position = spritePos,
                Scale = Vector2.One * _streamScale,
                RegionEnabled = true,
                RegionRect = new Rect2(0f, 0f, 1f, _streamTexH),
                Modulate = new Color(1f, 1f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            _streamRoot.AddChild(_streamBody);
        }

        var glowTexture = HaiYongShengXiArt.Load(HaiYongShengXiArt.GlowPath);
        var bubbleTexture = HaiYongShengXiArt.Load(HaiYongShengXiArt.BubblePath);
        var sparkTexture = HaiYongShengXiArt.Load(HaiYongShengXiArt.SparklePath);

        if (glowTexture != null)
        {
            _streamHeadGlow = MakeSprite(glowTexture, HaiYongShengXiArt.Additive(), visible: false, CanvasItem.TextureFilterEnum.Linear);
            _streamRoot.AddChild(_streamHeadGlow);
            _flowGlowA = MakeSprite(glowTexture, HaiYongShengXiArt.Additive(), visible: false, CanvasItem.TextureFilterEnum.Linear);
            _flowGlowB = MakeSprite(glowTexture, HaiYongShengXiArt.Additive(), visible: false, CanvasItem.TextureFilterEnum.Linear);
            _streamRoot.AddChild(_flowGlowA);
            _streamRoot.AddChild(_flowGlowB);
        }

        if (bubbleTexture != null)
        {
            _streamHeadDrop = MakeSprite(bubbleTexture, HaiYongShengXiArt.Additive(), visible: false, CanvasItem.TextureFilterEnum.LinearWithMipmaps);
            _streamRoot.AddChild(_streamHeadDrop);
        }

        if (sparkTexture != null)
        {
            _flowSparkA = MakeSprite(sparkTexture, HaiYongShengXiArt.Additive(), visible: false, CanvasItem.TextureFilterEnum.LinearWithMipmaps);
            _flowSparkB = MakeSprite(sparkTexture, HaiYongShengXiArt.Additive(), visible: false, CanvasItem.TextureFilterEnum.LinearWithMipmaps);
            _streamRoot.AddChild(_flowSparkA);
            _streamRoot.AddChild(_flowSparkB);
        }
    }

    private float StreamYAt(float xNorm)
    {
        if (xNorm <= StreamCurveX[0]) return StreamCurveY[0];
        for (int i = 1; i < StreamCurveX.Length; i++)
        {
            if (xNorm <= StreamCurveX[i])
            {
                float span = StreamCurveX[i] - StreamCurveX[i - 1];
                float u = span > 1e-5f ? (xNorm - StreamCurveX[i - 1]) / span : 0f;
                return Mathf.Lerp(StreamCurveY[i - 1], StreamCurveY[i], u);
            }
        }
        return StreamCurveY[^1];
    }

    private Vector2 StreamLocalAt(float xNorm)
    {
        float yNorm = StreamYAt(xNorm);
        return new Vector2(
            (xNorm - StreamStartU) * _streamTexW,
            (yNorm - StreamStartV) * _streamTexH) * _streamScale;
    }

    private void ApplyStream(float t, float impactPulse, float fade)
    {
        if (_streamRoot == null) return;

        float grow = HaiYongShengXiArt.SmoothStep((t - 0.04f) / 0.48f);
        float appear = HaiYongShengXiArt.SmoothStep(t / 0.08f);
        float dim = 1f - 0.26f * HaiYongShengXiArt.SmoothStep((t - 0.82f) / 0.42f);
        float shown = Mathf.Lerp(StreamStartU, 1f, grow);
        float regionWidth = Mathf.Max(1f, _streamTexW * shown);
        var region = new Rect2(0f, 0f, regionWidth, _streamTexH);

        if (_streamBody != null)
        {
            _streamBody.RegionRect = region;
            _streamBody.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(appear * (0.94f + 0.06f * impactPulse) * dim, 0f, 1f));
        }

        if (_streamBloom != null)
        {
            _streamBloom.RegionRect = region;
            _streamBloom.Modulate = new Color(0.52f, 0.82f, 1f, Mathf.Clamp(appear * (0.46f + 0.34f * impactPulse) * dim, 0f, 1f));
        }

        // Bright leading bead running along the stream while it grows from the hand to the ring.
        bool headVisible = grow > 0.01f && grow < 0.995f;
        if (headVisible)
        {
            float headX = Mathf.Lerp(StreamStartU, 0.985f, grow);
            Vector2 pos = StreamLocalAt(headX);
            float headAlpha = HaiYongShengXiArt.SmoothStep(grow / 0.06f)
                * (1f - HaiYongShengXiArt.SmoothStep((grow - 0.92f) / 0.08f));
            if (_streamHeadGlow != null)
            {
                _streamHeadGlow.Visible = true;
                _streamHeadGlow.Position = pos;
                _streamHeadGlow.Scale = Vector2.One * (76f / _streamHeadGlow.Texture!.GetWidth() * (0.85f + 0.22f * Mathf.Sin(t * 18f)));
                _streamHeadGlow.Modulate = new Color(0.72f, 0.94f, 1f, Mathf.Clamp(0.72f * headAlpha, 0f, 1f));
            }
            if (_streamHeadDrop != null)
            {
                _streamHeadDrop.Visible = true;
                _streamHeadDrop.Position = pos;
                _streamHeadDrop.Scale = Vector2.One * (32f / _streamHeadDrop.Texture!.GetWidth());
                _streamHeadDrop.Modulate = new Color(0.95f, 0.99f, 1f, Mathf.Clamp(headAlpha, 0f, 1f));
            }
        }
        else
        {
            if (_streamHeadGlow != null) _streamHeadGlow.Visible = false;
            if (_streamHeadDrop != null) _streamHeadDrop.Visible = false;
        }

        // Once the stream is complete, two soft pulses keep running from the hand into the ring.
        bool flowVisible = grow > 0.94f && t > 0.38f;
        if (flowVisible)
        {
            float phaseA = (t * 0.82f) % 1f;
            ApplyFlowPair(_flowGlowA, _flowSparkA, phaseA, t, dim);
            ApplyFlowPair(_flowGlowB, _flowSparkB, (phaseA + 0.5f) % 1f, t, dim);
        }
        else
        {
            HideFlowPair(_flowGlowA, _flowSparkA);
            HideFlowPair(_flowGlowB, _flowSparkB);
        }
    }

    private void ApplyFlowPair(Sprite2D? glow, Sprite2D? spark, float phase, float t, float dim)
    {
        if (glow == null || spark == null) return;

        float xNorm = Mathf.Lerp(StreamStartU, 0.96f, phase);
        Vector2 pos = StreamLocalAt(xNorm);
        float envelope = Mathf.Pow(Mathf.Sin(Mathf.Pi * phase), 0.7f);
        float alpha = envelope * dim * (0.70f + 0.18f * Mathf.Sin(t * 14f));

        glow.Visible = true;
        glow.Position = pos;
        glow.Scale = Vector2.One * (56f / glow.Texture!.GetWidth() * (0.8f + 0.3f * envelope));
        glow.Modulate = new Color(0.64f, 0.92f, 1f, Mathf.Clamp(alpha * 0.72f, 0f, 1f));

        spark.Visible = true;
        spark.Position = pos;
        spark.Rotation = phase * 2.4f;
        spark.Scale = Vector2.One * (22f / spark.Texture!.GetWidth() * (0.7f + 0.4f * envelope));
        spark.Modulate = new Color(0.96f, 0.99f, 1f, Mathf.Clamp(alpha, 0f, 1f));
    }

    private static void HideFlowPair(Sprite2D? glow, Sprite2D? spark)
    {
        if (glow != null) glow.Visible = false;
        if (spark != null) spark.Visible = false;
    }

    // ---------------------------------------------------------------------------------------
    // Star-ring sigil, rays, flash and pulses.
    // ---------------------------------------------------------------------------------------

    private void BuildRing()
    {
        _ringPivot = new Node2D { Position = _ringCurrentLocal };
        AddChild(_ringPivot);

        var bloomTexture = HaiYongShengXiArt.Load(HaiYongShengXiArt.RingBloomPath);
        if (bloomTexture != null)
        {
            _ringBloom = new Sprite2D
            {
                Texture = bloomTexture,
                Material = HaiYongShengXiArt.Additive(),
                Scale = Vector2.One * (RingWidth * 1.08f / bloomTexture.GetWidth()),
                Modulate = new Color(0.58f, 0.86f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            _ringPivot.AddChild(_ringBloom);
        }

        var bodyTexture = HaiYongShengXiArt.Load(HaiYongShengXiArt.RingPath);
        if (bodyTexture != null)
        {
            _ringBody = new Sprite2D
            {
                Texture = bodyTexture,
                Material = HaiYongShengXiArt.Additive(),
                Scale = Vector2.One * (RingWidth / bodyTexture.GetWidth()),
                Modulate = new Color(1f, 1f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            _ringPivot.AddChild(_ringBody);
        }
    }

    private void ApplyRing(float t, float impactPulse, float surge, float sinceImpact)
    {
        float rise = HaiYongShengXiArt.EaseOutCubic(HaiYongShengXiArt.Clamp01((t - 0.10f) / 0.42f));
        float appear = HaiYongShengXiArt.SmoothStep(HaiYongShengXiArt.Clamp01((t - 0.10f) / 0.16f));
        float bob = Mathf.Sin(t * 2.9f) * 4f * rise;
        Vector2 pos = _handLocal.Lerp(_ringLocal, rise)
            + new Vector2(0f, -8f * Mathf.Sin(rise * Mathf.Pi) + bob);
        _ringCurrentLocal = pos;

        float breathe = 1f + 0.04f * Mathf.Sin(t * 3.8f) * rise;
        float ringScale = Mathf.Lerp(0.16f, 1f, rise) * breathe * (1f + 0.18f * impactPulse + 0.04f * surge);

        if (_ringPivot != null)
        {
            _ringPivot.Position = pos;
            _ringPivot.Rotation = Mathf.Lerp(-1.5f, 0f, rise) + t * 0.34f;
        }

        if (_ringBody != null)
        {
            _ringBody.Scale = Vector2.One * (RingWidth / _ringBody.Texture!.GetWidth() * ringScale);
            _ringBody.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(appear * (0.94f + 0.06f * impactPulse), 0f, 1f));
        }

        if (_ringBloom != null)
        {
            _ringBloom.Scale = Vector2.One * (RingWidth * 1.08f / _ringBloom.Texture!.GetWidth() * ringScale);
            float alpha = appear * (0.40f + 0.38f * impactPulse);
            _ringBloom.Modulate = new Color(0.58f, 0.86f, 1f, Mathf.Clamp(alpha, 0f, 1f));
        }
    }

    private void BuildRingRays()
    {
        var texture = HaiYongShengXiArt.Load(HaiYongShengXiArt.RayPath);
        if (texture == null) return;

        _rayRoot = new Node2D { Position = _ringCurrentLocal };
        AddChild(_rayRoot);

        // Fourteen rays fanned all around the sigil; a few warm star-gold ones echo the star
        // emblem while the rest stay in the card art's cyan / pale blue palette.
        for (int i = 0; i < 14; i++)
        {
            float angleDeg = -90f + i * (360f / 14f) + (HaiYongShengXiArt.Hash(i, 1.7f) - 0.5f) * 8f;
            bool gold = i % 4 == 1;
            bool pale = i % 4 == 3;
            Color tint = gold
                ? new Color(1f, 0.92f, 0.68f)
                : pale
                    ? new Color(0.84f, 0.96f, 1f)
                    : new Color(0.52f, 0.88f, 1f);
            var beam = new Sprite2D
            {
                Texture = texture,
                Material = HaiYongShengXiArt.Additive(),
                Centered = false,
                Position = Vector2.Zero,
                Rotation = Mathf.DegToRad(angleDeg),
                Scale = new Vector2(0.001f, 0.001f),
                Modulate = new Color(tint.R, tint.G, tint.B, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            _rayRoot.AddChild(beam);

            _rays.Add(new Ray
            {
                Beam = beam,
                Length = 190f + 110f * HaiYongShengXiArt.Hash(i, 2.9f) + (i % 2 == 0 ? 24f : 0f),
                Width = 38f + 18f * HaiYongShengXiArt.Hash(i, 3.6f),
                PeakAlpha = gold ? 0.52f : 0.62f,
                Delay = 0.16f + 0.10f * HaiYongShengXiArt.Hash(i, 4.8f),
                Tint = tint,
            });
        }
    }

    private void ApplyRingRays(float t, float sinceImpact, float impactPulse, float surge, float settle)
    {
        if (_rayRoot == null) return;

        _rayRoot.Position = _ringCurrentLocal;
        _rayRoot.Rotation = t * 0.08f;

        float surgeEnv = sinceImpact >= 0f
            ? HaiYongShengXiArt.SmoothStep(sinceImpact / 0.08f) * (1f - HaiYongShengXiArt.SmoothStep((sinceImpact - 0.14f) / 0.40f))
            : 0f;

        foreach (var ray in _rays)
        {
            float grow = HaiYongShengXiArt.EaseOutCubic(HaiYongShengXiArt.Clamp01((t - ray.Delay) / 0.32f));
            if (grow <= 0f)
            {
                ray.Beam.Modulate = new Color(ray.Tint.R, ray.Tint.G, ray.Tint.B, 0f);
                continue;
            }

            var texture = ray.Beam.Texture!;
            float length = ray.Length / texture.GetWidth()
                * grow * (1f + 0.30f * surgeEnv) * (1f - 0.18f * settle);
            float width = ray.Width / texture.GetHeight()
                * (0.84f + 0.22f * impactPulse + 0.18f * surgeEnv);
            float alpha = grow * ray.PeakAlpha
                * (0.22f + 0.78f * surgeEnv)
                * (1f - 0.30f * settle)
                * (0.82f + 0.18f * impactPulse);

            ray.Beam.Scale = new Vector2(Mathf.Max(length, 0.001f), Mathf.Max(width, 0.001f));
            ray.Beam.Modulate = new Color(ray.Tint.R, ray.Tint.G, ray.Tint.B, Mathf.Clamp(alpha, 0f, 1f));
        }
    }

    private void BuildRingFlash()
    {
        var texture = HaiYongShengXiArt.Load(HaiYongShengXiArt.AuraPath);
        if (texture == null) return;

        _ringFlash = new Sprite2D
        {
            Texture = texture,
            Material = HaiYongShengXiArt.Additive(),
            Scale = Vector2.One * (RingFlashSize / texture.GetWidth() * 0.45f),
            Modulate = new Color(0.84f, 0.96f, 1f, 0f),
            Visible = false,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(_ringFlash);
    }

    private void ApplyRingFlash(float sinceImpact)
    {
        if (_ringFlash == null) return;

        if (!_impacted || sinceImpact < 0f || sinceImpact > 0.38f)
        {
            _ringFlash.Visible = false;
            _ringFlash.Modulate = new Color(0.84f, 0.96f, 1f, 0f);
            return;
        }

        float u = HaiYongShengXiArt.Clamp01(sinceImpact / 0.38f);
        float alpha = HaiYongShengXiArt.SmoothStep(u / 0.08f) * (1f - HaiYongShengXiArt.SmoothStep((u - 0.16f) / 0.84f));
        float scale = RingFlashSize / _ringFlash.Texture!.GetWidth() * Mathf.Lerp(0.45f, 1.14f, HaiYongShengXiArt.EaseOutCubic(u));
        _ringFlash.Visible = true;
        _ringFlash.Position = _ringCurrentLocal;
        _ringFlash.Scale = Vector2.One * scale;
        _ringFlash.Rotation = u * 0.42f;
        _ringFlash.Modulate = new Color(0.84f, 0.96f, 1f, Mathf.Clamp(alpha * 0.82f, 0f, 1f));
    }

    private void BuildRingPulses()
    {
        AddRingPulse(new Color(0.68f, 0.94f, 1f), 6.0f, 0.68f, 0.00f, 0.40f, 0.56f, 1.52f);
        AddRingPulse(new Color(1f, 0.94f, 0.78f), 4.6f, 0.54f, 0.05f, 0.46f, 0.46f, 1.74f);
    }

    private void AddRingPulse(Color tint, float width, float peakAlpha, float delay, float duration, float fromScale, float toScale)
    {
        var points = new Vector2[48];
        for (int i = 0; i < points.Length; i++)
        {
            float angle = Mathf.Tau * i / points.Length;
            points[i] = new Vector2(Mathf.Cos(angle) * 146f, Mathf.Sin(angle) * 146f);
        }

        var line = new Line2D
        {
            Points = points,
            Closed = true,
            Width = width,
            DefaultColor = tint,
            Material = HaiYongShengXiArt.Additive(),
            Position = _ringCurrentLocal,
            Scale = Vector2.One * fromScale,
            Modulate = new Color(tint.R, tint.G, tint.B, 0f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        AddChild(line);
        _ringPulses.Add(new RingPulse
        {
            Line = line,
            BaseWidth = width,
            Delay = delay,
            Duration = duration,
            FromScale = fromScale,
            ToScale = toScale,
            PeakAlpha = peakAlpha,
            Tint = tint,
        });
    }

    private void ApplyRingPulses(float sinceImpact)
    {
        foreach (var pulse in _ringPulses)
        {
            float u = _impacted && sinceImpact >= 0f ? (sinceImpact - pulse.Delay) / pulse.Duration : -1f;
            if (!_impacted || u <= 0f || u >= 1f)
            {
                pulse.Line.Modulate = new Color(pulse.Tint.R, pulse.Tint.G, pulse.Tint.B, 0f);
                continue;
            }

            float eased = HaiYongShengXiArt.EaseOutCubic(u);
            pulse.Line.Position = _ringCurrentLocal;
            pulse.Line.Scale = Vector2.One * Mathf.Lerp(pulse.FromScale, pulse.ToScale, eased);
            pulse.Line.Width = pulse.BaseWidth * Mathf.Lerp(1f, 0.30f, u);
            float alpha = HaiYongShengXiArt.SmoothStep(u / 0.09f)
                * (1f - HaiYongShengXiArt.SmoothStep((u - 0.22f) / 0.78f))
                * pulse.PeakAlpha;
            pulse.Line.Modulate = new Color(pulse.Tint.R, pulse.Tint.G, pulse.Tint.B, Mathf.Clamp(alpha, 0f, 1f));
        }
    }

    // ---------------------------------------------------------------------------------------
    // Rising water bubbles and impact splash.
    // ---------------------------------------------------------------------------------------

    private void BuildBubbles()
    {
        var texture = HaiYongShengXiArt.Load(HaiYongShengXiArt.BubblePath);
        if (texture == null) return;

        // 20 bubbles rising out of the tide around the caster's feet.
        for (int i = 0; i < 20; i++)
        {
            float x = (HaiYongShengXiArt.Hash(i, 11.2f) - 0.5f) * 620f;
            float y = 6f + HaiYongShengXiArt.Hash(i, 12.7f) * 26f;
            Color tint = i % 6 == 4
                ? new Color(1f, 0.92f, 0.72f)
                : i % 3 == 0
                    ? new Color(0.90f, 0.98f, 1f)
                    : i % 3 == 1
                        ? new Color(0.72f, 0.94f, 1f)
                        : new Color(0.52f, 0.82f, 1f);
            _bubbles.Add(new Bubble
            {
                Sprite = MakeBubbleSprite(texture, tint),
                Origin = _feetLocal + new Vector2(x, y),
                Drift = new Vector2((HaiYongShengXiArt.Hash(i, 13.9f) - 0.5f) * 95f, 0f),
                Rise = 95f + 110f * HaiYongShengXiArt.Hash(i, 14.6f),
                Delay = 0.08f + 0.58f * HaiYongShengXiArt.Hash(i, 15.3f),
                Duration = 0.62f + 0.38f * HaiYongShengXiArt.Hash(i, 16.8f),
                Size = 11f + 19f * HaiYongShengXiArt.Hash(i, 17.2f),
                Phase = HaiYongShengXiArt.Hash(i, 18.5f) * Mathf.Tau,
                Sway = 8f + 14f * HaiYongShengXiArt.Hash(i, 19.4f),
                Tint = tint,
            });
        }

        // 4 bubbles drifting up beside the stream near the raised hand.
        for (int i = 0; i < 4; i++)
        {
            float angle = HaiYongShengXiArt.Hash(i, 21.1f) * Mathf.Tau;
            Vector2 origin = _handLocal + new Vector2(
                Mathf.Cos(angle) * 34f + 8f,
                Mathf.Sin(angle) * 22f - 6f);
            Color tint = i % 2 == 0 ? new Color(0.80f, 0.96f, 1f) : new Color(0.56f, 0.88f, 1f);
            _bubbles.Add(new Bubble
            {
                Sprite = MakeBubbleSprite(texture, tint),
                Origin = origin,
                Drift = new Vector2((HaiYongShengXiArt.Hash(i, 22.6f) - 0.5f) * 40f, 0f),
                Rise = 95f + 55f * HaiYongShengXiArt.Hash(i, 23.4f),
                Delay = 0.14f + 0.24f * HaiYongShengXiArt.Hash(i, 24.1f),
                Duration = 0.58f + 0.16f * HaiYongShengXiArt.Hash(i, 25.5f),
                Size = 10f + 7f * HaiYongShengXiArt.Hash(i, 26.3f),
                Phase = HaiYongShengXiArt.Hash(i, 27.2f) * Mathf.Tau,
                Sway = 6f + 7f * HaiYongShengXiArt.Hash(i, 28.1f),
                Tint = tint,
            });
        }

        // 14 droplets thrown radially out of the star-ring on the impact frame.
        for (int i = 0; i < 14; i++)
        {
            float angle = Mathf.Tau * i / 14f + (HaiYongShengXiArt.Hash(i, 31.3f) - 0.5f) * 0.34f;
            Color tint = i % 4 == 1
                ? new Color(1f, 0.92f, 0.74f)
                : i % 3 == 0
                    ? new Color(0.92f, 0.99f, 1f)
                    : new Color(0.64f, 0.92f, 1f);
            _bubbles.Add(new Bubble
            {
                Sprite = MakeBubbleSprite(texture, tint),
                Origin = _ringLocal,
                Delay = HaiYongShengXiArt.Hash(i, 32.8f) * 0.05f,
                Duration = 0.42f + 0.14f * HaiYongShengXiArt.Hash(i, 33.5f),
                Size = 10f + 15f * HaiYongShengXiArt.Hash(i, 34.7f),
                Phase = HaiYongShengXiArt.Hash(i, 35.1f) * Mathf.Tau,
                Tint = tint,
                Burst = true,
                BurstDir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)),
                BurstFrom = 18f,
                BurstTravel = 70f + 102f * HaiYongShengXiArt.Hash(i, 36.4f),
            });
        }
    }

    private Sprite2D MakeBubbleSprite(Texture2D texture, Color tint)
    {
        var sprite = new Sprite2D
        {
            Texture = texture,
            Material = HaiYongShengXiArt.Additive(),
            Visible = false,
            Modulate = new Color(tint.R, tint.G, tint.B, 0f),
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        };
        AddChild(sprite);
        return sprite;
    }

    private void ApplyBubbles(float t, float sinceImpact, float fade)
    {
        foreach (var bubble in _bubbles)
        {
            if (bubble.Burst)
            {
                if (!_impacted || sinceImpact < bubble.Delay)
                {
                    bubble.Sprite.Visible = false;
                    continue;
                }

                float u = (sinceImpact - bubble.Delay) / bubble.Duration;
                if (u >= 1f)
                {
                    bubble.Sprite.Visible = false;
                    continue;
                }

                float travel = bubble.BurstFrom + bubble.BurstTravel * HaiYongShengXiArt.EaseOutCubic(u);
                float alpha = HaiYongShengXiArt.SmoothStep(u / 0.08f) * (1f - HaiYongShengXiArt.SmoothStep((u - 0.25f) / 0.75f));
                float scale = bubble.Size / bubble.Sprite.Texture!.GetWidth() * Mathf.Lerp(0.50f, 1.05f, HaiYongShengXiArt.SmoothStep(u / 0.16f));
                bubble.Sprite.Visible = true;
                bubble.Sprite.Position = _ringCurrentLocal + bubble.BurstDir * travel;
                bubble.Sprite.Scale = Vector2.One * scale;
                bubble.Sprite.Modulate = new Color(bubble.Tint.R, bubble.Tint.G, bubble.Tint.B, Mathf.Clamp(alpha, 0f, 1f));
            }
            else
            {
                float u = (t - bubble.Delay) / bubble.Duration;
                if (u <= 0f || u >= 1f || fade >= 1f)
                {
                    bubble.Sprite.Visible = false;
                    continue;
                }

                float eased = HaiYongShengXiArt.EaseOutQuad(u);
                Vector2 pos = bubble.Origin + new Vector2(
                    bubble.Drift.X * eased + Mathf.Sin(u * Mathf.Pi * 2.6f + bubble.Phase) * bubble.Sway * u,
                    -bubble.Rise * eased);
                float alpha = HaiYongShengXiArt.SmoothStep(u / 0.12f) * (1f - HaiYongShengXiArt.SmoothStep((u - 0.60f) / 0.40f));
                float scale = bubble.Size / bubble.Sprite.Texture!.GetWidth() * Mathf.Lerp(0.50f, 1f, HaiYongShengXiArt.SmoothStep(u / 0.25f));
                bubble.Sprite.Visible = true;
                bubble.Sprite.Position = pos;
                bubble.Sprite.Scale = Vector2.One * scale;
                bubble.Sprite.Modulate = new Color(bubble.Tint.R, bubble.Tint.G, bubble.Tint.B, Mathf.Clamp(alpha * 0.92f, 0f, 1f));
            }
        }
    }

    // ---------------------------------------------------------------------------------------
    // Ambient and burst star sparkles.
    // ---------------------------------------------------------------------------------------

    private void BuildSparkles()
    {
        var texture = HaiYongShengXiArt.Load(HaiYongShengXiArt.SparklePath);
        if (texture == null) return;

        // Ambient twinkles hovering around the ring, the stream and the tide pool.
        for (int i = 0; i < 18; i++)
        {
            Vector2 origin;
            if (i < 9)
            {
                float angle = HaiYongShengXiArt.Hash(i, 41.2f) * Mathf.Tau;
                float radius = 70f + 90f * HaiYongShengXiArt.Hash(i, 42.7f);
                origin = _ringLocal + new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius * 0.86f);
            }
            else if (i < 13)
            {
                float k = (i - 9) / 3f;
                origin = _handLocal.Lerp(_ringLocal, 0.25f + 0.55f * k)
                    + new Vector2((HaiYongShengXiArt.Hash(i, 43.1f) - 0.5f) * 70f, (HaiYongShengXiArt.Hash(i, 44.6f) - 0.5f) * 50f);
            }
            else
            {
                float x = (HaiYongShengXiArt.Hash(i, 45.3f) - 0.5f) * 620f;
                float y = -90f + HaiYongShengXiArt.Hash(i, 46.8f) * 96f;
                origin = _feetLocal + new Vector2(x, y);
            }

            bool gold = i % 5 == 2;
            Color tint = gold
                ? new Color(1f, 0.92f, 0.68f)
                : i % 3 == 0
                    ? new Color(0.88f, 0.97f, 1f)
                    : new Color(0.68f, 0.92f, 1f);
            _sparkles.Add(new Sparkle
            {
                Sprite = MakeSparkleSprite(texture),
                Origin = origin,
                Drift = new Vector2((HaiYongShengXiArt.Hash(i, 47.4f) - 0.5f) * 18f, -10f - 16f * HaiYongShengXiArt.Hash(i, 48.9f)),
                Delay = 0.10f + 0.44f * HaiYongShengXiArt.Hash(i, 49.3f),
                Size = 13f + 14f * HaiYongShengXiArt.Hash(i, 50.7f),
                Phase = HaiYongShengXiArt.Hash(i, 51.1f) * Mathf.Tau,
                Speed = 2.0f + 1.8f * HaiYongShengXiArt.Hash(i, 52.8f),
                Spin = (HaiYongShengXiArt.Hash(i, 53.5f) - 0.5f) * 0.8f,
                Tint = tint,
                Twinkle = true,
            });
        }

        // Burst sparkles thrown out of the ring on the impact frame.
        for (int i = 0; i < 16; i++)
        {
            float angle = Mathf.Tau * i / 16f + (HaiYongShengXiArt.Hash(i, 55.2f) - 0.5f) * 0.28f;
            Color tint = i % 5 == 1
                ? new Color(1f, 0.92f, 0.68f)
                : i % 3 == 0
                    ? new Color(0.94f, 0.99f, 1f)
                    : new Color(0.68f, 0.93f, 1f);
            _sparkles.Add(new Sparkle
            {
                Sprite = MakeSparkleSprite(texture),
                Origin = _ringLocal,
                Delay = HaiYongShengXiArt.Hash(i, 56.6f) * 0.04f,
                Duration = 0.38f + 0.12f * HaiYongShengXiArt.Hash(i, 57.9f),
                Size = 17f + 17f * HaiYongShengXiArt.Hash(i, 58.3f),
                Phase = HaiYongShengXiArt.Hash(i, 59.7f) * Mathf.Tau,
                Spin = (HaiYongShengXiArt.Hash(i, 60.4f) - 0.5f) * 1.8f,
                Tint = tint,
                Burst = true,
                BurstDir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)),
                BurstFrom = 20f,
                BurstTravel = 72f + 100f * HaiYongShengXiArt.Hash(i, 61.2f),
            });
        }
    }

    private Sprite2D MakeSparkleSprite(Texture2D texture)
    {
        var sprite = new Sprite2D
        {
            Texture = texture,
            Material = HaiYongShengXiArt.Additive(),
            Visible = false,
            Modulate = new Color(1f, 1f, 1f, 0f),
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        };
        AddChild(sprite);
        return sprite;
    }

    private void ApplySparkles(float t, float sinceImpact, float fade)
    {
        foreach (var sparkle in _sparkles)
        {
            if (sparkle.Burst)
            {
                if (!_impacted || sinceImpact < sparkle.Delay)
                {
                    sparkle.Sprite.Visible = false;
                    continue;
                }

                float u = (sinceImpact - sparkle.Delay) / sparkle.Duration;
                if (u >= 1f)
                {
                    sparkle.Sprite.Visible = false;
                    continue;
                }

                float travel = sparkle.BurstFrom + sparkle.BurstTravel * HaiYongShengXiArt.EaseOutCubic(u);
                float alpha = HaiYongShengXiArt.SmoothStep(u / 0.08f) * (1f - HaiYongShengXiArt.SmoothStep((u - 0.22f) / 0.78f));
                float scale = sparkle.Size / sparkle.Sprite.Texture!.GetWidth() * Mathf.Lerp(0.55f, 1.08f, HaiYongShengXiArt.SmoothStep(u / 0.22f));
                sparkle.Sprite.Visible = true;
                sparkle.Sprite.Position = _ringCurrentLocal + sparkle.BurstDir * travel;
                sparkle.Sprite.Rotation = sparkle.Phase + sparkle.Spin * u;
                sparkle.Sprite.Scale = Vector2.One * scale;
                sparkle.Sprite.Modulate = new Color(sparkle.Tint.R, sparkle.Tint.G, sparkle.Tint.B, Mathf.Clamp(alpha, 0f, 1f));
            }
            else
            {
                float appear = HaiYongShengXiArt.SmoothStep((t - sparkle.Delay) / 0.28f);
                if (appear <= 0f || fade >= 1f)
                {
                    sparkle.Sprite.Visible = false;
                    continue;
                }

                float travel = Mathf.Min(t - sparkle.Delay, 1.6f);
                float twinkle = 0.35f + 0.65f * (0.5f + 0.5f * Mathf.Sin(t * sparkle.Speed + sparkle.Phase));
                float alpha = appear * twinkle * 0.90f;
                float scale = sparkle.Size / sparkle.Sprite.Texture!.GetWidth() * (0.80f + 0.22f * twinkle);
                sparkle.Sprite.Visible = true;
                sparkle.Sprite.Position = sparkle.Origin + sparkle.Drift * (travel / 1.6f)
                    + new Vector2(Mathf.Sin(t * 0.9f + sparkle.Phase) * 5f, 0f);
                sparkle.Sprite.Rotation = sparkle.Phase + t * sparkle.Spin;
                sparkle.Sprite.Scale = Vector2.One * scale;
                sparkle.Sprite.Modulate = new Color(sparkle.Tint.R, sparkle.Tint.G, sparkle.Tint.B, Mathf.Clamp(alpha, 0f, 1f));
            }
        }
    }

    // ---------------------------------------------------------------------------------------
    // 星环能级 star motes spiralling into the caster on impact.
    // ---------------------------------------------------------------------------------------

    private void BuildEnergyMotes()
    {
        var glowTexture = HaiYongShengXiArt.Load(HaiYongShengXiArt.GlowPath);
        var sparkTexture = HaiYongShengXiArt.Load(HaiYongShengXiArt.SparklePath);
        if (glowTexture == null || sparkTexture == null) return;

        for (int i = 0; i < 5; i++)
        {
            bool fromRing = i < 3;
            Vector2 origin;
            if (fromRing)
            {
                float angle = -2.5f + i * 0.72f + HaiYongShengXiArt.Hash(i, 71.3f) * 0.28f;
                origin = _ringLocal + new Vector2(Mathf.Cos(angle) * 36f, Mathf.Sin(angle) * 36f);
            }
            else
            {
                float x = (-1f + 2f * HaiYongShengXiArt.Hash(i, 72.6f)) * 150f;
                origin = _feetLocal + new Vector2(x, -22f - 24f * HaiYongShengXiArt.Hash(i, 73.4f));
            }

            Vector2 mid = (origin + _coreLocal) * 0.5f;
            Vector2 side = new Vector2(-(origin - _coreLocal).Y, (origin - _coreLocal).X).Normalized();
            Vector2 control = mid + side * (fromRing ? -64f : 44f) + new Vector2(0f, -36f);

            Color tint = i == 0
                ? new Color(1f, 0.90f, 0.64f)
                : i % 2 == 0
                    ? new Color(0.76f, 0.95f, 1f)
                    : new Color(0.52f, 0.88f, 1f);

            var mote = new Mote
            {
                Origin = origin,
                Control = control,
                Delay = 0.02f + i * 0.03f,
                Duration = 0.52f + 0.05f * (i % 2),
                StartAngle = HaiYongShengXiArt.Hash(i, 74.8f) * Mathf.Tau,
                OrbitRadius = 18f + 7f * (i % 3),
                Size = 64f + 10f * (i % 2),
                CoreSize = 25f + 5f * (i % 3),
                Tint = tint,
            };

            mote.Glow = MakeSprite(glowTexture, HaiYongShengXiArt.Additive(), visible: false, CanvasItem.TextureFilterEnum.Linear);
            AddChild(mote.Glow);
            mote.Core = MakeSprite(sparkTexture, HaiYongShengXiArt.Additive(), visible: false, CanvasItem.TextureFilterEnum.LinearWithMipmaps);
            AddChild(mote.Core);
            _energyMotes.Add(mote);
        }
    }

    private void ApplyEnergyMotes(float t, float sinceImpact)
    {
        foreach (var mote in _energyMotes)
        {
            if (!_impacted || sinceImpact < mote.Delay)
            {
                mote.Glow.Visible = false;
                mote.Core.Visible = false;
                continue;
            }

            float u = (sinceImpact - mote.Delay) / mote.Duration;
            if (u >= 1f)
            {
                mote.Glow.Visible = false;
                mote.Core.Visible = false;
                continue;
            }

            float eased = HaiYongShengXiArt.EaseInOutCubic(u);
            Vector2 pos = HaiYongShengXiArt.Bezier2(mote.Origin, mote.Control, _coreLocal, eased);
            float spiral = (1f - u) * mote.OrbitRadius;
            float angle = mote.StartAngle + u * Mathf.Tau * 1.4f;
            pos += new Vector2(Mathf.Cos(angle) * spiral, Mathf.Sin(angle) * spiral * 0.7f);

            float alpha = HaiYongShengXiArt.SmoothStep(u / 0.10f) * (1f - HaiYongShengXiArt.SmoothStep((u - 0.72f) / 0.28f));
            float pop = Mathf.Lerp(0.55f, 1f, HaiYongShengXiArt.SmoothStep(u / 0.16f));
            float twinkle = 0.82f + 0.18f * Mathf.Sin(t * 19f + mote.StartAngle * 2.7f);

            mote.Glow.Visible = true;
            mote.Glow.Position = pos;
            mote.Glow.Scale = Vector2.One * (mote.Size / mote.Glow.Texture!.GetWidth() * pop * twinkle);
            mote.Glow.Modulate = new Color(mote.Tint.R, mote.Tint.G, mote.Tint.B, Mathf.Clamp(alpha * 0.82f, 0f, 1f));

            mote.Core.Visible = true;
            mote.Core.Position = pos;
            mote.Core.Rotation = mote.StartAngle + u * 2.8f;
            mote.Core.Scale = Vector2.One * (mote.CoreSize / mote.Core.Texture!.GetWidth() * pop);
            mote.Core.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(alpha, 0f, 1f));
        }
    }

    private void BuildChestGlow()
    {
        var texture = HaiYongShengXiArt.Load(HaiYongShengXiArt.GlowPath);
        if (texture == null) return;

        float scale = 240f / texture.GetWidth();
        _chestGlow = new Sprite2D
        {
            Texture = texture,
            Material = HaiYongShengXiArt.Additive(),
            Position = _coreLocal,
            Scale = Vector2.One * (scale * 0.6f),
            Modulate = new Color(0.66f, 0.92f, 1f, 0f),
            Visible = false,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(_chestGlow);
    }

    private void ApplyChestGlow(float t, float sinceImpact)
    {
        if (_chestGlow == null) return;
        if (!_impacted || sinceImpact < 0.30f || sinceImpact > 0.96f)
        {
            _chestGlow.Visible = false;
            _chestGlow.Modulate = new Color(0.66f, 0.92f, 1f, 0f);
            return;
        }

        float u = HaiYongShengXiArt.Clamp01((sinceImpact - 0.30f) / 0.66f);
        float alpha = HaiYongShengXiArt.SmoothStep(u / 0.30f) * (1f - HaiYongShengXiArt.SmoothStep((u - 0.45f) / 0.55f));
        float scale = 240f / _chestGlow.Texture!.GetWidth() * Mathf.Lerp(0.62f, 1.08f, HaiYongShengXiArt.EaseOutCubic(u));
        _chestGlow.Visible = true;
        _chestGlow.Scale = Vector2.One * scale;
        _chestGlow.Modulate = new Color(0.66f, 0.92f, 1f, Mathf.Clamp(alpha * 0.42f, 0f, 1f));
    }

    // ---------------------------------------------------------------------------------------
    // Draw-card tide-light comets: ring -> caster's hand.
    // ---------------------------------------------------------------------------------------

    private void BuildDrawComets()
    {
        var glowTexture = HaiYongShengXiArt.Load(HaiYongShengXiArt.GlowPath);
        var bubbleTexture = HaiYongShengXiArt.Load(HaiYongShengXiArt.BubblePath);
        var sparkTexture = HaiYongShengXiArt.Load(HaiYongShengXiArt.SparklePath);
        if (glowTexture == null || bubbleTexture == null || sparkTexture == null) return;

        Color[] tints =
        [
            new Color(0.76f, 0.96f, 1f),
            new Color(1f, 0.94f, 0.72f),
            new Color(0.78f, 1f, 0.88f),
        ];
        Vector2[] targets =
        [
            _handLocal + new Vector2(-8f, 10f),
            _handLocal + new Vector2(-58f, 22f),
            _handLocal + new Vector2(-30f, -14f),
        ];

        for (int i = 0; i < 3; i++)
        {
            // A wide arc up away from the stream and over the caster's head, then down into her
            // hand, so the returning tide-lights read as their own gesture.
            var comet = new DrawComet
            {
                P0 = _ringLocal + new Vector2(-20f, 10f + 6f * i),
                P1 = _ringLocal + new Vector2(-34f - 10f * i, -104f - 8f * i),
                P2 = _handLocal + new Vector2(-150f + 42f * i, -150f + 16f * i),
                P3 = targets[i],
                Delay = i * 0.07f,
                Duration = 0.50f,
                Size = 82f - 6f * i,
                Phase = HaiYongShengXiArt.Hash(i, 81.4f) * Mathf.Tau,
                Tint = tints[i],
            };

            comet.TrailGlow = MakeSprite(glowTexture, HaiYongShengXiArt.Additive(), visible: false, CanvasItem.TextureFilterEnum.Linear);
            AddChild(comet.TrailGlow);
            comet.TrailSpark = MakeSprite(sparkTexture, HaiYongShengXiArt.Additive(), visible: false, CanvasItem.TextureFilterEnum.LinearWithMipmaps);
            AddChild(comet.TrailSpark);
            comet.Glow = MakeSprite(glowTexture, HaiYongShengXiArt.Additive(), visible: false, CanvasItem.TextureFilterEnum.Linear);
            AddChild(comet.Glow);
            comet.Core = MakeSprite(bubbleTexture, HaiYongShengXiArt.Additive(), visible: false, CanvasItem.TextureFilterEnum.LinearWithMipmaps);
            AddChild(comet.Core);
            comet.Spark = MakeSprite(sparkTexture, HaiYongShengXiArt.Additive(), visible: false, CanvasItem.TextureFilterEnum.LinearWithMipmaps);
            AddChild(comet.Spark);
            _drawComets.Add(comet);
        }

        var glow = HaiYongShengXiArt.Load(HaiYongShengXiArt.GlowPath);
        if (glow != null)
        {
            _drawPulse = new Sprite2D
            {
                Texture = glow,
                Material = HaiYongShengXiArt.Additive(),
                Position = _handLocal + new Vector2(0f, 10f),
                Scale = Vector2.One * (190f / glow.GetWidth() * 0.6f),
                Modulate = new Color(0.72f, 0.94f, 1f, 0f),
                Visible = false,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(_drawPulse);
        }
    }

    private void ApplyDrawComets(float t)
    {
        if (_drawAt < 0f)
        {
            HideAllDrawComets();
            return;
        }

        float sinceDraw = t - _drawAt;
        for (int i = 0; i < _drawComets.Count; i++)
        {
            var comet = _drawComets[i];
            if (i >= _drawCount)
            {
                HideComet(comet);
                continue;
            }

            float u = (sinceDraw - comet.Delay) / comet.Duration;
            if (u <= 0f || u >= 1f)
            {
                HideComet(comet);
                continue;
            }

            float eased = HaiYongShengXiArt.EaseInOutCubic(u);
            Vector2 pos = HaiYongShengXiArt.Bezier3(comet.P0, comet.P1, comet.P2, comet.P3, eased);
            float alpha = HaiYongShengXiArt.SmoothStep(u / 0.10f) * (1f - HaiYongShengXiArt.SmoothStep((u - 0.76f) / 0.24f));
            float pop = Mathf.Lerp(0.62f, 1f, HaiYongShengXiArt.SmoothStep(u / 0.18f));
            float twinkle = 0.86f + 0.14f * Mathf.Sin(t * 22f + comet.Phase);

            comet.Glow.Visible = true;
            comet.Glow.Position = pos;
            comet.Glow.Scale = Vector2.One * (comet.Size / comet.Glow.Texture!.GetWidth() * pop * twinkle);
            comet.Glow.Modulate = new Color(comet.Tint.R, comet.Tint.G, comet.Tint.B, Mathf.Clamp(alpha * 0.88f, 0f, 1f));

            comet.Core.Visible = true;
            comet.Core.Position = pos;
            comet.Core.Scale = Vector2.One * (34f / comet.Core.Texture!.GetWidth() * pop);
            comet.Core.Modulate = new Color(0.97f, 1f, 1f, Mathf.Clamp(alpha, 0f, 1f));

            comet.Spark.Visible = true;
            comet.Spark.Position = pos;
            comet.Spark.Rotation = comet.Phase + u * 2.6f;
            comet.Spark.Scale = Vector2.One * (34f / comet.Spark.Texture!.GetWidth() * pop * twinkle);
            comet.Spark.Modulate = new Color(comet.Tint.R, comet.Tint.G, comet.Tint.B, Mathf.Clamp(alpha, 0f, 1f));

            // Two trailing motes along the same arc so the comet reads as flowing tide-light.
            float trailU1 = HaiYongShengXiArt.Clamp01(u - 0.10f);
            Vector2 trail1 = HaiYongShengXiArt.Bezier3(comet.P0, comet.P1, comet.P2, comet.P3, HaiYongShengXiArt.EaseInOutCubic(trailU1));
            comet.TrailGlow.Visible = true;
            comet.TrailGlow.Position = trail1;
            comet.TrailGlow.Scale = Vector2.One * (50f / comet.TrailGlow.Texture!.GetWidth() * pop);
            comet.TrailGlow.Modulate = new Color(comet.Tint.R, comet.Tint.G, comet.Tint.B, Mathf.Clamp(alpha * 0.42f, 0f, 1f));

            float trailU2 = HaiYongShengXiArt.Clamp01(u - 0.20f);
            Vector2 trail2 = HaiYongShengXiArt.Bezier3(comet.P0, comet.P1, comet.P2, comet.P3, HaiYongShengXiArt.EaseInOutCubic(trailU2));
            comet.TrailSpark.Visible = true;
            comet.TrailSpark.Position = trail2;
            comet.TrailSpark.Rotation = comet.Phase - u * 2.2f;
            comet.TrailSpark.Scale = Vector2.One * (23f / comet.TrailSpark.Texture!.GetWidth() * pop);
            comet.TrailSpark.Modulate = new Color(comet.Tint.R, comet.Tint.G, comet.Tint.B, Mathf.Clamp(alpha * 0.62f, 0f, 1f));
        }

        if (_drawPulse != null)
        {
            float u = (sinceDraw - 0.26f) / 0.46f;
            if (u <= 0f || u >= 1f)
            {
                _drawPulse.Visible = false;
                _drawPulse.Modulate = new Color(0.72f, 0.94f, 1f, 0f);
            }
            else
            {
                float alpha = Mathf.Sin(Mathf.Pi * u) * 0.34f;
                float scale = 190f / _drawPulse.Texture!.GetWidth() * Mathf.Lerp(0.60f, 1.08f, HaiYongShengXiArt.EaseOutCubic(u));
                _drawPulse.Visible = true;
                _drawPulse.Scale = Vector2.One * scale;
                _drawPulse.Modulate = new Color(0.72f, 0.94f, 1f, Mathf.Clamp(alpha, 0f, 1f));
            }
        }
    }

    private void HideAllDrawComets()
    {
        foreach (var comet in _drawComets)
        {
            HideComet(comet);
        }

        if (_drawPulse != null)
        {
            _drawPulse.Visible = false;
            _drawPulse.Modulate = new Color(0.72f, 0.94f, 1f, 0f);
        }
    }

    private static void HideComet(DrawComet comet)
    {
        comet.Glow.Visible = false;
        comet.Core.Visible = false;
        comet.Spark.Visible = false;
        comet.TrailGlow.Visible = false;
        comet.TrailSpark.Visible = false;
    }

    // ---------------------------------------------------------------------------------------
    // Helpers.
    // ---------------------------------------------------------------------------------------

    private static Sprite2D MakeSprite(Texture2D texture, Material material, bool visible, CanvasItem.TextureFilterEnum filter)
    {
        return new Sprite2D
        {
            Texture = texture,
            Material = material,
            Visible = visible,
            Modulate = new Color(1f, 1f, 1f, 0f),
            TextureFilter = filter,
        };
    }
}
