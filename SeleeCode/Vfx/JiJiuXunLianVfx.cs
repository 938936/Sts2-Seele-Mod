using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Visual timeline of 「急救训练」, based on the card art's white linen bandages and mint-green
/// healing light. All sizes are fixed; the caster's hitbox is used only to find the feet anchor.
///
/// 0.00–0.50s: a bandage roll circles the caster while white ribbons visibly wind around her torso.
/// 0.50s     : <see cref="Protect"/> — the bandage settles and a mint-white protection pulse opens.
/// 0.74s     : <see cref="Heal"/> — only on the first play this turn: a healing cross appears and
///             green leaves / restorative lights rise through the caster.
/// The repeated-play version ends at 1.16s; the first-play version ends at 1.58s. Gameplay itself
/// resolves immediately, so this short presentation never delays the zero-cost card.
/// </summary>
public partial class JiJiuXunLianVfx : Node2D
{
    public const float ProtectSeconds = 0.50f;
    public const float HealSeconds = 0.74f;
    public const float FirstPlayTotalSeconds = 1.58f;
    public const float RepeatTotalSeconds = 1.16f;

    private const float FadeSeconds = 0.38f;
    private const float RollWidth = 122f;
    private const int RibbonSegments = 72;
    private const int TailSegments = 14;
    private const int RingSegments = 64;
    private static readonly Vector2 TorsoOffset = new(0f, -150f);
    private static readonly Vector2 GroundOffset = new(0f, 10f);

    private sealed class PulseRing
    {
        public Line2D Line = null!;
        public Color Tint;
        public float Width;
        public float Delay;
        public float Duration;
        public float FromScale;
        public float ToScale;
        public float PeakAlpha;
        public bool Healing;
    }

    private sealed class Mote
    {
        public Sprite2D Sprite = null!;
        public Sprite2D Glow = null!;
        public Vector2 Origin;
        public Vector2 Drift;
        public float Rise;
        public float Delay;
        public float Duration;
        public float Size;
        public float Phase;
        public float Spin;
        public bool Leaf;
        public Color Tint;
    }

    private sealed class AmbientSpark
    {
        public Sprite2D Sprite = null!;
        public Vector2 Origin;
        public float Delay;
        public float Size;
        public float Phase;
        public float Speed;
    }

    private readonly List<PulseRing> _pulseRings = [];
    private readonly List<Mote> _healMotes = [];
    private readonly List<AmbientSpark> _ambientSparks = [];

    private Vector2 _center;
    private Vector2 _feetLocal;
    private Vector2 _torsoLocal;
    private Vector2 _groundLocal;
    private bool _firstPlay;
    private float _totalSeconds;

    private Node2D? _backRoot;
    private Sprite2D? _backGlow;
    private Sprite2D? _groundGlow;
    private Line2D? _groundRing;
    private Line2D? _ribbonGlow;
    private Line2D? _ribbonBody;
    private Line2D? _tailGlow;
    private Line2D? _tailBody;
    private Node2D? _rollRoot;
    private Sprite2D? _rollBody;
    private Sprite2D? _rollBloom;
    private Sprite2D? _protectFlash;
    private Node2D? _healRoot;
    private Sprite2D? _healGlow;
    private Sprite2D? _healCross;

    private float _elapsed;
    private float _protectAt = -1f;
    private float _healAt = -1f;
    private bool _protected;
    private bool _healed;
    private bool _freed;

