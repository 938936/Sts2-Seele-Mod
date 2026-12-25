using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Visual timeline of 「白花领域」, built from the card art: Selee raises her hand under a violet-cyan
/// quantum orb while a field of white five-petal flowers spreads around her.
///
/// 0.00–0.82s: white flowers bloom outward across the ground (behind her on the back layer, in front
///             of her feet on the front layer) inside an expanding cyan domain ring; a translucent
///             domain edge of drifting star-dots rotates around the field. The quantum orb rises
///             from her hand to hover at her upper-left while cyan / violet / gold rays fan out of
///             it and white petals begin to drift up.
/// 0.82s      : <see cref="Impact"/> — the orb flashes and swells, the rays surge, a cyan domain
///             wave and a warm golden energy ring burst outward, the flowers pulse, a ring of
///             sparkles bursts from the orb and golden / cyan / violet energy motes rise from the
///             field. The card applies 白花领域 on this same frame.
/// 0.82–1.70s : the orb bobs and breathes, flowers sway, petals and motes drift, the domain holds.
/// 1.70–2.30s : the whole field and its rays fade together.
///
/// The back halo + back flowers + long rays live on <see cref="NCombatRoom.BackCombatVfxContainer"/>
/// so the caster stays crisp in front of them; every other layer is under the presentation director
/// on <see cref="NCombatRoom.CombatVfxContainer"/>. The director frees this node (and its back
/// layer) on completion or interruption, so an interrupted play cannot leave light behind.
/// </summary>
public partial class BaiHuaLingYuVfx : Node2D
{
    public const float TotalSeconds = 2.30f;
    public const float BloomSeconds = 0.82f;

    private const float FadeStartSeconds = 1.70f;
    private const float FadeSeconds = 0.56f;

    private const float OrbWidth = 300f;
    private const float OrbGlowSize = 440f;
    private const float OrbFlashSize = 540f;
    private const float OrbRiseSeconds = 0.72f;
    private const float OrbBobHeight = 7f;
    private static readonly Vector2 OrbOffset = new(-136f, -308f);
    private static readonly Vector2 HandOffset = new(-64f, -152f);

    private const float DomainRadiusX = 352f;
    private const float DomainRadiusY = 108f;
    private const float DomainRingOffsetY = 16f;
    private const int RingSegments = 64;
    private const float GroundFlattenY = 0.84f;

    private sealed class Flower
    {
        public Sprite2D Body = null!;
        public Sprite2D Glow = null!;
        public Vector2 Offset;
        public float Size;
        public float Roll;
        public float Delay;
        public float Phase;
        public float TintR;
        public float TintG;
        public float TintB;
        public float TintA;
        public float GlowAlpha;
        public Color GlowTint;
    }

    private sealed class Ray
    {
        public Sprite2D Beam = null!;
        public float BaseAngle;
        public float Length;
        public float Width;
        public float PeakAlpha;
        public float Delay;
        public float Phase;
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

    private sealed class BoundarySpark
    {
        public Sprite2D Sprite = null!;
        public float Angle;
        public float RadiusX;
        public float RadiusY;
        public float Speed;
        public float Size;
        public float Phase;
        public float PhaseSpeed;
        public Color Tint;
    }

    private sealed class Petal
    {
        public Sprite2D Sprite = null!;
        public Vector2 Origin;
        public Vector2 Drift;
        public float Rise;
        public float Delay;
        public float Duration;
        public float BaseRotation;
        public float Spin;
        public float Sway;
        public float Phase;
        public float Size;
        public Color Tint;
    }

    private sealed class Mote
    {
        public Sprite2D Glow = null!;
        public Sprite2D Core = null!;
        public Vector2 Origin;
        public Vector2 Drift;
        public float Rise;
        public float Delay;
        public float Duration;
        public float Size;
        public float CoreSize;
        public Color Tint;
        public float Phase;
    }

    private sealed class Sparkle
    {
        public Sprite2D Sprite = null!;
        public Vector2 Origin;
        public Vector2 Drift;
        public float Delay;
        public float Size;
        public float Phase;
        public float Speed;
        public float Spin;
        public Color Tint;
        public bool Twinkle;
        public bool Burst;
        public Vector2 BurstDir;
        public float BurstTravel;
    }

    private readonly List<Flower> _backFlowers = [];
    private readonly List<Flower> _frontFlowers = [];
    private readonly List<Ray> _backRays = [];
    private readonly List<Ray> _frontRays = [];
    private readonly List<Ring> _rings = [];
    private readonly List<BoundarySpark> _boundarySparks = [];
    private readonly List<Petal> _petals = [];
    private readonly List<Mote> _motes = [];
    private readonly List<Sparkle> _ambientSparkles = [];
    private readonly List<Sparkle> _burstSparkles = [];

    private Vector2 _center;
    private Vector2 _feetLocal;
    private Vector2 _orbLocal;
    private Vector2 _handLocal;

    private Node2D? _backRoot;
    private Sprite2D? _backHalo;
    private Sprite2D? _backGroundGlow;
    private Sprite2D? _frontGroundGlow;

    private Node2D? _orbPivot;
    private Sprite2D? _orbGlow;
    private Sprite2D? _orbBloom;
    private Sprite2D? _orbBody;
    private Sprite2D? _orbFlash;

    private Vector2 _orbCurrentLocal;
    private float _elapsed;
    private float _impactAt = -1f;
    private bool _impacted;
    private bool _freed;

