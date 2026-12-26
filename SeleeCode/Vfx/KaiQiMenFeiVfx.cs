using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Visual timeline of 「开启门扉」. A metal oval gate opens from a vertical slit behind the enemy
/// row; three dark star-spirals turn inside it. On <see cref="Impact"/>, ink tendrils shoot out
/// along individual curved paths and cyan coordinate brackets lock onto every enemy. 叠加 adds a
/// violet echo bracket and a second oval door pulse. No flowers, water, blades or horizontal waves.
/// All dimensions are fixed; target positions are used only as anchors.
/// </summary>
public partial class KaiQiMenFeiVfx : Node2D
{
    public const float OpenSeconds = 0.56f;
    public const float TotalSeconds = 1.56f;

    private const float FadeStartSeconds = 1.16f;
    private const float PortalHeight = 470f;
    private const int SpiralSegments = 72;
    private const int TendrilSegments = 30;

    private sealed class Tendril
    {
        public Line2D Glow = null!;
        public Line2D Body = null!;
        public Line2D Edge = null!;
        public Vector2 Start;
        public Vector2 Control;
        public Vector2 End;
        public float Delay;
        public float Phase;
    }

    private sealed class Seal
    {
        public Node2D Root = null!;
        public Sprite2D? Flash;
        public Vector2 Target;
        public float Delay;
        public Color Tint;
        public bool Echo;
    }

    private sealed class Mote
    {
        public Sprite2D Sprite = null!;
        public Vector2 Origin;
        public Vector2 Drift;
        public float Delay;
        public float Size;
        public float Phase;
        public Color Tint;
    }

    private readonly List<Tendril> _tendrils = [];
    private readonly List<Seal> _seals = [];
    private readonly List<Mote> _motes = [];
    private readonly List<Line2D> _spirals = [];

    private Vector2 _center;
    private Vector2[] _targets = [];
    private bool _empowered;

    private Node2D? _backRoot;
    private Node2D? _portalRoot;
    private Node2D? _vortexRoot;
    private Sprite2D? _backGlow;
    private Sprite2D? _portalBloom;
    private Sprite2D? _portalBody;
    private Line2D? _slitGlow;
    private Line2D? _slitCore;
    private Line2D? _doorPulse;
    private Line2D? _echoPulse;
    private float _portalBaseScale = 1f;

    private float _elapsed;
    private float _impactAt = -1f;
    private bool _impacted;
    private bool _freed;