    public static JiJiuXunLianVfx Create(Vector2 center, Vector2 feet, bool firstPlay)
    {
        Vector2 feetLocal = feet - center;
        return new JiJiuXunLianVfx
        {
            _center = center,
            _feetLocal = feetLocal,
            _torsoLocal = feetLocal + TorsoOffset,
            _groundLocal = feetLocal + GroundOffset,
            _firstPlay = firstPlay,
            _totalSeconds = firstPlay ? FirstPlayTotalSeconds : RepeatTotalSeconds,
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
        BuildGround();
        BuildRibbons();
        BuildBandageRoll();
        BuildPulseRings();
        BuildProtectFlash();
        BuildHealingCross();
        BuildHealMotes();
        BuildAmbientSparks();
        ApplyTimeline();
    }

    public override void _ExitTree()
    {
        _freed = true;
        FreeBackLayer();
    }

    /// <summary>The bandage is fixed: protection flash and two outward rings start on this frame.</summary>
    public void Protect()
    {
        if (_protected || _freed) return;
        _protected = true;
        _protectAt = _elapsed;
    }

    /// <summary>First-play healing: cross, leaves and rising restorative lights start together.</summary>
    public void Heal()
    {
        if (!_firstPlay || _healed || _freed) return;
        _healed = true;
        _healAt = _elapsed;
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
        float fade = JiJiuXunLianArt.SmoothStep((t - (_totalSeconds - FadeSeconds)) / FadeSeconds);
        float masterAlpha = 1f - fade;
        Modulate = new Color(1f, 1f, 1f, masterAlpha);
        if (_backRoot != null && GodotObject.IsInstanceValid(_backRoot))
        {
            _backRoot.Modulate = new Color(1f, 1f, 1f, masterAlpha);
        }

        float sinceProtect = _protected ? Mathf.Max(t - _protectAt, 0f) : -1f;
        float sinceHeal = _healed ? Mathf.Max(t - _healAt, 0f) : -1f;
        float protectPulse = sinceProtect >= 0f ? Mathf.Exp(-sinceProtect * 5.0f) : 0f;
        float healPulse = sinceHeal >= 0f ? Mathf.Exp(-sinceHeal * 3.8f) : 0f;

        ApplyBackLayer(t, protectPulse, healPulse);
        ApplyGround(t, protectPulse);
        ApplyBandage(t);
        ApplyPulseRings(t);
        ApplyProtectFlash(sinceProtect);
        ApplyHealingCross(t, sinceHeal, healPulse);
        ApplyHealMotes(sinceHeal);
        ApplyAmbientSparks(t, protectPulse);
    }

    private void BuildBackLayer()
    {
        var room = NCombatRoom.Instance;
        if (room == null) return;

        var root = new Node2D { Name = "JiJiuXunLianBackLayer" };
        room.BackCombatVfxContainer.AddChildSafely(root);
        root.GlobalPosition = _center;
        _backRoot = root;

        var glow = JiJiuXunLianArt.Load(JiJiuXunLianArt.GlowPath);
        if (glow == null) return;
        float scale = 470f / glow.GetWidth();
        _backGlow = new Sprite2D
        {
            Texture = glow,
            Material = JiJiuXunLianArt.Additive(),
            Position = _torsoLocal,
            Scale = new Vector2(scale, scale * 1.12f),
            Modulate = new Color(0.32f, 1f, 0.56f, 0f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        root.AddChild(_backGlow);
    }

    private void ApplyBackLayer(float t, float protectPulse, float healPulse)
    {
        if (_backGlow == null) return;
        float open = JiJiuXunLianArt.SmoothStep(t / 0.42f);
        float alpha = open * (0.15f + 0.16f * protectPulse + 0.20f * healPulse);
        _backGlow.Modulate = new Color(0.32f, 1f, 0.56f, Mathf.Clamp(alpha, 0f, 0.55f));
        float baseScale = 470f / _backGlow.Texture!.GetWidth();
        float pulse = 1f + 0.07f * protectPulse + 0.10f * healPulse;
        _backGlow.Scale = new Vector2(baseScale * pulse, baseScale * 1.12f * pulse);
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

    private void BuildGround()
    {
        var glow = JiJiuXunLianArt.Load(JiJiuXunLianArt.GlowPath);
        if (glow != null)
        {
            float scale = 360f / glow.GetWidth();
            _groundGlow = new Sprite2D
            {
                Texture = glow,
                Material = JiJiuXunLianArt.Additive(),
                Position = _groundLocal,
                Scale = new Vector2(scale, scale * 0.28f),
                Modulate = new Color(0.38f, 1f, 0.58f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(_groundGlow);
        }

        var points = new Vector2[RingSegments];
        for (int i = 0; i < RingSegments; i++)
        {
            float angle = Mathf.Tau * i / RingSegments;
            points[i] = new Vector2(Mathf.Cos(angle) * 172f, Mathf.Sin(angle) * 44f);
        }
        _groundRing = new Line2D
        {
            Points = points,
            Closed = true,
            Width = 3.5f,
            DefaultColor = new Color(0.60f, 1f, 0.72f),
            Material = JiJiuXunLianArt.Additive(),
            Position = _groundLocal,
            Scale = Vector2.One * 0.25f,
            Modulate = new Color(1f, 1f, 1f, 0f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        AddChild(_groundRing);
    }

    private void ApplyGround(float t, float protectPulse)
    {
        float open = JiJiuXunLianArt.EaseOutCubic(t / 0.52f);
        if (_groundGlow != null)
        {
            float alpha = open * (0.13f + 0.18f * protectPulse);
            _groundGlow.Modulate = new Color(0.38f, 1f, 0.58f, Mathf.Clamp(alpha, 0f, 0.40f));
        }
        if (_groundRing != null)
        {
            _groundRing.Scale = Vector2.One * Mathf.Lerp(0.25f, 1f, open);
            _groundRing.Modulate = new Color(1f, 1f, 1f, open * (0.34f + 0.28f * protectPulse));
        }
    }

    private void BuildRibbons()
    {
        _ribbonGlow = MakeRibbonLine(24f, new Color(0.40f, 1f, 0.64f), JiJiuXunLianArt.Additive(), 0f);
        _ribbonBody = MakeRibbonLine(13f, new Color(0.96f, 1f, 0.97f), null, 0f);
        _tailGlow = MakeRibbonLine(20f, new Color(0.40f, 1f, 0.64f), JiJiuXunLianArt.Additive(), 0f);
        _tailBody = MakeRibbonLine(11f, new Color(0.96f, 1f, 0.97f), null, 0f);
    }

    private Line2D MakeRibbonLine(float width, Color tint, Material? material, float alpha)
    {
        var line = new Line2D
        {
            Width = width,
            DefaultColor = new Color(tint.R, tint.G, tint.B, alpha),
            Material = material,
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            Antialiased = true,
        };
        AddChild(line);
        return line;
    }

    private static Vector2 RibbonPoint(float u)
    {
        float angle = -0.65f + u * Mathf.Tau * 1.42f;
        return new Vector2(
            Mathf.Cos(angle) * 112f,
            (u - 0.5f) * 152f + Mathf.Sin(angle) * 42f);
    }

    private void ApplyBandage(float t)
    {
        float wrap = JiJiuXunLianArt.EaseOutCubic(t / ProtectSeconds);
        int visibleSegments = Mathf.Clamp(Mathf.CeilToInt(wrap * RibbonSegments), 0, RibbonSegments);
        if (visibleSegments >= 2)
        {
            var points = new Vector2[visibleSegments];
            for (int i = 0; i < visibleSegments; i++)
            {
                float u = i / (float)RibbonSegments;
                points[i] = _torsoLocal + RibbonPoint(u);
            }
            if (_ribbonGlow != null) _ribbonGlow.Points = points;
            if (_ribbonBody != null) _ribbonBody.Points = points;
        }

        float ribbonAlpha = JiJiuXunLianArt.SmoothStep(t / 0.08f);
        if (_ribbonGlow != null)
        {
            _ribbonGlow.DefaultColor = new Color(0.40f, 1f, 0.64f, ribbonAlpha * 0.24f);
        }
        if (_ribbonBody != null)
        {
            _ribbonBody.DefaultColor = new Color(0.96f, 1f, 0.97f, ribbonAlpha * 0.94f);
        }

        float angle = -0.9f + wrap * (Mathf.Tau + 1.0f);
        float radiusX = Mathf.Lerp(184f, 116f, wrap);
        float radiusY = Mathf.Lerp(76f, 46f, wrap);
        Vector2 rollPosition = _torsoLocal + new Vector2(Mathf.Cos(angle) * radiusX, Mathf.Sin(angle) * radiusY);
        if (_rollRoot != null)
        {
            float appear = JiJiuXunLianArt.SmoothStep(t / 0.10f);
            float settle = 1f - JiJiuXunLianArt.SmoothStep((t - ProtectSeconds) / 0.17f);
            float grow = Mathf.Lerp(0.52f, 1f, JiJiuXunLianArt.SmoothStep(t / 0.22f));
            _rollRoot.Position = rollPosition;
            _rollRoot.Rotation = -0.28f + t * 5.6f;
            _rollRoot.Scale = Vector2.One * grow * Mathf.Lerp(1f, 0.65f, JiJiuXunLianArt.SmoothStep((t - ProtectSeconds) / 0.17f));
            _rollRoot.Modulate = new Color(1f, 1f, 1f, appear * settle);
        }

        bool tailVisible = t > 0.035f && t < ProtectSeconds + 0.06f && visibleSegments >= 2;
        if (_tailBody != null) _tailBody.Visible = tailVisible;
        if (_tailGlow != null) _tailGlow.Visible = tailVisible;
        if (tailVisible)
        {
            Vector2 end = _torsoLocal + RibbonPoint(Mathf.Min(wrap, 1f));
            Vector2 control = (rollPosition + end) * 0.5f + new Vector2(0f, 46f);
            var points = new Vector2[TailSegments];
            for (int i = 0; i < TailSegments; i++)
            {
                float u = i / (float)(TailSegments - 1);
                float v = 1f - u;
                points[i] = v * v * rollPosition + 2f * v * u * control + u * u * end;
            }
            float tailAlpha = JiJiuXunLianArt.SmoothStep(t / 0.09f) * (1f - JiJiuXunLianArt.SmoothStep((t - ProtectSeconds) / 0.06f));
            if (_tailBody != null)
            {
                _tailBody.Points = points;
                _tailBody.DefaultColor = new Color(0.96f, 1f, 0.97f, tailAlpha * 0.94f);
            }
            if (_tailGlow != null)
            {
                _tailGlow.Points = points;
                _tailGlow.DefaultColor = new Color(0.40f, 1f, 0.64f, tailAlpha * 0.25f);
            }
        }
    }

    private void BuildBandageRoll()
    {
        var body = JiJiuXunLianArt.Load(JiJiuXunLianArt.BandagePath);
        if (body == null) return;
        _rollRoot = new Node2D { Modulate = new Color(1f, 1f, 1f, 0f) };
        AddChild(_rollRoot);

        var bloom = JiJiuXunLianArt.Load(JiJiuXunLianArt.BandageBloomPath);
        if (bloom != null)
        {
            _rollBloom = new Sprite2D
            {
                Texture = bloom,
                Material = JiJiuXunLianArt.Additive(),
                Scale = Vector2.One * (RollWidth * 1.15f / bloom.GetWidth()),
                Modulate = new Color(0.48f, 1f, 0.66f, 0.48f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            _rollRoot.AddChild(_rollBloom);
        }

        _rollBody = new Sprite2D
        {
            Texture = body,
            Scale = Vector2.One * (RollWidth / body.GetWidth()),
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        };
        _rollRoot.AddChild(_rollBody);
    }

    private void BuildPulseRings()
    {
        AddPulseRing(new Color(0.91f, 1f, 0.92f), 6.0f, 0f, 0.48f, 0.45f, 1.10f, 0.82f, false);
        AddPulseRing(new Color(0.35f, 1f, 0.60f), 4.0f, 0.08f, 0.54f, 0.62f, 1.32f, 0.66f, false);
        if (_firstPlay)
        {
            AddPulseRing(new Color(0.52f, 1f, 0.66f), 5.0f, 0f, 0.60f, 0.36f, 1.18f, 0.74f, true);
        }
    }

    private void AddPulseRing(Color tint, float width, float delay, float duration, float fromScale, float toScale, float peakAlpha, bool healing)
    {
        var points = new Vector2[RingSegments];
        for (int i = 0; i < RingSegments; i++)
        {
            float angle = Mathf.Tau * i / RingSegments;
            points[i] = new Vector2(Mathf.Cos(angle) * 158f, Mathf.Sin(angle) * 178f);
        }
        var line = new Line2D
        {
            Points = points,
            Closed = true,
            Width = width,
            DefaultColor = tint,
            Material = JiJiuXunLianArt.Additive(),
            Position = _torsoLocal,
            Scale = Vector2.One * fromScale,
            Modulate = new Color(1f, 1f, 1f, 0f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        AddChild(line);
        _pulseRings.Add(new PulseRing
        {
            Line = line,
            Tint = tint,
            Width = width,
            Delay = delay,
            Duration = duration,
            FromScale = fromScale,
            ToScale = toScale,
            PeakAlpha = peakAlpha,
            Healing = healing,
        });
    }

    private void ApplyPulseRings(float t)
    {
        foreach (var ring in _pulseRings)
        {
            float start = ring.Healing
                ? (_healed ? _healAt + ring.Delay : float.PositiveInfinity)
                : (_protected ? _protectAt + ring.Delay : float.PositiveInfinity);
            float u = (t - start) / ring.Duration;
            if (float.IsInfinity(start) || u <= 0f || u >= 1f)
            {
                ring.Line.Modulate = new Color(1f, 1f, 1f, 0f);
                continue;
            }
            ring.Line.Scale = Vector2.One * Mathf.Lerp(ring.FromScale, ring.ToScale, JiJiuXunLianArt.EaseOutCubic(u));
            ring.Line.Width = ring.Width * Mathf.Lerp(1f, 0.32f, u);
            float alpha = JiJiuXunLianArt.SmoothStep(u / 0.08f) * (1f - JiJiuXunLianArt.SmoothStep((u - 0.25f) / 0.75f));
            ring.Line.Modulate = new Color(1f, 1f, 1f, alpha * ring.PeakAlpha);
        }
    }

    private void BuildProtectFlash()
    {
        var glow = JiJiuXunLianArt.Load(JiJiuXunLianArt.GlowPath);
        if (glow == null) return;
        _protectFlash = new Sprite2D
        {
            Texture = glow,
            Material = JiJiuXunLianArt.Additive(),
            Position = _torsoLocal,
            Modulate = new Color(0.80f, 1f, 0.85f, 0f),
            Visible = false,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(_protectFlash);
    }

    private void ApplyProtectFlash(float sinceProtect)
    {
        if (_protectFlash == null) return;
        if (!_protected || sinceProtect < 0f || sinceProtect > 0.34f)
        {
            _protectFlash.Visible = false;
            return;
        }
        float u = sinceProtect / 0.34f;
        float scale = 390f / _protectFlash.Texture!.GetWidth() * Mathf.Lerp(0.45f, 1.1f, JiJiuXunLianArt.EaseOutCubic(u));
        float alpha = JiJiuXunLianArt.SmoothStep(u / 0.08f) * (1f - JiJiuXunLianArt.SmoothStep((u - 0.12f) / 0.88f));
        _protectFlash.Visible = true;
        _protectFlash.Scale = new Vector2(scale, scale * 1.08f);
        _protectFlash.Modulate = new Color(0.80f, 1f, 0.85f, alpha * 0.48f);
    }

    private void BuildHealingCross()
    {
        if (!_firstPlay) return;
        _healRoot = new Node2D
        {
            Position = _torsoLocal + new Vector2(0f, -46f),
            Modulate = new Color(1f, 1f, 1f, 0f),
            Visible = false,
        };
        AddChild(_healRoot);

        var glow = JiJiuXunLianArt.Load(JiJiuXunLianArt.GlowPath);
        if (glow != null)
        {
            _healGlow = new Sprite2D
            {
                Texture = glow,
                Material = JiJiuXunLianArt.Additive(),
                Scale = Vector2.One * (230f / glow.GetWidth()),
                Modulate = new Color(0.34f, 1f, 0.52f, 0.52f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            _healRoot.AddChild(_healGlow);
        }

        var cross = JiJiuXunLianArt.Load(JiJiuXunLianArt.HealCrossPath);
        if (cross != null)
        {
            _healCross = new Sprite2D
            {
                Texture = cross,
                Scale = Vector2.One * (94f / cross.GetWidth()),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            _healRoot.AddChild(_healCross);
        }
    }

    private void ApplyHealingCross(float t, float sinceHeal, float healPulse)
    {
        if (_healRoot == null) return;
        if (!_healed || sinceHeal < 0f)
        {
            _healRoot.Visible = false;
            return;
        }
        float open = JiJiuXunLianArt.EaseOutCubic(sinceHeal / 0.25f);
        float disappear = 1f - JiJiuXunLianArt.SmoothStep((sinceHeal - 0.52f) / 0.28f);
        _healRoot.Visible = true;
        _healRoot.Position = _torsoLocal + new Vector2(0f, -46f - 24f * JiJiuXunLianArt.EaseOutQuad(sinceHeal / 0.80f));
        _healRoot.Scale = Vector2.One * Mathf.Lerp(0.28f, 1f, open) * (1f + 0.08f * healPulse);
        _healRoot.Rotation = (1f - open) * -0.35f;
        _healRoot.Modulate = new Color(1f, 1f, 1f, disappear);
    }

    private void BuildHealMotes()
    {
        if (!_firstPlay) return;
        var glowTexture = JiJiuXunLianArt.Load(JiJiuXunLianArt.GlowPath);
        var leafTexture = JiJiuXunLianArt.Load(JiJiuXunLianArt.LeafPath);
        var sparkleTexture = JiJiuXunLianArt.Load(JiJiuXunLianArt.SparklePath);
        if (glowTexture == null || leafTexture == null || sparkleTexture == null) return;

        for (int i = 0; i < 16; i++)
        {
            bool leaf = i % 3 == 0;
            var texture = leaf ? leafTexture : sparkleTexture;
            float angle = Mathf.Tau * JiJiuXunLianArt.Hash(i, 1.7f);
            float radius = 46f + 112f * JiJiuXunLianArt.Hash(i, 2.3f);
            var mote = new Mote
            {
                Origin = _torsoLocal + new Vector2(Mathf.Cos(angle) * radius, 68f + Mathf.Sin(angle) * 36f),
                Drift = new Vector2((JiJiuXunLianArt.Hash(i, 3.1f) - 0.5f) * 120f, 0f),
                Rise = 150f + 140f * JiJiuXunLianArt.Hash(i, 4.9f),
                Delay = JiJiuXunLianArt.Hash(i, 5.3f) * 0.18f,
                Duration = 0.62f + 0.28f * JiJiuXunLianArt.Hash(i, 6.7f),
                Size = leaf ? 25f + 14f * JiJiuXunLianArt.Hash(i, 7.1f) : 18f + 18f * JiJiuXunLianArt.Hash(i, 7.1f),
                Phase = JiJiuXunLianArt.Hash(i, 8.3f) * Mathf.Tau,
                Spin = (JiJiuXunLianArt.Hash(i, 9.7f) - 0.5f) * 2.4f,
                Leaf = leaf,
                Tint = leaf ? new Color(0.70f, 1f, 0.72f) : new Color(0.60f, 1f, 0.76f),
            };
            mote.Glow = new Sprite2D
            {
                Texture = glowTexture,
                Material = JiJiuXunLianArt.Additive(),
                Visible = false,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(mote.Glow);
            mote.Sprite = new Sprite2D
            {
                Texture = texture,
                Material = leaf ? null : JiJiuXunLianArt.Additive(),
                Visible = false,
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            AddChild(mote.Sprite);
            _healMotes.Add(mote);
        }
    }

    private void ApplyHealMotes(float sinceHeal)
    {
        foreach (var mote in _healMotes)
        {
            if (!_healed || sinceHeal < mote.Delay)
            {
                mote.Sprite.Visible = false;
                mote.Glow.Visible = false;
                continue;
            }
            float u = (sinceHeal - mote.Delay) / mote.Duration;
            if (u >= 1f)
            {
                mote.Sprite.Visible = false;
                mote.Glow.Visible = false;
                continue;
            }
            float ease = JiJiuXunLianArt.EaseOutQuad(u);
            float sway = Mathf.Sin(u * Mathf.Pi * 2.2f + mote.Phase) * 16f;
            Vector2 position = mote.Origin + new Vector2(mote.Drift.X * ease + sway, -mote.Rise * ease);
            float alpha = JiJiuXunLianArt.SmoothStep(u / 0.12f) * (1f - JiJiuXunLianArt.SmoothStep((u - 0.48f) / 0.52f));
            float pop = Mathf.Lerp(0.45f, 1f, JiJiuXunLianArt.SmoothStep(u / 0.18f));

            mote.Glow.Visible = true;
            mote.Glow.Position = position;
            mote.Glow.Scale = Vector2.One * (mote.Size * 2.5f / mote.Glow.Texture!.GetWidth() * pop);
            mote.Glow.Modulate = new Color(0.32f, 1f, 0.50f, alpha * 0.38f);

            mote.Sprite.Visible = true;
            mote.Sprite.Position = position;
            float divisor = mote.Leaf ? mote.Sprite.Texture!.GetHeight() : mote.Sprite.Texture!.GetWidth();
            mote.Sprite.Scale = Vector2.One * (mote.Size / divisor * pop);
            mote.Sprite.Rotation = mote.Phase * 0.2f + mote.Spin * u;
            mote.Sprite.Modulate = new Color(mote.Tint.R, mote.Tint.G, mote.Tint.B, alpha);
        }
    }

    private void BuildAmbientSparks()
    {
        var texture = JiJiuXunLianArt.Load(JiJiuXunLianArt.SparklePath);
        if (texture == null) return;
        for (int i = 0; i < 12; i++)
        {
            float angle = Mathf.Tau * i / 12f + JiJiuXunLianArt.Hash(i, 11.3f) * 0.24f;
            float radius = 128f + 58f * JiJiuXunLianArt.Hash(i, 12.1f);
            var spark = new AmbientSpark
            {
                Sprite = new Sprite2D
                {
                    Texture = texture,
                    Material = JiJiuXunLianArt.Additive(),
                    Visible = false,
                    TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
                },
                Origin = _torsoLocal + new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius * 0.88f),
                Delay = 0.06f + 0.40f * JiJiuXunLianArt.Hash(i, 13.7f),
                Size = 13f + 13f * JiJiuXunLianArt.Hash(i, 14.9f),
                Phase = JiJiuXunLianArt.Hash(i, 15.1f) * Mathf.Tau,
                Speed = 2.4f + 2.0f * JiJiuXunLianArt.Hash(i, 16.3f),
            };
            AddChild(spark.Sprite);
            _ambientSparks.Add(spark);
        }
    }

    private void ApplyAmbientSparks(float t, float protectPulse)
    {
        foreach (var spark in _ambientSparks)
        {
            float open = JiJiuXunLianArt.SmoothStep((t - spark.Delay) / 0.20f);
            if (open <= 0f)
            {
                spark.Sprite.Visible = false;
                continue;
            }
            float twinkle = 0.40f + 0.60f * (0.5f + 0.5f * Mathf.Sin(t * spark.Speed + spark.Phase));
            spark.Sprite.Visible = true;
            spark.Sprite.Position = spark.Origin + new Vector2(0f, -10f * t);
            spark.Sprite.Scale = Vector2.One * (spark.Size / spark.Sprite.Texture!.GetWidth() * (0.82f + 0.28f * protectPulse));
            spark.Sprite.Rotation = spark.Phase + t * 0.30f;
            spark.Sprite.Modulate = new Color(0.64f, 1f, 0.74f, open * twinkle * 0.70f);
        }
    }
}