    public static BaiHuaLingYuVfx Create(Vector2 center, Vector2 feet)
    {
        Vector2 feetLocal = feet - center;
        Vector2 orbLocal = feetLocal + OrbOffset;
        return new BaiHuaLingYuVfx
        {
            _center = center,
            _feetLocal = feetLocal,
            _orbLocal = orbLocal,
            _orbCurrentLocal = feetLocal + HandOffset,
            _handLocal = feetLocal + HandOffset,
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
        BuildRings();
        BuildBoundarySparks();
        BuildFlowers(front: true);
        BuildRays(front: true);
        BuildOrb();
        BuildBurstSparkles();
        BuildMotes();
        BuildPetals();
        BuildAmbientSparkles();

        ApplyTimeline();
    }

    public override void _ExitTree()
    {
        _freed = true;
        FreeBackLayer();
    }

    /// <summary>
    /// The bloom is complete: orb flash, ray surge, domain / energy pulse rings, flower pulse,
    /// burst sparkles and energy motes start on this frame. Idempotent.
    /// </summary>
    public void Impact()
    {
        if (_impacted) return;
        _impacted = true;
        _impactAt = _elapsed;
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
        float fade = BaiHuaLingYuArt.SmoothStep((t - FadeStartSeconds) / FadeSeconds);
        float masterAlpha = 1f - fade;

        Modulate = new Color(1f, 1f, 1f, masterAlpha);
        if (_backRoot != null && GodotObject.IsInstanceValid(_backRoot))
        {
            _backRoot.Modulate = new Color(1f, 1f, 1f, masterAlpha);
        }

        float sinceImpact = _impacted ? Mathf.Max(t - _impactAt, 0f) : -1f;
        float impactPulse = sinceImpact >= 0f ? Mathf.Exp(-sinceImpact * 4.3f) : 0f;
        float surge = sinceImpact >= 0f ? BaiHuaLingYuArt.EaseOutCubic(BaiHuaLingYuArt.Clamp01(sinceImpact / 0.32f)) : 0f;

        ApplyBackLayer(t, impactPulse);
        ApplyGroundGlow(t, impactPulse);
        ApplyRings(t, fade);
        ApplyBoundarySparks(t, impactPulse, surge);
        ApplyFlowers(_backFlowers, t, impactPulse);
        ApplyFlowers(_frontFlowers, t, impactPulse);
        ApplyRays(_backRays, t, surge, sinceImpact);
        ApplyRays(_frontRays, t, surge, sinceImpact);
        ApplyOrb(t, sinceImpact, impactPulse, surge);
        ApplyBurstSparkles(t, sinceImpact);
        ApplyMotes(t, sinceImpact);
        ApplyPetals(t);
        ApplyAmbientSparkles(t, impactPulse);
    }

    // ---------------------------------------------------------------------------------------
    // Back layer: large soft halo, ground glow, back flowers and long rays.
    // ---------------------------------------------------------------------------------------

    private void BuildBackLayer()
    {
        var room = NCombatRoom.Instance;
        if (room == null) return;

        var root = new Node2D { Name = "BaiHuaLingYuBackLayer" };
        room.BackCombatVfxContainer.AddChildSafely(root);
        root.GlobalPosition = _center;
        _backRoot = root;

        var glowTexture = BaiHuaLingYuArt.Load(BaiHuaLingYuArt.GlowPath);
        if (glowTexture != null)
        {
            float width = 880f;
            float baseScale = width / glowTexture.GetWidth();
            _backHalo = new Sprite2D
            {
                Texture = glowTexture,
                Material = BaiHuaLingYuArt.Additive(),
                Position = _feetLocal + new Vector2(0f, -110f),
                Scale = new Vector2(baseScale, baseScale * 0.86f),
                Modulate = new Color(0.46f, 0.72f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            root.AddChild(_backHalo);

            float groundWidth = 760f;
            float groundScale = groundWidth / glowTexture.GetWidth();
            _backGroundGlow = new Sprite2D
            {
                Texture = glowTexture,
                Material = BaiHuaLingYuArt.Additive(),
                Position = _feetLocal + new Vector2(0f, 22f),
                Scale = new Vector2(groundScale, groundScale * 0.36f),
                Modulate = new Color(0.52f, 0.84f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            root.AddChild(_backGroundGlow);
        }

        BuildFlowers(front: false);
        BuildRays(front: false);
    }

    private void ApplyBackLayer(float t, float impactPulse)
    {
        float build = BaiHuaLingYuArt.SmoothStep((t - 0.02f) / 0.48f);

        if (_backHalo != null)
        {
            float alpha = build * (0.22f + 0.12f * impactPulse);
            _backHalo.Modulate = new Color(0.46f, 0.72f, 1f, Mathf.Clamp(alpha, 0f, 1f));
        }

        if (_backGroundGlow != null)
        {
            float alpha = build * (0.28f + 0.14f * impactPulse);
            _backGroundGlow.Modulate = new Color(0.52f, 0.84f, 1f, Mathf.Clamp(alpha, 0f, 1f));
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
    }

    // ---------------------------------------------------------------------------------------
    // Front ground glow.
    // ---------------------------------------------------------------------------------------

    private void BuildFrontGroundGlow()
    {
        var texture = BaiHuaLingYuArt.Load(BaiHuaLingYuArt.GlowPath);
        if (texture == null) return;

        float width = 640f;
        float baseScale = width / texture.GetWidth();
        _frontGroundGlow = new Sprite2D
        {
            Texture = texture,
            Material = BaiHuaLingYuArt.Additive(),
            Position = _feetLocal + new Vector2(0f, DomainRingOffsetY + 2f),
            Scale = new Vector2(baseScale, baseScale * 0.34f),
            Modulate = new Color(0.60f, 0.88f, 1f, 0f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(_frontGroundGlow);
    }

    private void ApplyGroundGlow(float t, float impactPulse)
    {
        if (_frontGroundGlow == null) return;
        float build = BaiHuaLingYuArt.SmoothStep((t - 0.06f) / 0.46f);
        float alpha = build * (0.16f + 0.10f * impactPulse);
        _frontGroundGlow.Modulate = new Color(0.60f, 0.88f, 1f, Mathf.Clamp(alpha, 0f, 1f));
        float baseScale = 640f / _frontGroundGlow.Texture!.GetWidth();
        float pulse = 1f + 0.06f * impactPulse;
        _frontGroundGlow.Scale = new Vector2(baseScale * pulse, baseScale * 0.34f * pulse);
    }

    // ---------------------------------------------------------------------------------------
    // Domain rings on the ground.
    // ---------------------------------------------------------------------------------------

    private void BuildRings()
    {
        // Opening cyan-white boundary of the domain.
        AddRing(new Color(0.70f, 0.90f, 1f), 5.0f, 0.62f, 0.04f, 0.70f, 0.22f, 1.0f, false);
        // Impact: a cyan domain wave sweeps outward while a warm golden energy ring rises inside.
        AddRing(new Color(1f, 0.86f, 0.56f), 6.0f, 0.66f, 0.00f, 0.74f, 0.30f, 0.86f, true);
        AddRing(new Color(0.58f, 0.86f, 1f), 4.4f, 0.58f, 0.07f, 0.80f, 0.74f, 1.30f, true);
        // A faint violet inner ring echoing the orb.
        AddRing(new Color(0.74f, 0.62f, 1f), 3.2f, 0.46f, 0.20f, 0.62f, 0.12f, 0.60f, false);
    }

    private void AddRing(Color tint, float width, float peakAlpha, float delay, float duration, float fromScale, float toScale, bool fromImpact)
    {
        var points = new Vector2[RingSegments];
        for (int i = 0; i < RingSegments; i++)
        {
            float angle = Mathf.Tau * i / RingSegments;
            points[i] = new Vector2(Mathf.Cos(angle) * DomainRadiusX, Mathf.Sin(angle) * DomainRadiusY);
        }

        var line = new Line2D
        {
            Points = points,
            Closed = true,
            Width = width,
            DefaultColor = tint,
            Material = BaiHuaLingYuArt.Additive(),
            Position = _feetLocal + new Vector2(0f, DomainRingOffsetY),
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
            float start = ring.FromImpact ? (_impacted ? _impactAt + ring.Delay : float.PositiveInfinity) : ring.Delay;
            float u = (t - start) / ring.Duration;
            if (float.IsInfinity(start) || u <= 0f || u >= 1f || fade >= 1f)
            {
                ring.Line.Modulate = new Color(ring.Tint.R, ring.Tint.G, ring.Tint.B, 0f);
                continue;
            }

            float eased = BaiHuaLingYuArt.EaseOutCubic(u);
            ring.Line.Scale = Vector2.One * Mathf.Lerp(ring.FromScale, ring.ToScale, eased);
            ring.Line.Width = ring.BaseWidth * Mathf.Lerp(1f, 0.35f, u);

            float alpha = BaiHuaLingYuArt.SmoothStep(u / 0.10f) * (1f - BaiHuaLingYuArt.SmoothStep((u - 0.30f) / 0.70f)) * ring.PeakAlpha;
            ring.Line.Modulate = new Color(ring.Tint.R, ring.Tint.G, ring.Tint.B, Mathf.Clamp(alpha, 0f, 1f));
        }
    }

    // ---------------------------------------------------------------------------------------
    // Star-dot edge of the domain (rotating slowly around the outer and inner rings).
    // ---------------------------------------------------------------------------------------

    private void BuildBoundarySparks()
    {
        var texture = BaiHuaLingYuArt.Load(BaiHuaLingYuArt.SparklePath);
        if (texture == null) return;

        for (int i = 0; i < 20; i++)
        {
            bool inner = i >= 14;
            int k = inner ? i - 14 : i;
            float angle = Mathf.Tau * k / (inner ? 6f : 14f) + (inner ? 0.35f : 0f);
            bool gold = inner || i % 5 == 0;
            _boundarySparks.Add(new BoundarySpark
            {
                Sprite = MakeSparkle(texture, BaiHuaLingYuArt.Additive()),
                Angle = angle,
                RadiusX = inner ? DomainRadiusX * 0.58f : DomainRadiusX * 1.0f,
                RadiusY = inner ? DomainRadiusY * 0.58f : DomainRadiusY * 1.0f,
                Speed = inner ? -0.26f : 0.16f,
                Size = inner ? 16f : 20f + 6f * BaiHuaLingYuArt.Hash(i, 0.7f),
                Phase = BaiHuaLingYuArt.Hash(i, 1.9f) * Mathf.Tau,
                PhaseSpeed = 2.2f + 1.4f * BaiHuaLingYuArt.Hash(i, 2.6f),
                Tint = gold ? new Color(1f, 0.90f, 0.62f) : new Color(0.74f, 0.93f, 1f),
            });
        }
    }

    private void ApplyBoundarySparks(float t, float impactPulse, float surge)
    {
        float open = BaiHuaLingYuArt.SmoothStep(BaiHuaLingYuArt.Clamp01((t - 0.12f) / 0.58f));
        if (open <= 0f) return;

        foreach (var spark in _boundarySparks)
        {
            float angle = spark.Angle + t * spark.Speed;
            float expand = Mathf.Lerp(0.55f, 1f, open) * (1f + 0.06f * surge);
            Vector2 pos = _feetLocal
                + new Vector2(0f, DomainRingOffsetY)
                + new Vector2(Mathf.Cos(angle) * spark.RadiusX, Mathf.Sin(angle) * spark.RadiusY) * expand;

            float twinkle = 0.55f + 0.45f * Mathf.Sin(t * spark.PhaseSpeed + spark.Phase);
            float alpha = open * twinkle * (0.72f + 0.28f * impactPulse);
            float scale = spark.Size / spark.Sprite.Texture!.GetWidth() * (0.85f + 0.20f * impactPulse);
            spark.Sprite.Position = pos;
            spark.Sprite.Scale = Vector2.One * scale;
            spark.Sprite.Rotation = spark.Phase + t * 0.35f;
            spark.Sprite.Modulate = new Color(spark.Tint.R, spark.Tint.G, spark.Tint.B, Mathf.Clamp(alpha, 0f, 1f));
        }
    }

    // ---------------------------------------------------------------------------------------
    // White flower field (back and front layers).
    // ---------------------------------------------------------------------------------------

    private void BuildFlowers(bool front)
    {
        var body = BaiHuaLingYuArt.Load(BaiHuaLingYuArt.FlowerPath);
        var glow = BaiHuaLingYuArt.Load(BaiHuaLingYuArt.FlowerGlowPath);
        if (body == null) return;

        Node2D parent = front ? this : _backRoot ?? this;
        var list = front ? _frontFlowers : _backFlowers;

        if (front)
        {
            // Foreground flowers frame the caster's feet; the centre lane stays clear so the
            // health bar under her feet is never covered.
            (float x, float y, float size, float delay, float roll, float shade)[] spots =
            [
                (-350f, 22f, 100f, 0.15f, 0.10f, 1.00f),
                (-282f, 44f, 90f, 0.21f, -0.24f, 0.98f),
                (-214f, 14f, 84f, 0.09f, 0.30f, 1.00f),
                (-154f, 56f, 82f, 0.25f, -0.12f, 0.96f),
                (-116f, 14f, 74f, 0.12f, 0.42f, 1.00f),
                (118f, 14f, 76f, 0.12f, -0.38f, 1.00f),
                (160f, 54f, 84f, 0.25f, 0.16f, 0.96f),
                (220f, 16f, 86f, 0.10f, -0.28f, 1.00f),
                (286f, 46f, 92f, 0.21f, 0.22f, 0.98f),
                (354f, 22f, 102f, 0.15f, -0.08f, 1.00f),
                (-248f, 76f, 72f, 0.29f, 0.36f, 0.93f),
                (252f, 78f, 74f, 0.29f, -0.34f, 0.93f),
                (-338f, -26f, 74f, 0.06f, -0.18f, 1.00f),
                (336f, -22f, 76f, 0.06f, 0.20f, 1.00f),
            ];
            foreach (var s in spots)
            {
                AddFlower(list, parent, body, glow, _feetLocal + new Vector2(s.x, s.y), s.size, s.delay, s.roll, s.shade, 1.00f, 0.46f, new Color(0.58f, 0.84f, 1f));
            }
        }
        else
        {
            // Background flowers spread across the ground behind her feet (smaller = farther).
            (float x, float y, float size, float delay, float roll, float shade)[] spots =
            [
                (-326f, -84f, 90f, 0.20f, 0.14f, 0.84f),
                (-262f, -38f, 78f, 0.08f, -0.26f, 0.90f),
                (-196f, -102f, 76f, 0.24f, 0.32f, 0.80f),
                (-126f, -62f, 68f, 0.14f, -0.10f, 0.90f),
                (-42f, -108f, 78f, 0.23f, 0.22f, 0.82f),
                (34f, -66f, 66f, 0.12f, -0.36f, 0.90f),
                (110f, -100f, 76f, 0.23f, 0.16f, 0.82f),
                (184f, -56f, 72f, 0.09f, -0.20f, 0.90f),
                (254f, -94f, 80f, 0.21f, 0.28f, 0.82f),
                (324f, -50f, 86f, 0.10f, -0.14f, 0.88f),
                (-274f, -136f, 68f, 0.30f, 0.24f, 0.76f),
                (-76f, -134f, 62f, 0.32f, -0.22f, 0.76f),
                (128f, -130f, 64f, 0.31f, 0.18f, 0.76f),
                (292f, -134f, 70f, 0.30f, -0.24f, 0.76f),
            ];
            foreach (var s in spots)
            {
                AddFlower(list, parent, body, glow, _feetLocal + new Vector2(s.x, s.y), s.size, s.delay, s.roll, s.shade, 0.86f, 0.34f, new Color(0.48f, 0.76f, 1f));
            }
        }
    }

    private void AddFlower(
        List<Flower> list,
        Node2D parent,
        Texture2D body,
        Texture2D? glow,
        Vector2 position,
        float size,
        float delay,
        float roll,
        float shade,
        float alpha,
        float glowAlpha,
        Color glowTint)
    {
        var flower = new Flower
        {
            Offset = position,
            Size = size,
            Roll = roll,
            Delay = delay,
            Phase = BaiHuaLingYuArt.Hash((int)(position.X * 3f + position.Y * 7f), 4.1f) * Mathf.Tau,
            TintR = Mathf.Lerp(0.88f, 1f, shade),
            TintG = Mathf.Lerp(0.94f, 1f, shade),
            TintB = 1f,
            TintA = alpha,
            GlowAlpha = glowAlpha,
            GlowTint = glowTint,
        };

        if (glow != null)
        {
            flower.Glow = new Sprite2D
            {
                Texture = glow,
                Material = BaiHuaLingYuArt.Additive(),
                Position = position,
                Scale = Vector2.Zero,
                Modulate = new Color(glowTint.R, glowTint.G, glowTint.B, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            parent.AddChild(flower.Glow);
        }

        flower.Body = new Sprite2D
        {
            Texture = body,
            Position = position,
            Scale = Vector2.Zero,
            Modulate = new Color(1f, 1f, 1f, 0f),
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        };
        parent.AddChild(flower.Body);

        list.Add(flower);
    }

    private void ApplyFlowers(List<Flower> flowers, float t, float impactPulse)
    {
        foreach (var flower in flowers)
        {
            // Every flower is fully open before the impact frame (0.04 + 0.32 + 0.34 < 0.82).
            float start = 0.04f + flower.Delay;
            float open = BaiHuaLingYuArt.EaseOutCubic(BaiHuaLingYuArt.Clamp01((t - start) / 0.34f));
            if (open <= 0f)
            {
                flower.Body.Modulate = new Color(1f, 1f, 1f, 0f);
                if (flower.Glow != null) flower.Glow.Modulate = new Color(1f, 1f, 1f, 0f);
                continue;
            }

            float appear = BaiHuaLingYuArt.SmoothStep(BaiHuaLingYuArt.Clamp01((t - start) / 0.10f));
            float pulse = 1f + 0.11f * impactPulse;
            float scale = flower.Size / flower.Body.Texture!.GetWidth() * Mathf.Lerp(0.08f, 1f, open) * pulse;
            float rotation = flower.Roll + (1f - open) * -0.85f + Mathf.Sin(t * 1.9f + flower.Phase) * 0.032f * open;

            flower.Body.Position = flower.Offset;
            flower.Body.Rotation = rotation;
            flower.Body.Scale = new Vector2(scale, scale * GroundFlattenY);
            flower.Body.Modulate = new Color(flower.TintR, flower.TintG, flower.TintB, Mathf.Clamp(flower.TintA * appear, 0f, 1f));

            if (flower.Glow != null)
            {
                float glowAlpha = open * flower.GlowAlpha * (0.88f + 0.65f * impactPulse);
                flower.Glow.Position = flower.Offset;
                flower.Glow.Rotation = rotation;
                flower.Glow.Scale = new Vector2(scale * 1.12f, scale * 1.12f * GroundFlattenY);
                flower.Glow.Modulate = new Color(flower.GlowTint.R, flower.GlowTint.G, flower.GlowTint.B, Mathf.Clamp(glowAlpha, 0f, 1f));
            }
        }
    }

    // ---------------------------------------------------------------------------------------
    // Light rays fanning out of the quantum orb.
    // ---------------------------------------------------------------------------------------

    private void BuildRays(bool front)
    {
        var texture = BaiHuaLingYuArt.Load(BaiHuaLingYuArt.RayPath);
        if (texture == null) return;

        Node2D parent;
        var list = front ? _frontRays : _backRays;
        if (front)
        {
            parent = this;
        }
        else
        {
            if (_backRoot == null) return;
            parent = _backRoot;
        }

        if (!front)
        {
            // Long rays behind the caster reach across the battle scene like the card art's sky.
            (float angle, float length, float width, float alpha, float delay, Color tint)[] specs =
            [
                (-172f, 430f, 74f, 0.40f, 0.14f, new Color(0.55f, 0.82f, 1f)),
                (-152f, 540f, 86f, 0.46f, 0.10f, new Color(0.62f, 0.86f, 1f)),
                (-131f, 610f, 96f, 0.50f, 0.06f, new Color(0.74f, 0.90f, 1f)),
                (-110f, 560f, 84f, 0.44f, 0.04f, new Color(0.84f, 0.86f, 1f)),
                (-88f, 520f, 86f, 0.42f, 0.05f, new Color(0.92f, 0.90f, 1f)),
                (-66f, 590f, 96f, 0.48f, 0.08f, new Color(0.72f, 0.88f, 1f)),
                (-44f, 520f, 88f, 0.44f, 0.11f, new Color(0.60f, 0.86f, 1f)),
                (-22f, 410f, 78f, 0.36f, 0.16f, new Color(0.58f, 0.84f, 1f)),
                (14f, 360f, 72f, 0.32f, 0.20f, new Color(0.78f, 0.72f, 1f)),
                (150f, 380f, 74f, 0.32f, 0.18f, new Color(0.62f, 0.84f, 1f)),
            ];
            foreach (var s in specs)
            {
                AddRay(list, parent, texture, s.angle, s.length, s.width, s.alpha, s.delay, s.tint);
            }
        }
        else
        {
            // Shorter, brighter rays around the orb itself.
            (float angle, float length, float width, float alpha, float delay, Color tint)[] specs =
            [
                (-180f, 250f, 56f, 0.62f, 0.14f, new Color(0.68f, 0.90f, 1f)),
                (-158f, 320f, 64f, 0.74f, 0.10f, new Color(0.78f, 0.94f, 1f)),
                (-136f, 350f, 68f, 0.80f, 0.07f, new Color(0.86f, 0.96f, 1f)),
                (-113f, 330f, 62f, 0.78f, 0.05f, new Color(0.96f, 0.92f, 1f)),
                (-90f, 380f, 70f, 0.84f, 0.04f, new Color(0.84f, 0.94f, 1f)),
                (-68f, 340f, 64f, 0.78f, 0.06f, new Color(1f, 0.92f, 0.74f)),
                (-46f, 320f, 62f, 0.72f, 0.09f, new Color(0.86f, 0.94f, 1f)),
                (-24f, 280f, 56f, 0.66f, 0.12f, new Color(0.72f, 0.90f, 1f)),
                (0f, 230f, 52f, 0.58f, 0.15f, new Color(0.80f, 0.86f, 1f)),
                (28f, 190f, 46f, 0.50f, 0.18f, new Color(0.76f, 0.86f, 1f)),
                (152f, 230f, 50f, 0.52f, 0.16f, new Color(0.64f, 0.86f, 1f)),
                (-200f, 190f, 46f, 0.48f, 0.18f, new Color(0.72f, 0.84f, 1f)),
            ];
            foreach (var s in specs)
            {
                AddRay(list, parent, texture, s.angle, s.length, s.width, s.alpha, s.delay, s.tint);
            }
        }
    }

    private void AddRay(List<Ray> list, Node2D parent, Texture2D texture, float angleDeg, float length, float width, float peakAlpha, float delay, Color tint)
    {
        var beam = new Sprite2D
        {
            Texture = texture,
            Material = BaiHuaLingYuArt.Additive(),
            Centered = false,
            Position = _orbLocal,
            Rotation = Mathf.DegToRad(angleDeg),
            Scale = new Vector2(0.001f, 0.001f),
            Modulate = new Color(tint.R, tint.G, tint.B, 0f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        parent.AddChild(beam);

        list.Add(new Ray
        {
            Beam = beam,
            BaseAngle = Mathf.DegToRad(angleDeg),
            Length = length,
            Width = width,
            PeakAlpha = peakAlpha,
            Delay = delay,
            Phase = Mathf.DegToRad(angleDeg) * 1.7f,
            Tint = tint,
        });
    }

    private void ApplyRays(List<Ray> rays, float t, float surge, float sinceImpact)
    {
        foreach (var ray in rays)
        {
            float grow = BaiHuaLingYuArt.EaseOutCubic(BaiHuaLingYuArt.Clamp01((t - ray.Delay) / 0.46f));
            if (grow <= 0f)
            {
                ray.Beam.Modulate = new Color(ray.Tint.R, ray.Tint.G, ray.Tint.B, 0f);
                continue;
            }

            var texture = ray.Beam.Texture!;
            float appear = BaiHuaLingYuArt.SmoothStep(BaiHuaLingYuArt.Clamp01((t - ray.Delay) / 0.18f));
            float settle = sinceImpact >= 0f ? BaiHuaLingYuArt.SmoothStep(BaiHuaLingYuArt.Clamp01((sinceImpact - 0.26f) / 0.90f)) : 0f;

            // The rays fan out with the orb's rise, surge wider on impact, then settle a little.
            float length = ray.Length / texture.GetWidth() * grow * (1f + 0.24f * surge) * Mathf.Lerp(1f, 0.80f, settle);
            float width = ray.Width / texture.GetHeight() * (0.82f + 0.22f * surge) * Mathf.Lerp(1f, 0.86f, settle);
            float alpha = appear * ray.PeakAlpha * (0.66f + 0.34f * surge) * Mathf.Lerp(1f, 0.60f, settle);

            ray.Beam.Position = _orbCurrentLocal;
            ray.Beam.Rotation = ray.BaseAngle + Mathf.Sin(t * 1.7f + ray.Phase) * 0.018f;
            ray.Beam.Scale = new Vector2(Mathf.Max(length, 0.001f), Mathf.Max(width, 0.001f));
            ray.Beam.Modulate = new Color(ray.Tint.R, ray.Tint.G, ray.Tint.B, Mathf.Clamp(alpha, 0f, 1f));
        }
    }

    // ---------------------------------------------------------------------------------------
    // The violet-cyan quantum orb.
    // ---------------------------------------------------------------------------------------

    private void BuildOrb()
    {
        _orbPivot = new Node2D { Position = _orbCurrentLocal };
        AddChild(_orbPivot);

        var glowTexture = BaiHuaLingYuArt.Load(BaiHuaLingYuArt.GlowPath);
        if (glowTexture != null)
        {
            _orbGlow = new Sprite2D
            {
                Texture = glowTexture,
                Material = BaiHuaLingYuArt.Additive(),
                Scale = Vector2.One * (OrbGlowSize / glowTexture.GetWidth()),
                Modulate = new Color(0.60f, 0.56f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            _orbPivot.AddChild(_orbGlow);
        }

        var bloomTexture = BaiHuaLingYuArt.Load(BaiHuaLingYuArt.OrbBloomPath);
        if (bloomTexture != null)
        {
            _orbBloom = new Sprite2D
            {
                Texture = bloomTexture,
                Material = BaiHuaLingYuArt.Additive(),
                Scale = Vector2.One * (OrbWidth * 1.10f / bloomTexture.GetWidth()),
                Modulate = new Color(0.86f, 0.88f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            _orbPivot.AddChild(_orbBloom);
        }

        var bodyTexture = BaiHuaLingYuArt.Load(BaiHuaLingYuArt.OrbPath);
        if (bodyTexture != null)
        {
            _orbBody = new Sprite2D
            {
                Texture = bodyTexture,
                Material = BaiHuaLingYuArt.Additive(),
                Scale = Vector2.One * (OrbWidth / bodyTexture.GetWidth()),
                Modulate = new Color(1f, 1f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            _orbPivot.AddChild(_orbBody);
        }

        if (glowTexture != null)
        {
            _orbFlash = new Sprite2D
            {
                Texture = glowTexture,
                Material = BaiHuaLingYuArt.Additive(),
                Scale = Vector2.One * (OrbFlashSize / glowTexture.GetWidth() * 0.4f),
                Modulate = new Color(0.86f, 0.95f, 1f, 0f),
                Visible = false,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            _orbPivot.AddChild(_orbFlash);
        }
    }

    private void ApplyOrb(float t, float sinceImpact, float impactPulse, float surge)
    {
        if (_orbPivot == null) return;

        float rise = BaiHuaLingYuArt.EaseOutCubic(BaiHuaLingYuArt.Clamp01(t / OrbRiseSeconds));
        float bob = Mathf.Sin(t * 2.3f) * OrbBobHeight * rise;
        Vector2 pos = _handLocal.Lerp(_orbLocal, rise) + new Vector2(0f, bob);
        _orbCurrentLocal = pos;
        _orbPivot.Position = pos;

        float appear = BaiHuaLingYuArt.SmoothStep(t / 0.16f);
        float grow = Mathf.Lerp(0.32f, 1f, BaiHuaLingYuArt.EaseOutCubic(BaiHuaLingYuArt.Clamp01(t / 0.62f)));
        float breathe = 1f + 0.035f * Mathf.Sin(t * 3.2f) * rise;
        float orbScale = grow * breathe * (1f + 0.18f * impactPulse + 0.05f * surge);

        if (_orbBody != null)
        {
            _orbBody.Scale = Vector2.One * (OrbWidth / _orbBody.Texture!.GetWidth() * orbScale);
            _orbBody.Modulate = new Color(1f, 1f, 1f, appear);
        }

        if (_orbBloom != null)
        {
            _orbBloom.Scale = Vector2.One * (OrbWidth * 1.10f / _orbBloom.Texture!.GetWidth() * orbScale);
            _orbBloom.Modulate = new Color(0.86f, 0.88f, 1f, Mathf.Clamp(appear * (0.66f + 0.20f * impactPulse), 0f, 1f));
        }

        if (_orbGlow != null)
        {
            float glowScale = orbScale * (1f + 0.10f * impactPulse);
            _orbGlow.Scale = Vector2.One * (OrbGlowSize / _orbGlow.Texture!.GetWidth() * glowScale);
            float alpha = appear * (0.28f + 0.30f * impactPulse);
            _orbGlow.Modulate = new Color(0.60f, 0.56f, 1f, Mathf.Clamp(alpha, 0f, 1f));
        }

        if (_orbFlash != null)
        {
            if (!_impacted || sinceImpact < 0f || sinceImpact > 0.46f)
            {
                _orbFlash.Visible = false;
                _orbFlash.Modulate = new Color(0.86f, 0.95f, 1f, 0f);
            }
            else
            {
                float u = BaiHuaLingYuArt.Clamp01(sinceImpact / 0.46f);
                float alpha = BaiHuaLingYuArt.SmoothStep(u / 0.07f) * (1f - BaiHuaLingYuArt.SmoothStep((u - 0.18f) / 0.82f));
                float scale = OrbFlashSize / _orbFlash.Texture!.GetWidth() * Mathf.Lerp(0.45f, 1.08f, BaiHuaLingYuArt.EaseOutCubic(u));
                _orbFlash.Visible = true;
                _orbFlash.Scale = Vector2.One * scale;
                _orbFlash.Rotation = u * 0.45f;
                _orbFlash.Modulate = new Color(0.86f, 0.95f, 1f, Mathf.Clamp(alpha * 0.72f, 0f, 1f));
            }
        }
    }

    // ---------------------------------------------------------------------------------------
    // Impact sparkle burst around the orb.
    // ---------------------------------------------------------------------------------------

    private void BuildBurstSparkles()
    {
        var texture = BaiHuaLingYuArt.Load(BaiHuaLingYuArt.SparklePath);
        if (texture == null) return;

        for (int i = 0; i < 14; i++)
        {
            float angle = Mathf.Tau * i / 14f + (BaiHuaLingYuArt.Hash(i, 3.3f) - 0.5f) * 0.32f;
            bool gold = i % 4 == 1;
            _burstSparkles.Add(new Sparkle
            {
                Sprite = MakeSparkle(texture, BaiHuaLingYuArt.Additive()),
                Origin = Vector2.Zero,
                Delay = BaiHuaLingYuArt.Hash(i, 5.2f) * 0.05f,
                Size = 18f + 16f * BaiHuaLingYuArt.Hash(i, 6.1f),
                Phase = BaiHuaLingYuArt.Hash(i, 7.4f) * Mathf.Tau,
                Spin = BaiHuaLingYuArt.Hash(i, 8.8f) * 1.6f - 0.8f,
                Tint = gold ? new Color(1f, 0.90f, 0.62f) : new Color(0.78f, 0.94f, 1f),
                Burst = true,
                BurstDir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)),
                BurstTravel = 86f + 118f * BaiHuaLingYuArt.Hash(i, 9.7f),
            });
        }
    }

    private void ApplyBurstSparkles(float t, float sinceImpact)
    {
        foreach (var spark in _burstSparkles)
        {
            if (!_impacted || sinceImpact < spark.Delay)
            {
                spark.Sprite.Visible = false;
                continue;
            }

            float u = (sinceImpact - spark.Delay) / 0.58f;
            if (u >= 1f)
            {
                spark.Sprite.Visible = false;
                continue;
            }

            float travel = spark.BurstTravel * BaiHuaLingYuArt.EaseOutCubic(u);
            float alpha = BaiHuaLingYuArt.SmoothStep(u / 0.10f) * (1f - BaiHuaLingYuArt.SmoothStep((u - 0.30f) / 0.70f));
            float scale = spark.Size / spark.Sprite.Texture!.GetWidth() * Mathf.Lerp(0.55f, 1.05f, BaiHuaLingYuArt.SmoothStep(u / 0.22f));
            spark.Sprite.Visible = true;
            spark.Sprite.Position = _orbCurrentLocal + spark.BurstDir * travel;
            spark.Sprite.Scale = Vector2.One * scale;
            spark.Sprite.Rotation = spark.Phase + spark.Spin * u;
            spark.Sprite.Modulate = new Color(spark.Tint.R, spark.Tint.G, spark.Tint.B, Mathf.Clamp(alpha * 0.95f, 0f, 1f));
        }
    }

    // ---------------------------------------------------------------------------------------
    // Energy motes rising from the flower field on impact.
    // ---------------------------------------------------------------------------------------

    private void BuildMotes()
    {
        var glowTexture = BaiHuaLingYuArt.Load(BaiHuaLingYuArt.GlowPath);
        var sparkleTexture = BaiHuaLingYuArt.Load(BaiHuaLingYuArt.SparklePath);
        if (glowTexture == null || sparkleTexture == null) return;

        for (int i = 0; i < 12; i++)
        {
            bool gold = i % 3 == 0;
            bool violet = i % 3 == 1;
            Color tint = gold
                ? new Color(1f, 0.86f, 0.56f)
                : violet
                    ? new Color(0.78f, 0.64f, 1f)
                    : new Color(0.62f, 0.90f, 1f);

            float x = (BaiHuaLingYuArt.Hash(i, 11.2f) - 0.5f) * 560f;
            float y = 20f + BaiHuaLingYuArt.Hash(i, 12.9f) * 44f;
            if (Mathf.Abs(x) < 110f) x += x < 0f ? -110f : 110f;

            var mote = new Mote
            {
                Origin = _feetLocal + new Vector2(x, y),
                Drift = new Vector2((BaiHuaLingYuArt.Hash(i, 13.7f) - 0.5f) * 90f, 0f),
                Rise = 150f + 110f * BaiHuaLingYuArt.Hash(i, 14.4f),
                Delay = i * 0.032f,
                Duration = 0.80f + 0.28f * BaiHuaLingYuArt.Hash(i, 15.8f),
                Size = 46f + 20f * BaiHuaLingYuArt.Hash(i, 16.3f),
                CoreSize = 16f + 10f * BaiHuaLingYuArt.Hash(i, 17.1f),
                Tint = tint,
                Phase = BaiHuaLingYuArt.Hash(i, 18.6f) * Mathf.Tau,
            };

            mote.Glow = new Sprite2D
            {
                Texture = glowTexture,
                Material = BaiHuaLingYuArt.Additive(),
                Visible = false,
                Modulate = new Color(tint.R, tint.G, tint.B, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(mote.Glow);

            mote.Core = MakeSparkle(sparkleTexture, BaiHuaLingYuArt.Additive());
            mote.Core.Visible = false;
            AddChild(mote.Core);

            _motes.Add(mote);
        }
    }

    private void ApplyMotes(float t, float sinceImpact)
    {
        foreach (var mote in _motes)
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

            float ease = BaiHuaLingYuArt.EaseOutQuad(u);
            float sway = Mathf.Sin(u * Mathf.Pi * 2.2f + mote.Phase) * 20f;
            Vector2 pos = mote.Origin + new Vector2(mote.Drift.X * ease + sway, -mote.Rise * ease);
            float alpha = BaiHuaLingYuArt.SmoothStep(u / 0.14f) * (1f - BaiHuaLingYuArt.SmoothStep((u - 0.55f) / 0.45f));
            float pop = Mathf.Lerp(0.55f, 1f, BaiHuaLingYuArt.SmoothStep(u / 0.18f));
            float fadeScale = Mathf.Lerp(1f, 0.6f, BaiHuaLingYuArt.SmoothStep((u - 0.65f) / 0.35f));

            mote.Glow.Visible = true;
            mote.Glow.Position = pos;
            mote.Glow.Scale = Vector2.One * (mote.Size / mote.Glow.Texture!.GetWidth() * pop * fadeScale);
            mote.Glow.Modulate = new Color(mote.Tint.R, mote.Tint.G, mote.Tint.B, Mathf.Clamp(alpha * 0.58f, 0f, 1f));

            mote.Core.Visible = true;
            mote.Core.Position = pos;
            mote.Core.Scale = Vector2.One * (mote.CoreSize / mote.Core.Texture!.GetWidth() * pop * fadeScale);
            mote.Core.Rotation = mote.Phase + u * 1.6f;
            mote.Core.Modulate = new Color(mote.Tint.R, mote.Tint.G, mote.Tint.B, Mathf.Clamp(alpha, 0f, 1f));
        }
    }

    // ---------------------------------------------------------------------------------------
    // White petals drifting up from the field.
    // ---------------------------------------------------------------------------------------

    private void BuildPetals()
    {
        var texture = BaiHuaLingYuArt.Load(BaiHuaLingYuArt.PetalPath);
        if (texture == null) return;

        for (int i = 0; i < 18; i++)
        {
            float x = (BaiHuaLingYuArt.Hash(i, 21.3f) - 0.5f) * 620f;
            float y = -40f + BaiHuaLingYuArt.Hash(i, 22.7f) * 96f;
            bool cool = i % 3 == 0;
            float size = 26f + 22f * BaiHuaLingYuArt.Hash(i, 23.4f);
            _petals.Add(new Petal
            {
                Sprite = new Sprite2D
                {
                    Texture = texture,
                    Position = _feetLocal + new Vector2(x, y),
                    Scale = Vector2.Zero,
                    Modulate = new Color(1f, 1f, 1f, 0f),
                    TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
                },
                Origin = _feetLocal + new Vector2(x, y),
                Drift = new Vector2((BaiHuaLingYuArt.Hash(i, 24.9f) - 0.5f) * 120f, 0f),
                Rise = 100f + 130f * BaiHuaLingYuArt.Hash(i, 25.6f),
                Delay = 0.24f + 0.86f * BaiHuaLingYuArt.Hash(i, 26.2f),
                Duration = 1.15f + 0.55f * BaiHuaLingYuArt.Hash(i, 27.8f),
                BaseRotation = (BaiHuaLingYuArt.Hash(i, 28.1f) - 0.5f) * 1.2f,
                Spin = (BaiHuaLingYuArt.Hash(i, 29.5f) - 0.5f) * 1.5f,
                Sway = 18f + 26f * BaiHuaLingYuArt.Hash(i, 30.3f),
                Phase = BaiHuaLingYuArt.Hash(i, 31.7f) * Mathf.Tau,
                Size = size,
                Tint = cool ? new Color(0.82f, 0.93f, 1f) : new Color(1f, 0.99f, 0.97f),
            });
            AddChild(_petals[i].Sprite);
        }
    }

    private void ApplyPetals(float t)
    {
        foreach (var petal in _petals)
        {
            float u = (t - petal.Delay) / petal.Duration;
            if (u <= 0f || u >= 1f)
            {
                petal.Sprite.Visible = false;
                continue;
            }

            float ease = BaiHuaLingYuArt.EaseOutQuad(u);
            Vector2 pos = petal.Origin
                + new Vector2(
                    petal.Drift.X * ease + Mathf.Sin(u * Mathf.Pi * 2f + petal.Phase) * petal.Sway,
                    -petal.Rise * ease);
            float alpha = BaiHuaLingYuArt.SmoothStep(u / 0.13f) * (1f - BaiHuaLingYuArt.SmoothStep((u - 0.62f) / 0.38f));
            float scale = petal.Size / petal.Sprite.Texture!.GetHeight() * Mathf.Lerp(0.70f, 1f, BaiHuaLingYuArt.SmoothStep(u / 0.18f));

            petal.Sprite.Visible = true;
            petal.Sprite.Position = pos;
            petal.Sprite.Scale = Vector2.One * scale;
            petal.Sprite.Rotation = petal.BaseRotation + petal.Spin * u * 1.8f + Mathf.Sin(u * Mathf.Pi * 2f + petal.Phase) * 0.30f;
            petal.Sprite.Modulate = new Color(petal.Tint.R, petal.Tint.G, petal.Tint.B, Mathf.Clamp(alpha * 0.95f, 0f, 1f));
        }
    }

    // ---------------------------------------------------------------------------------------
    // Ambient twinkling star-dust around the orb and field.
    // ---------------------------------------------------------------------------------------

    private void BuildAmbientSparkles()
    {
        var texture = BaiHuaLingYuArt.Load(BaiHuaLingYuArt.SparklePath);
        if (texture == null) return;

        for (int i = 0; i < 18; i++)
        {
            bool nearOrb = i < 10;
            Vector2 origin;
            if (nearOrb)
            {
                float angle = BaiHuaLingYuArt.Hash(i, 33.1f) * Mathf.Tau;
                float radius = 84f + 128f * BaiHuaLingYuArt.Hash(i, 34.6f);
                origin = _orbLocal + new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius * 0.86f);
            }
            else
            {
                int k = i - 10;
                float x = (BaiHuaLingYuArt.Hash(k, 35.8f) - 0.5f) * 640f;
                float y = -176f + BaiHuaLingYuArt.Hash(k, 36.2f) * 96f;
                origin = _feetLocal + new Vector2(x, y);
            }

            bool gold = i % 5 == 2;
            var sparkle = new Sparkle
            {
                Sprite = MakeSparkle(texture, BaiHuaLingYuArt.Additive()),
                Origin = origin,
                Drift = new Vector2((BaiHuaLingYuArt.Hash(i, 37.4f) - 0.5f) * 16f, -8f - 14f * BaiHuaLingYuArt.Hash(i, 38.9f)),
                Delay = 0.10f + 0.46f * BaiHuaLingYuArt.Hash(i, 39.3f),
                Size = 14f + 14f * BaiHuaLingYuArt.Hash(i, 40.7f),
                Phase = BaiHuaLingYuArt.Hash(i, 41.1f) * Mathf.Tau,
                Speed = 2.0f + 1.8f * BaiHuaLingYuArt.Hash(i, 42.8f),
                Spin = BaiHuaLingYuArt.Hash(i, 43.5f) * 0.8f - 0.4f,
                Tint = gold ? new Color(1f, 0.90f, 0.64f) : new Color(0.76f, 0.93f, 1f),
                Twinkle = true,
            };
            AddChild(sparkle.Sprite);
            _ambientSparkles.Add(sparkle);
        }
    }

    private void ApplyAmbientSparkles(float t, float impactPulse)
    {
        foreach (var sparkle in _ambientSparkles)
        {
            float appear = BaiHuaLingYuArt.SmoothStep(BaiHuaLingYuArt.Clamp01((t - sparkle.Delay) / 0.28f));
            if (appear <= 0f)
            {
                sparkle.Sprite.Visible = false;
                continue;
            }

            float travel = Mathf.Min(t - sparkle.Delay, 2.4f);
            float twinkle = 0.35f + 0.65f * (0.5f + 0.5f * Mathf.Sin(t * sparkle.Speed + sparkle.Phase));
            float alpha = appear * twinkle * (0.75f + 0.25f * impactPulse);
            float scale = sparkle.Size / sparkle.Sprite.Texture!.GetWidth() * (0.80f + 0.22f * twinkle);

            sparkle.Sprite.Visible = true;
            sparkle.Sprite.Position = sparkle.Origin + sparkle.Drift * (travel / 2.4f)
                + new Vector2(Mathf.Sin(t * 0.9f + sparkle.Phase) * 6f, 0f);
            sparkle.Sprite.Scale = Vector2.One * scale;
            sparkle.Sprite.Rotation = sparkle.Phase + t * sparkle.Spin;
            sparkle.Sprite.Modulate = new Color(sparkle.Tint.R, sparkle.Tint.G, sparkle.Tint.B, Mathf.Clamp(alpha, 0f, 1f));
        }
    }

    private static Sprite2D MakeSparkle(Texture2D texture, Material material)
    {
        return new Sprite2D
        {
            Texture = texture,
            Material = material,
            Visible = false,
            Modulate = new Color(1f, 1f, 1f, 0f),
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        };
    }
}