    public static KaiQiMenFeiVfx Create(Vector2 center, IReadOnlyList<Vector2> targets, bool empowered)
    {
        return new KaiQiMenFeiVfx
        {
            _center = center,
            _targets = [.. targets],
            _empowered = empowered,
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
        BuildSlit();
        BuildDoorPulses();
        BuildTendrils();
        BuildSeals();
        BuildMotes();
        ApplyTimeline();
        if (_impacted) StartImpactVisuals();
    }

    public override void _ExitTree()
    {
        _freed = true;
        if (_backRoot != null && GodotObject.IsInstanceValid(_backRoot))
        {
            _backRoot.QueueFreeSafely();
        }
        _backRoot = null;
    }

    /// <summary>Ink paths, target brackets and oval pulses all begin on the debuff frame.</summary>
    public void Impact()
    {
        if (_impacted || _freed) return;
        _impacted = true;
        _impactAt = _elapsed;
        if (IsInsideTree()) StartImpactVisuals();
    }

    private void StartImpactVisuals()
    {
        // Construction is deterministic; the per-target timeline below needs no spawned one-shot
        // nodes, so even an impact immediately before _Ready cannot leave orphan effects behind.
        ApplyTimeline();
    }

    public override void _Process(double delta)
    {
        if (_freed) return;
        _elapsed += (float)delta;
        ApplyTimeline();
    }

    private void BuildBackLayer()
    {
        var room = NCombatRoom.Instance;
        if (room == null) return;

        _backRoot = new Node2D { Name = "KaiQiMenFeiBackLayer" };
        room.BackCombatVfxContainer.AddChildSafely(_backRoot);
        _backRoot.GlobalPosition = _center;

        var glow = KaiQiMenFeiArt.Load(KaiQiMenFeiArt.GlowPath);
        if (glow != null)
        {
            _backGlow = new Sprite2D
            {
                Texture = glow,
                Material = KaiQiMenFeiArt.Additive(),
                Scale = new Vector2(540f / glow.GetWidth(), 600f / glow.GetHeight()),
                Modulate = new Color(0.10f, 0.62f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            _backRoot.AddChildSafely(_backGlow);
        }

        _portalRoot = new Node2D();
        _backRoot.AddChildSafely(_portalRoot);

        var bloom = KaiQiMenFeiArt.Load(KaiQiMenFeiArt.PortalBloomPath);
        var body = KaiQiMenFeiArt.Load(KaiQiMenFeiArt.PortalPath);
        if (body == null) return;

        _portalBaseScale = PortalHeight / body.GetHeight();
        if (bloom != null)
        {
            _portalBloom = new Sprite2D
            {
                Texture = bloom,
                Material = KaiQiMenFeiArt.Additive(),
                Scale = Vector2.One * (PortalHeight * 1.08f / bloom.GetHeight()),
                Modulate = new Color(0.30f, 0.90f, 1f, 0.58f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            _portalRoot.AddChildSafely(_portalBloom);
        }

        // Normal blending preserves the silver frame and opaque black doorway. Additive blending
        // the body would erase both the metal and the impression of a real opening into darkness.
        _portalBody = new Sprite2D
        {
            Texture = body,
            Scale = Vector2.One * _portalBaseScale,
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        };
        _portalRoot.AddChildSafely(_portalBody);

        _vortexRoot = new Node2D();
        _portalRoot.AddChildSafely(_vortexRoot);
        for (int i = 0; i < 3; i++)
        {
            var points = new Vector2[SpiralSegments];
            for (int j = 0; j < SpiralSegments; j++)
            {
                float u = j / (float)(SpiralSegments - 1);
                float radius = Mathf.Lerp(0.12f, 1f, u);
                float angle = u * Mathf.Tau * 1.32f + i * Mathf.Tau / 3f;
                points[j] = new Vector2(Mathf.Cos(angle) * 92f, Mathf.Sin(angle) * 168f) * radius;
            }
            var line = KaiQiMenFeiArt.MakeLine(
                _vortexRoot,
                new Color(0.20f + i * 0.035f, 0.52f, 1f, 0.24f - i * 0.035f),
                2.2f - i * 0.35f,
                additive: true);
            line.Points = points;
            _spirals.Add(line);
        }
    }

    private void BuildSlit()
    {
        _slitGlow = KaiQiMenFeiArt.MakeLine(this, new Color(0.10f, 0.70f, 1f, 0f), 20f, additive: true);
        _slitCore = KaiQiMenFeiArt.MakeLine(this, new Color(0.75f, 0.98f, 1f, 0f), 3f, additive: true);
        Vector2[] points = [new(0f, -188f), new(0f, 188f)];
        _slitGlow.Points = points;
        _slitCore.Points = points;
    }

    private static Vector2[] OvalPoints(float radiusX, float radiusY)
    {
        const int segments = 80;
        var points = new Vector2[segments];
        for (int i = 0; i < segments; i++)
        {
            float angle = Mathf.Tau * i / segments;
            points[i] = new Vector2(Mathf.Cos(angle) * radiusX, Mathf.Sin(angle) * radiusY);
        }
        return points;
    }

    private void BuildDoorPulses()
    {
        _doorPulse = KaiQiMenFeiArt.MakeLine(this, new Color(0.28f, 0.88f, 1f, 0f), 4f, additive: true);
        _doorPulse.Points = OvalPoints(172f, 228f);
        _doorPulse.Closed = true;
        if (_empowered)
        {
            _echoPulse = KaiQiMenFeiArt.MakeLine(this, new Color(0.64f, 0.34f, 1f, 0f), 3f, additive: true);
            _echoPulse.Points = OvalPoints(172f, 228f);
            _echoPulse.Closed = true;
        }
    }

    private void BuildTendrils()
    {
        for (int targetIndex = 0; targetIndex < _targets.Length; targetIndex++)
        {
            Vector2 target = _targets[targetIndex] - _center;
            for (int strand = 0; strand < 2; strand++)
            {
                int index = targetIndex * 2 + strand;
                float side = (index % 2 == 0 ? -1f : 1f);
                Vector2 start = new(side * (28f + strand * 16f), -36f + strand * 72f);
                Vector2 end = target + new Vector2((strand - 0.5f) * 16f, (strand - 0.5f) * 20f);
                Vector2 delta = end - start;
                Vector2 normal = delta.Normalized().Orthogonal();
                Vector2 control = (start + end) * 0.5f + normal * side * Mathf.Min(130f, delta.Length() * 0.24f);

                var tendril = new Tendril
                {
                    Start = start,
                    Control = control,
                    End = end,
                    Delay = targetIndex * 0.025f + strand * 0.035f,
                    Phase = index * 1.71f,
                    Glow = KaiQiMenFeiArt.MakeLine(this, new Color(0.28f, 0.12f, 0.52f, 0f), 17f),
                    Body = KaiQiMenFeiArt.MakeLine(this, new Color(0.012f, 0.008f, 0.028f, 0f), 10f),
                    Edge = KaiQiMenFeiArt.MakeLine(this, new Color(0.16f, 0.64f, 0.94f, 0f), 1.6f, additive: true),
                };
                _tendrils.Add(tendril);
            }
        }
    }

    private static Node2D MakeBracket(Node parent, Color tint)
    {
        var root = new Node2D { Modulate = new Color(1f, 1f, 1f, 0f) };
        parent.AddChildSafely(root);
        const float x = 48f;
        const float y = 66f;
        const float arm = 22f;
        Vector2[][] corners =
        [
            [new(-x, -y + arm), new(-x, -y), new(-x + arm, -y)],
            [new(x - arm, -y), new(x, -y), new(x, -y + arm)],
            [new(x, y - arm), new(x, y), new(x - arm, y)],
            [new(-x + arm, y), new(-x, y), new(-x, y - arm)],
        ];
        foreach (var points in corners)
        {
            var line = KaiQiMenFeiArt.MakeLine(root, tint, 3.2f, additive: true);
            line.Points = points;
        }
        var diamond = KaiQiMenFeiArt.MakeLine(root, tint, 2.4f, additive: true);
        diamond.Points = [new(0f, -25f), new(13f, 0f), new(0f, 25f), new(-13f, 0f)];
        diamond.Closed = true;
        var slit = KaiQiMenFeiArt.MakeLine(root, new Color(0.86f, 0.98f, 1f, tint.A), 2.2f, additive: true);
        slit.Points = [new(0f, -17f), new(0f, 17f)];
        return root;
    }

    private void BuildSeals()
    {
        var glow = KaiQiMenFeiArt.Load(KaiQiMenFeiArt.GlowPath);
        for (int i = 0; i < _targets.Length; i++)
        {
            AddSeal(_targets[i] - _center, i * 0.025f, KaiQiMenFeiArt.Cyan, echo: false, glow);
            if (_empowered)
            {
                AddSeal(_targets[i] - _center, 0.13f + i * 0.025f, KaiQiMenFeiArt.Violet, echo: true, glow);
            }
        }
    }

    private void AddSeal(Vector2 target, float delay, Color tint, bool echo, Texture2D? glow)
    {
        var root = MakeBracket(this, tint);
        root.Position = target;
        Sprite2D? flash = null;
        if (glow != null)
        {
            flash = new Sprite2D
            {
                Texture = glow,
                Material = KaiQiMenFeiArt.Additive(),
                Scale = Vector2.One * (155f / glow.GetWidth()),
                Modulate = new Color(tint.R, tint.G, tint.B, 0f),
            };
            root.AddChildSafely(flash);
        }
        _seals.Add(new Seal { Root = root, Flash = flash, Target = target, Delay = delay, Tint = tint, Echo = echo });
    }

    private void BuildMotes()
    {
        var sparkle = KaiQiMenFeiArt.Load(KaiQiMenFeiArt.SparklePath);
        if (sparkle == null) return;
        for (int i = 0; i < 14; i++)
        {
            float angle = Mathf.Tau * i / 14f + 0.23f;
            var sprite = new Sprite2D
            {
                Texture = sparkle,
                Material = KaiQiMenFeiArt.Additive(),
                Modulate = new Color(1f, 1f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            this.AddChildSafely(sprite);
            _motes.Add(new Mote
            {
                Sprite = sprite,
                Origin = new Vector2(Mathf.Cos(angle) * 178f, Mathf.Sin(angle) * 230f),
                Drift = new Vector2(Mathf.Cos(angle + 0.8f) * 46f, -42f - (i % 3) * 15f),
                Delay = (i % 5) * 0.035f,
                Size = 10f + (i % 4) * 3f,
                Phase = i * 0.83f,
                Tint = _empowered && i % 3 == 0 ? KaiQiMenFeiArt.Violet : KaiQiMenFeiArt.PaleCyan,
            });
        }
    }

    private void ApplyTimeline()
    {
        float t = _elapsed;
        float master = 1f - KaiQiMenFeiArt.SmoothStep((t - FadeStartSeconds) / (TotalSeconds - FadeStartSeconds));
        Modulate = new Color(1f, 1f, 1f, master);
        if (_backRoot != null && GodotObject.IsInstanceValid(_backRoot))
        {
            _backRoot.Modulate = new Color(1f, 1f, 1f, master);
        }

        float open = KaiQiMenFeiArt.EaseOutCubic(t / OpenSeconds);
        float appear = KaiQiMenFeiArt.SmoothStep(t / 0.10f);
        if (_portalRoot != null)
        {
            _portalRoot.Scale = new Vector2(Mathf.Lerp(0.025f, 1f, open), Mathf.Lerp(0.86f, 1f, open));
            _portalRoot.Modulate = new Color(1f, 1f, 1f, appear);
        }
        if (_backGlow != null)
        {
            _backGlow.Modulate = new Color(0.10f, 0.62f, 1f, appear * (0.12f + open * 0.13f));
        }
        if (_slitGlow != null)
        {
            float slitAlpha = KaiQiMenFeiArt.SmoothStep(t / 0.055f) * (1f - KaiQiMenFeiArt.SmoothStep((t - OpenSeconds) / 0.14f));
            _slitGlow.Modulate = new Color(1f, 1f, 1f, slitAlpha * 0.72f);
            _slitGlow.Scale = new Vector2(1f, Mathf.Lerp(0.10f, 1f, open));
        }
        if (_slitCore != null)
        {
            float slitAlpha = KaiQiMenFeiArt.SmoothStep(t / 0.035f) * (1f - KaiQiMenFeiArt.SmoothStep((t - OpenSeconds) / 0.10f));
            _slitCore.Modulate = new Color(1f, 1f, 1f, slitAlpha);
            _slitCore.Scale = new Vector2(1f, Mathf.Lerp(0.10f, 1f, open));
        }
        if (_vortexRoot != null)
        {
            _vortexRoot.Rotation = -t * 0.42f;
            _vortexRoot.Scale = new Vector2(1f + 0.035f * Mathf.Sin(t * 4.1f), 1f + 0.025f * Mathf.Cos(t * 3.7f));
        }
        for (int i = 0; i < _spirals.Count; i++)
        {
            _spirals[i].Rotation = (i - 1) * t * 0.18f;
        }

        float sinceImpact = _impacted ? Mathf.Max(t - _impactAt, 0f) : -1f;
        ApplyDoorPulse(_doorPulse, sinceImpact, 0f, KaiQiMenFeiArt.Cyan);
        ApplyDoorPulse(_echoPulse, sinceImpact, 0.13f, KaiQiMenFeiArt.Violet);
        ApplyTendrils(sinceImpact);
        ApplySeals(_seals, sinceImpact);
        ApplyMotes(_motes, t, sinceImpact);
    }

    private static void ApplyDoorPulse(Line2D? line, float sinceImpact, float delay, Color tint)
    {
        if (line == null) return;
        float u = (sinceImpact - delay) / 0.52f;
        if (u <= 0f || u >= 1f)
        {
            line.Modulate = new Color(1f, 1f, 1f, 0f);
            return;
        }
        float eased = KaiQiMenFeiArt.EaseOutCubic(u);
        line.Scale = new Vector2(Mathf.Lerp(0.90f, 1.35f, eased), Mathf.Lerp(0.90f, 1.35f, eased));
        line.Width = Mathf.Lerp(4.5f, 0.8f, u);
        line.Modulate = new Color(tint.R, tint.G, tint.B, (1f - u) * 0.72f);
    }

    private static void ApplyTendrilLine(Line2D line, Vector2[] points, Color tint, float alpha)
    {
        line.Points = points;
        line.Modulate = new Color(1f, 1f, 1f, alpha);
        line.DefaultColor = new Color(tint.R, tint.G, tint.B, 1f);
    }

    private void ApplyTendrils(float sinceImpact)
    {
        foreach (var tendril in _tendrils)
        {
            float u = KaiQiMenFeiArt.SmoothStep((sinceImpact - tendril.Delay) / 0.19f);
            float settle = 1f - KaiQiMenFeiArt.SmoothStep((sinceImpact - 0.52f - tendril.Delay) / 0.43f);
            if (u <= 0.002f || settle <= 0f)
            {
                tendril.Glow.Points = [];
                tendril.Body.Points = [];
                tendril.Edge.Points = [];
                continue;
            }

            var bodyPoints = new Vector2[TendrilSegments];
            var edgePoints = new Vector2[TendrilSegments];
            Vector2 direction = (tendril.End - tendril.Start).Normalized();
            Vector2 normal = direction.Orthogonal();
            for (int i = 0; i < TendrilSegments; i++)
            {
                float p = i / (float)(TendrilSegments - 1) * u;
                Vector2 point = KaiQiMenFeiArt.Bezier(tendril.Start, tendril.Control, tendril.End, p);
                float wiggle = Mathf.Sin(p * 13f + tendril.Phase + sinceImpact * 7f) * 9f * Mathf.Sin(p * Mathf.Pi);
                bodyPoints[i] = point + normal * wiggle;
                edgePoints[i] = point + normal * (wiggle - 5f);
            }
            ApplyTendrilLine(tendril.Glow, bodyPoints, new Color(0.28f, 0.12f, 0.52f), settle * 0.72f);
            ApplyTendrilLine(tendril.Body, bodyPoints, KaiQiMenFeiArt.Ink, settle * 0.98f);
            ApplyTendrilLine(tendril.Edge, edgePoints, _empowered ? KaiQiMenFeiArt.Violet : KaiQiMenFeiArt.Cyan, settle * 0.60f);
        }
    }

    private static void ApplySeals(List<Seal> seals, float sinceImpact)
    {
        foreach (var seal in seals)
        {
            float u = sinceImpact - seal.Delay;
            if (u <= 0f)
            {
                seal.Root.Modulate = new Color(1f, 1f, 1f, 0f);
                continue;
            }
            float enter = KaiQiMenFeiArt.EaseOutCubic(u / 0.16f);
            float hold = 1f - KaiQiMenFeiArt.SmoothStep((u - (seal.Echo ? 0.36f : 0.52f)) / 0.38f);
            float scale = seal.Echo
                ? Mathf.Lerp(1.58f, 1.12f, enter)
                : Mathf.Lerp(1.42f, 1f, enter);
            seal.Root.Scale = Vector2.One * scale;
            seal.Root.Modulate = new Color(1f, 1f, 1f, enter * hold * (seal.Echo ? 0.74f : 0.94f));
            if (seal.Flash != null)
            {
                float flash = Mathf.Exp(-u * 8.5f);
                seal.Flash.Modulate = new Color(seal.Tint.R, seal.Tint.G, seal.Tint.B, flash * 0.48f);
                seal.Flash.Scale = Vector2.One * (Mathf.Lerp(0.35f, 1.25f, enter));
            }
        }
    }

    private static void ApplyMotes(List<Mote> motes, float t, float sinceImpact)
    {
        foreach (var mote in motes)
        {
            float u = (sinceImpact - mote.Delay) / 0.68f;
            if (u <= 0f || u >= 1f)
            {
                mote.Sprite.Modulate = new Color(1f, 1f, 1f, 0f);
                continue;
            }
            mote.Sprite.Position = mote.Origin + mote.Drift * KaiQiMenFeiArt.EaseOutCubic(u);
            mote.Sprite.Rotation = mote.Phase + t * 0.7f;
            mote.Sprite.Scale = Vector2.One * (mote.Size / mote.Sprite.Texture.GetWidth() * (0.65f + 0.35f * Mathf.Sin(u * Mathf.Pi)));
            mote.Sprite.Modulate = new Color(mote.Tint.R, mote.Tint.G, mote.Tint.B, Mathf.Sin(u * Mathf.Pi) * 0.82f);
        }
    }
}
