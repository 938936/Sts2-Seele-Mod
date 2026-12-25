using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Visual timeline of 「量子化」.
///
/// 0.00–0.312s: three tilted orbital light trails (atom-like ellipses with comet arcs and square
///              qubit "electrons") assemble and spin around the caster while square qubits snap
///              into a ring, pixel dust rises from her feet and two misaligned hex outlines (cyan
///              and violet) rotate into alignment — the quantum state superposing.
/// 0.312s      : <see cref="Impact"/> snaps the lattice shut: the orbits kick outward, a crystalline
///               hex shield flashes open, a shock ring expands and a burst of square qubits flies out.
/// 0.312–0.78s : the shield holds for a beat, then dissolves with the orbital trails and qubit ring
///               until everything is gone at <see cref="TotalSeconds"/>.
///
/// The card calls <see cref="Impact"/> on the same frame it gains Block and Quantum Superposition.
/// The node lives under the presentation director, which frees it (and the back-layer orbit root)
/// on completion or interruption.
/// </summary>
public partial class LiangZiHuaVfx : Node2D
{
    public const float ImpactSeconds = 0.312f;
    public const float TotalSeconds = 0.78f;

    // Timeline constants below are authored for the 0.6x-shortened run; particle speeds/damps are
    // scaled by 1/0.6 so each burst covers the same distance within its shorter lifetime.
    private const float MotionScale = 1f / 0.6f;

    private const string QubitPath = MainFile.ResPath + "/images/scenes/vfx/liang_zi_hua_qubit.png";
    private const string QubitHollowPath = MainFile.ResPath + "/images/scenes/vfx/liang_zi_hua_qubit_hollow.png";
    private const string AuraPath = MainFile.ResPath + "/images/scenes/vfx/liang_zi_aura.png";

    // Fixed effect sizes: nothing scales with the caster's hitbox or any enemy.
    private const float BackGlowWidth = 780f;
    private const float LatticeOffsetY = -18f;
    private const float QubitRingRadius = 138f;
    private const float HexRadius = 132f;

    private const int QubitCount = 26;

    private sealed class QubitCell
    {
        public Sprite2D Sprite = null!;
        public float BaseScale;
        public float Delay;
        public Color Tint;
    }

    private sealed class OrbitTrail
    {
        public float RadiusX;
        public float RadiusY;
        public float StartTilt;
        public float FinalTilt;
        public float Phase;
        public float Direction;
        public float Span;
        public float Speed;
        public float HeadScale;
        public Color Color;
        public Color CoreColor;

        public Line2D? BackTrack;
        public Line2D? FrontTrack;
        public Line2D? BackGlow;
        public Line2D? FrontGlow;
        public Line2D? BackCore;
        public Line2D? FrontCore;
        public Sprite2D? BackHead;
        public Sprite2D? FrontHead;
    }

    private readonly List<QubitCell> _qubits = [];
    private readonly List<OrbitTrail> _orbits = [];

    private Vector2 _center;
    private float _feetOffsetY;

    private Node2D? _backRoot;
    private Sprite2D? _backAura;

    private Node2D? _qubitRing;
    private Line2D? _superHexCyan;
    private Line2D? _superHexViolet;

    private Node2D? _hexRoot;
    private Line2D? _hexInner;
    private Line2D? _pulseRing;
    private Sprite2D? _flash;

    private CpuParticles2D? _dust;
    private CpuParticles2D? _burst;

    private float _elapsed;
    private float _impactElapsed;
    private bool _impacted;
    private bool _freed;

    public static LiangZiHuaVfx Create(Vector2 center, Vector2 feet)
    {
        return new LiangZiHuaVfx
        {
            _center = center,
            _feetOffsetY = feet.Y - center.Y,
        };
    }

    public override void _Ready()
    {
        GlobalPosition = _center;

        BuildBackdrop();
        BuildOrbits();
        BuildQubitRing();
        BuildSuperHexes();
        BuildHexShield();
        BuildPulseRing();
        BuildFlash();
        BuildDust();
        BuildBurst();
    }

    public override void _ExitTree()
    {
        // The back-layer aura and upper orbit halves live on the room's back container.
        if (_backRoot != null && GodotObject.IsInstanceValid(_backRoot))
        {
            _backRoot.QueueFreeSafely();
        }
        _backRoot = null;
    }

    /// <summary>Snaps the lattice shut. Called once on the frame Block and Quantum Superposition land.</summary>
    public void Impact()
    {
        if (_impacted || _freed) return;
        _impacted = true;
        _impactElapsed = 0f;

        if (_dust != null && IsInstanceValid(_dust))
        {
            _dust.Emitting = false;
        }

        if (_burst != null && IsInstanceValid(_burst))
        {
            _burst.Emitting = true;
            _burst.Restart();
        }
    }

    public override void _Process(double delta)
    {
        if (_freed) return;

        float dt = (float)delta;
        _elapsed += dt;
        if (_impacted) _impactElapsed += dt;

        float t = _elapsed;
        float ie = _impacted ? _impactElapsed : 0f;

        UpdateBackdrop(t, ie);
        UpdateOrbits(t, ie, dt);
        UpdateSuperHexes(t);
        UpdateQubitRing(t, ie);
        UpdateHexShield(ie);
        UpdatePulseRing(ie);
        UpdateFlash(ie);
    }

    // ------------------------------------------------------------------ construction

    private void BuildBackdrop()
    {
        var room = NCombatRoom.Instance;
        Node parent = this;
        if (room != null)
        {
            _backRoot = new Node2D();
            room.BackCombatVfxContainer.AddChildSafely(_backRoot);
            _backRoot.GlobalPosition = _center;
            parent = _backRoot;
        }

        var auraTexture = LoadTexture(AuraPath);
        if (auraTexture == null) return;

        float auraScale = BackGlowWidth / auraTexture.GetWidth();
        _backAura = new Sprite2D
        {
            Texture = auraTexture,
            Material = AdditiveMaterial(),
            Modulate = new Color(0.52f, 0.84f, 1f, 0f),
            Scale = Vector2.One * auraScale * 0.72f,
            Position = new Vector2(0f, -8f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        parent.AddChild(_backAura);
    }

    /// <summary>
    /// Three tilted orbital light trails. Each orbit has a faint full ellipse on the back layer,
    /// a faint lower-half track in front, a two-layer comet arc (wide glow + short bright core)
    /// split across the back/front layers at the horizontal axis, and a square qubit "electron"
    /// riding the comet head. This gives an atom-like rosette that wraps around the caster without
    /// reusing the flowing S-shaped wind ribbon of 「春风化雨」.
    /// </summary>
    private void BuildOrbits()
    {
        Node backParent = (Node?)_backRoot ?? this;
        var headTexture = LoadTexture(QubitPath);

        AddOrbit(new OrbitTrail
        {
            RadiusX = 198f,
            RadiusY = 62f,
            StartTilt = -1.15f,
            FinalTilt = -0.62f,
            Phase = 0.30f,
            Direction = 1f,
            Span = 1.75f,
            Speed = 2.0f,
            HeadScale = 0.28f,
            Color = new Color(0.56f, 0.92f, 1f),
            CoreColor = new Color(0.86f, 0.98f, 1f),
        }, backParent, headTexture);

        AddOrbit(new OrbitTrail
        {
            RadiusX = 188f,
            RadiusY = 52f,
            StartTilt = 1.05f,
            FinalTilt = 0.02f,
            Phase = 2.20f,
            Direction = -1f,
            Span = 1.55f,
            Speed = 1.7f,
            HeadScale = 0.24f,
            Color = new Color(0.82f, 0.97f, 1f),
            CoreColor = new Color(1f, 1f, 1f),
        }, backParent, headTexture);

        AddOrbit(new OrbitTrail
        {
            RadiusX = 180f,
            RadiusY = 58f,
            StartTilt = -0.25f,
            FinalTilt = 0.64f,
            Phase = 4.00f,
            Direction = 1f,
            Span = 1.65f,
            Speed = 2.3f,
            HeadScale = 0.26f,
            Color = new Color(0.70f, 0.64f, 1f),
            CoreColor = new Color(0.90f, 0.86f, 1f),
        }, backParent, headTexture);
    }

    private void AddOrbit(OrbitTrail orbit, Node backParent, Texture2D? headTexture)
    {
        orbit.BackTrack = MakeOrbitLine(orbit.Color, 1.3f, closed: true);
        backParent.AddChild(orbit.BackTrack);

        orbit.FrontTrack = MakeOrbitLine(orbit.Color, 1.5f, closed: false);
        AddChild(orbit.FrontTrack);

        orbit.BackGlow = MakeOrbitLine(orbit.Color, 7.5f, closed: false);
        backParent.AddChild(orbit.BackGlow);

        orbit.FrontGlow = MakeOrbitLine(orbit.Color, 7.5f, closed: false);
        AddChild(orbit.FrontGlow);

        orbit.BackCore = MakeOrbitLine(orbit.CoreColor, 2.2f, closed: false);
        backParent.AddChild(orbit.BackCore);

        orbit.FrontCore = MakeOrbitLine(orbit.CoreColor, 2.2f, closed: false);
        AddChild(orbit.FrontCore);

        if (headTexture != null)
        {
            orbit.BackHead = MakeHead(headTexture, orbit.CoreColor, orbit.HeadScale);
            backParent.AddChild(orbit.BackHead);

            orbit.FrontHead = MakeHead(headTexture, orbit.CoreColor, orbit.HeadScale);
            AddChild(orbit.FrontHead);
        }

        _orbits.Add(orbit);
    }

    private static Line2D MakeOrbitLine(Color color, float width, bool closed)
    {
        return new Line2D
        {
            Points = [],
            Closed = closed,
            Width = width,
            DefaultColor = color,
            Material = AdditiveMaterial(),
            Antialiased = true,
            Modulate = new Color(1f, 1f, 1f, 0f),
            Visible = false,
        };
    }

    private static Sprite2D MakeHead(Texture2D texture, Color tint, float scale)
    {
        return new Sprite2D
        {
            Texture = texture,
            Material = AdditiveMaterial(),
            Scale = Vector2.One * scale,
            Modulate = new Color(tint.R, tint.G, tint.B, 0f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            Visible = false,
        };
    }

    private void BuildQubitRing()
    {
        var solid = LoadTexture(QubitPath);
        var hollow = LoadTexture(QubitHollowPath);
        if (solid == null || hollow == null) return;

        _qubitRing = new Node2D { Position = new Vector2(0f, LatticeOffsetY) };
        AddChild(_qubitRing);

        for (int i = 0; i < QubitCount; i++)
        {
            float angle = -Mathf.Pi * 0.5f + Mathf.Tau * i / QubitCount;
            bool isHollow = i % 3 == 1;
            float radius = QubitRingRadius + ((i % 2 == 0) ? 5f : -5f);
            float baseScale = (i % 5 == 0) ? 0.34f : (isHollow ? 0.24f : 0.29f);
            Color tint = i % 4 == 2
                ? new Color(0.70f, 0.64f, 1f)
                : (i % 4 == 0 ? new Color(0.86f, 0.98f, 1f) : new Color(0.56f, 0.90f, 1f));

            var sprite = new Sprite2D
            {
                Texture = isHollow ? hollow : solid,
                Material = AdditiveMaterial(),
                Position = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius,
                Scale = Vector2.Zero,
                Modulate = new Color(tint.R, tint.G, tint.B, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            _qubitRing.AddChild(sprite);

            _qubits.Add(new QubitCell
            {
                Sprite = sprite,
                BaseScale = baseScale,
                Delay = 0.015f + 0.0081f * i,
                Tint = tint,
            });
        }
    }

    private void BuildSuperHexes()
    {
        _superHexCyan = MakeHexLine(118f, 0f, 2.4f, new Color(0.62f, 0.93f, 1f, 0.58f));
        _superHexCyan.Position = new Vector2(0f, LatticeOffsetY);
        _superHexCyan.Rotation = -0.62f;
        _superHexCyan.Scale = Vector2.One * 1.26f;
        AddChild(_superHexCyan);

        _superHexViolet = MakeHexLine(118f, Mathf.Pi / 6f, 1.9f, new Color(0.68f, 0.62f, 1f, 0.48f));
        _superHexViolet.Position = new Vector2(0f, LatticeOffsetY);
        _superHexViolet.Rotation = 0.68f;
        _superHexViolet.Scale = Vector2.One * 0.86f;
        AddChild(_superHexViolet);
    }

    private void BuildHexShield()
    {
        _hexRoot = new Node2D
        {
            Position = new Vector2(0f, LatticeOffsetY),
            Scale = Vector2.One * 1.32f,
            Rotation = -0.24f,
            Modulate = new Color(1f, 1f, 1f, 0f),
        };
        AddChild(_hexRoot);

        // Wide additive halo, crisp outer hex, slowly turning inner violet lattice.
        _hexRoot.AddChild(MakeHexLine(HexRadius, 0f, 16f, new Color(0.30f, 0.68f, 1f, 0.24f)));
        _hexRoot.AddChild(MakeHexLine(HexRadius, 0f, 5.2f, new Color(0.74f, 0.96f, 1f, 1f)));
        _hexInner = MakeHexLine(96f, Mathf.Pi / 6f, 2.4f, new Color(0.72f, 0.66f, 1f, 0.86f));
        _hexRoot.AddChild(_hexInner);

        // Six spokes from the centre to the outer vertices.
        for (int k = 0; k < 6; k++)
        {
            float angle = -Mathf.Pi * 0.5f + k * Mathf.Pi / 3f;
            var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            _hexRoot.AddChild(new Line2D
            {
                Points = [Vector2.Zero, dir * HexRadius],
                Width = 1.4f,
                DefaultColor = new Color(0.62f, 0.90f, 1f, 0.30f),
                Material = AdditiveMaterial(),
                Antialiased = true,
            });
        }

        // A square qubit sits on each outer vertex of the shield.
        var qubitTexture = LoadTexture(QubitPath);
        if (qubitTexture != null)
        {
            for (int k = 0; k < 6; k++)
            {
                float angle = -Mathf.Pi * 0.5f + k * Mathf.Pi / 3f;
                var vertex = new Sprite2D
                {
                    Texture = qubitTexture,
                    Material = AdditiveMaterial(),
                    Position = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * HexRadius,
                    Scale = Vector2.One * 0.27f,
                    Modulate = new Color(0.88f, 0.99f, 1f, 0.95f),
                    TextureFilter = CanvasItem.TextureFilterEnum.Linear,
                };
                _hexRoot.AddChild(vertex);
            }
        }
    }

    private void BuildPulseRing()
    {
        _pulseRing = new Line2D
        {
            Points = CirclePoints(128f, 72),
            Closed = true,
            Width = 6f,
            DefaultColor = new Color(0.82f, 0.97f, 1f, 1f),
            Material = AdditiveMaterial(),
            Antialiased = true,
            Position = new Vector2(0f, LatticeOffsetY),
            Scale = Vector2.One * 0.82f,
            Modulate = new Color(1f, 1f, 1f, 0f),
        };
        AddChild(_pulseRing);
    }

    private void BuildFlash()
    {
        var auraTexture = LoadTexture(AuraPath);
        if (auraTexture == null) return;

        float scale = 560f / auraTexture.GetWidth();
        _flash = new Sprite2D
        {
            Texture = auraTexture,
            Material = AdditiveMaterial(),
            Modulate = new Color(0.62f, 0.90f, 1f, 0f),
            Scale = Vector2.One * scale * 0.55f,
            Position = new Vector2(0f, -8f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(_flash);
    }

    private void BuildDust()
    {
        var qubitTexture = LoadTexture(QubitPath);
        if (qubitTexture == null) return;

        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0.80f, 0.97f, 1f, 0f));
        gradient.AddPoint(0.18f, new Color(0.88f, 0.99f, 1f, 0.85f));
        gradient.AddPoint(0.65f, new Color(0.62f, 0.72f, 1f, 0.65f));
        gradient.SetColor(1, new Color(0.55f, 0.45f, 1f, 0f));

        _dust = new CpuParticles2D
        {
            Texture = qubitTexture,
            Material = AdditiveMaterial(),
            Position = new Vector2(0f, _feetOffsetY - 12f),
            Emitting = true,
            Amount = 14,
            Lifetime = 0.33f,
            LocalCoords = true,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle,
            EmissionRectExtents = new Vector2(130f, 8f),
            Direction = new Vector2(0f, -1f),
            Spread = 24f,
            Gravity = new Vector2(0f, -25f * MotionScale),
            InitialVelocityMin = 40f * MotionScale,
            InitialVelocityMax = 110f * MotionScale,
            DampingMin = 10f * MotionScale,
            DampingMax = 30f * MotionScale,
            AngularVelocityMin = -60f * MotionScale,
            AngularVelocityMax = 60f * MotionScale,
            ScaleAmountMin = 0.06f,
            ScaleAmountMax = 0.13f,
            ColorRamp = gradient,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(_dust);
    }

    private void BuildBurst()
    {
        var qubitTexture = LoadTexture(QubitPath);
        if (qubitTexture == null) return;

        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0.92f, 0.99f, 1f, 0f));
        gradient.AddPoint(0.10f, new Color(0.95f, 0.99f, 1f, 0.95f));
        gradient.AddPoint(0.55f, new Color(0.62f, 0.86f, 1f, 0.78f));
        gradient.SetColor(1, new Color(0.60f, 0.48f, 1f, 0f));

        _burst = new CpuParticles2D
        {
            Texture = qubitTexture,
            Material = AdditiveMaterial(),
            Position = new Vector2(0f, LatticeOffsetY),
            Emitting = false,
            OneShot = true,
            Explosiveness = 0.95f,
            Amount = 20,
            Lifetime = 0.372f,
            LocalCoords = true,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 96f,
            Direction = new Vector2(0f, -1f),
            Spread = 180f,
            Gravity = new Vector2(0f, -25f * MotionScale),
            InitialVelocityMin = 110f * MotionScale,
            InitialVelocityMax = 270f * MotionScale,
            DampingMin = 70f * MotionScale,
            DampingMax = 140f * MotionScale,
            AngularVelocityMin = -120f * MotionScale,
            AngularVelocityMax = 120f * MotionScale,
            ScaleAmountMin = 0.10f,
            ScaleAmountMax = 0.24f,
            ColorRamp = gradient,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(_burst);
    }

    // ------------------------------------------------------------------ per-frame timeline

    private void UpdateBackdrop(float t, float ie)
    {
        if (_backAura == null || !IsInstanceValid(_backAura) || _backAura.Texture == null) return;

        float baseScale = BackGlowWidth / _backAura.Texture.GetWidth();
        float open = EaseOutCubic(Step(t, 0f, ImpactSeconds));
        float settle = EaseOutCubic(Step(t, ImpactSeconds, TotalSeconds - 0.048f));
        float fade = 1f - Smooth(Step(t, 0.372f, TotalSeconds - 0.072f));
        float pulse = _impacted ? 0.08f * (1f - Step(ie, 0f, 0.21f)) : 0f;
        float alpha = (0.18f * Smooth(Step(t, 0f, 0.264f)) + pulse) * fade;

        _backAura.Scale = Vector2.One * baseScale * Mathf.Lerp(0.72f, 1.0f, open) * (1f + 0.06f * settle);
        _backAura.Modulate = new Color(0.52f, 0.84f, 1f, alpha);
    }

    private void UpdateOrbits(float t, float ie, float dt)
    {
        if (_orbits.Count == 0) return;

        float assemble = EaseOutCubic(Step(t, 0f, ImpactSeconds));
        float appear = Smooth(Step(t, 0.012f, 0.144f));
        float fade = 1f - Smooth(Step(t, 0.516f, TotalSeconds));
        float impactFlash = _impacted ? 1f - Step(ie, 0f, 0.156f) : 0f;

        float orbitScale = Mathf.Lerp(0.42f, 1.0f, assemble);
        if (_impacted)
        {
            orbitScale *= 1f + 0.18f * EaseOutExpo(Step(ie, 0f, 0.168f)) + 0.08f * Smooth(Step(ie, 0.168f, 0.468f));
        }

        float trackAlpha = (0.22f + 0.10f * impactFlash) * appear * fade;
        float glowAlpha = (0.26f + 0.10f * impactFlash) * appear * fade;
        float coreAlpha = (0.95f + 0.05f * impactFlash) * appear * fade;
        float widthGain = (0.70f + 0.30f * assemble) * (1f + 0.28f * impactFlash);
        Vector2 orbitCenter = new Vector2(0f, LatticeOffsetY);

        for (int i = 0; i < _orbits.Count; i++)
        {
            var o = _orbits[i];

            float speedFactor = Mathf.Lerp(0.55f, 1f, assemble);
            if (_impacted) speedFactor *= 1f + 0.45f * (1f - Step(ie, 0f, 0.21f));
            o.Phase += o.Direction * o.Speed * speedFactor * dt * MotionScale;

            float tilt = Mathf.Lerp(o.StartTilt, o.FinalTilt, assemble) + 0.045f * Mathf.Sin(t * 1.6f * MotionScale + i * 1.9f);
            float cosT = Mathf.Cos(tilt);
            float sinT = Mathf.Sin(tilt);

            // Faint track: full ellipse on the back layer, lower half repeated in front.
            Vector2[] full = EllipsePoints(o.RadiusX * orbitScale, o.RadiusY * orbitScale, 64);
            var backTrackPts = new Vector2[full.Length];
            var frontTrackPts = new List<Vector2>(full.Length / 2 + 2);
            for (int k = 0; k < full.Length; k++)
            {
                Vector2 rel = Rotate(full[k], cosT, sinT);
                Vector2 p = orbitCenter + rel;
                backTrackPts[k] = p;
                if (rel.Y > 0f) frontTrackPts.Add(p);
            }
            SetTrack(o.BackTrack, backTrackPts, trackAlpha, 1.3f * widthGain, closed: true);
            SetTrack(o.FrontTrack, frontTrackPts, trackAlpha * 1.25f, 1.5f * widthGain, closed: false);

            // Comet: wide soft arc plus a shorter bright core, split across the caster at Y = 0.
            BuildComet(o, orbitCenter, orbitScale, cosT, sinT, o.Span, 18, glowAlpha, 7.5f * widthGain, o.BackGlow, o.FrontGlow);
            BuildComet(o, orbitCenter, orbitScale, cosT, sinT, o.Span * 0.55f, 12, coreAlpha, 2.2f * widthGain, o.BackCore, o.FrontCore);

            // Head qubit at the leading end of the comet; upper half behind, lower half in front.
            Vector2 headRel = Rotate(EllipsePoint(o.Phase, o.RadiusX * orbitScale, o.RadiusY * orbitScale), cosT, sinT);
            Vector2 headPos = orbitCenter + headRel;
            float headScale = o.HeadScale * (0.70f + 0.30f * assemble) * (1f + 0.26f * impactFlash);
            float headAlpha = Mathf.Clamp(coreAlpha, 0f, 1f);
            bool headBehind = headRel.Y <= 0f;
            UpdateHead(o.BackHead, headPos, headScale, o.CoreColor, headAlpha, headBehind);
            UpdateHead(o.FrontHead, headPos, headScale, o.CoreColor, headAlpha, !headBehind);
        }
    }

    private static void BuildComet(OrbitTrail orbit, Vector2 center, float scale, float cosT, float sinT, float span, int segments, float alpha, float width, Line2D? back, Line2D? front)
    {
        var backPts = new List<Vector2>(segments + 1);
        var frontPts = new List<Vector2>(segments + 1);

        for (int s = 0; s <= segments; s++)
        {
            float u = (float)s / segments;
            float angle = orbit.Phase - orbit.Direction * span * u;
            Vector2 rel = Rotate(EllipsePoint(angle, orbit.RadiusX * scale, orbit.RadiusY * scale), cosT, sinT);
            Vector2 p = center + rel;
            if (rel.Y <= 0f) backPts.Add(p);
            else frontPts.Add(p);
        }

        SetTrack(back, backPts, alpha, width, closed: false);
        SetTrack(front, frontPts, alpha, width, closed: false);
    }

    private static void UpdateHead(Sprite2D? head, Vector2 pos, float scale, Color tint, float alpha, bool visible)
    {
        if (head == null || !IsInstanceValid(head)) return;

        head.Visible = visible && alpha > 0.001f;
        if (!head.Visible) return;

        head.Position = pos;
        head.Scale = Vector2.One * scale;
        head.Modulate = new Color(tint.R, tint.G, tint.B, alpha);
    }

    private static void SetTrack(Line2D? line, Vector2[] points, float alpha, float width, bool closed)
    {
        if (line == null || !IsInstanceValid(line)) return;

        line.Visible = alpha > 0.001f && points.Length >= 2;
        if (!line.Visible) return;

        line.Points = points;
        line.Closed = closed;
        line.Width = width;
        line.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(alpha, 0f, 1f));
    }

    private static void SetTrack(Line2D? line, List<Vector2> points, float alpha, float width, bool closed)
    {
        SetTrack(line, points.ToArray(), alpha, width, closed);
    }

    private void UpdateSuperHexes(float t)
    {
        float fade = 1f - Smooth(Step(t, 0.273f, 0.321f));

        if (_superHexCyan != null && IsInstanceValid(_superHexCyan))
        {
            float alpha = 0.58f * Smooth(Step(t, 0.048f, 0.144f)) * fade;
            float conv = EaseOutCubic(Step(t, 0.048f, ImpactSeconds));
            _superHexCyan.Rotation = Mathf.Lerp(-0.62f, 0f, conv);
            _superHexCyan.Scale = Vector2.One * Mathf.Lerp(1.26f, 1.0f, conv);
            _superHexCyan.Modulate = new Color(1f, 1f, 1f, alpha);
        }

        if (_superHexViolet != null && IsInstanceValid(_superHexViolet))
        {
            float alpha = 0.48f * Smooth(Step(t, 0.084f, 0.18f)) * fade;
            float conv = EaseOutCubic(Step(t, 0.084f, ImpactSeconds));
            _superHexViolet.Rotation = Mathf.Lerp(0.68f, 0f, conv);
            _superHexViolet.Scale = Vector2.One * Mathf.Lerp(0.86f, 1.0f, conv);
            _superHexViolet.Modulate = new Color(1f, 1f, 1f, alpha);
        }
    }

    private void UpdateQubitRing(float t, float ie)
    {
        if (_qubitRing == null || !IsInstanceValid(_qubitRing)) return;

        float flash = _impacted ? 1f - Step(ie, 0f, 0.144f) : 0f;
        float ringAlpha = _impacted ? 1f - Smooth(Step(ie, 0.192f, 0.456f)) : 1f;
        float ringScale = 1f + 0.24f * EaseOutExpo(Step(ie, 0f, 0.18f)) + 0.10f * Smooth(Step(ie, 0.18f, 0.468f));
        _qubitRing.Scale = Vector2.One * ringScale;
        _qubitRing.Rotation = 0.26f * EaseOutCubic(Step(ie, 0f, 0.468f));

        foreach (var cell in _qubits)
        {
            if (!IsInstanceValid(cell.Sprite)) continue;

            float appear = Step(t, cell.Delay, cell.Delay + 0.096f);
            float alphaIn = Step(t, cell.Delay, cell.Delay + 0.033f);
            float pop = appear <= 0f ? 0f : EaseOutBack(appear);
            float scale = cell.BaseScale * pop * (1f + 0.20f * flash);
            cell.Sprite.Scale = Vector2.One * scale;

            Color tint = cell.Tint.Lerp(Colors.White, flash * 0.75f);
            cell.Sprite.Modulate = new Color(tint.R, tint.G, tint.B, 0.95f * alphaIn * ringAlpha);
        }
    }

    private void UpdateHexShield(float ie)
    {
        if (_hexRoot == null || !IsInstanceValid(_hexRoot)) return;

        if (!_impacted)
        {
            _hexRoot.Modulate = new Color(1f, 1f, 1f, 0f);
            return;
        }

        float appear = Step(ie, 0f, 0.03f);
        float grow = EaseOutExpo(Step(ie, 0f, 0.144f));
        float fade = 1f - Smooth(Step(ie, 0.216f, 0.468f));
        float pulseWindow = Step(ie, 0.132f, 0.204f) * (1f - Step(ie, 0.204f, 0.264f));
        float pulse = 1f + 0.018f * Mathf.Sin(ie * 9f * MotionScale) * pulseWindow;

        _hexRoot.Scale = Vector2.One * Mathf.Lerp(1.32f, 1.0f, grow) * pulse;
        _hexRoot.Rotation = Mathf.Lerp(-0.24f, 0f, EaseOutCubic(Step(ie, 0f, 0.24f)));
        _hexRoot.Modulate = new Color(1f, 1f, 1f, appear * fade);

        if (_hexInner != null && IsInstanceValid(_hexInner))
        {
            _hexInner.Rotation = -0.18f + 0.46f * EaseOutCubic(Step(ie, 0f, 0.468f));
        }
    }

    private void UpdatePulseRing(float ie)
    {
        if (_pulseRing == null || !IsInstanceValid(_pulseRing)) return;
        if (!_impacted)
        {
            _pulseRing.Modulate = new Color(1f, 1f, 1f, 0f);
            return;
        }

        float grow = EaseOutCubic(Step(ie, 0f, 0.216f));
        _pulseRing.Scale = Vector2.One * Mathf.Lerp(0.82f, 1.62f, grow);
        _pulseRing.Width = Mathf.Lerp(6f, 1.8f, grow);
        _pulseRing.Modulate = new Color(1f, 1f, 1f, 0.85f * (1f - Step(ie, 0.024f, 0.228f)));
    }

    private void UpdateFlash(float ie)
    {
        if (_flash == null || !IsInstanceValid(_flash) || _flash.Texture == null) return;
        if (!_impacted)
        {
            _flash.Modulate = new Color(0.62f, 0.90f, 1f, 0f);
            return;
        }

        float baseScale = 560f / _flash.Texture.GetWidth();
        float grow = EaseOutExpo(Step(ie, 0f, 0.192f));
        _flash.Scale = Vector2.One * baseScale * Mathf.Lerp(0.55f, 1.0f, grow);
        _flash.Modulate = new Color(0.62f, 0.90f, 1f, 0.30f * (1f - Step(ie, 0.024f, 0.204f)));
    }

    // ------------------------------------------------------------------ helpers

    private Line2D MakeHexLine(float radius, float angleOffset, float width, Color color)
    {
        return new Line2D
        {
            Points = HexPoints(radius, angleOffset),
            Closed = true,
            Width = width,
            DefaultColor = color,
            Material = AdditiveMaterial(),
            Antialiased = true,
        };
    }

    private static Vector2 EllipsePoint(float angle, float radiusX, float radiusY)
    {
        return new Vector2(Mathf.Cos(angle) * radiusX, Mathf.Sin(angle) * radiusY);
    }

    private static Vector2 Rotate(Vector2 p, float cosT, float sinT)
    {
        return new Vector2(p.X * cosT - p.Y * sinT, p.X * sinT + p.Y * cosT);
    }

    private static Vector2[] HexPoints(float radius, float angleOffset)
    {
        var points = new Vector2[6];
        for (int i = 0; i < 6; i++)
        {
            float angle = -Mathf.Pi * 0.5f + angleOffset + i * Mathf.Pi / 3f;
            points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }
        return points;
    }

    private static Vector2[] CirclePoints(float radius, int segments)
    {
        var points = new Vector2[segments];
        for (int i = 0; i < segments; i++)
        {
            float angle = Mathf.Tau * i / segments;
            points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }
        return points;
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

    private static float Step(float value, float start, float end)
    {
        if (end <= start) return value >= end ? 1f : 0f;
        return Mathf.Clamp((value - start) / (end - start), 0f, 1f);
    }

    private static float Smooth(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static float EaseOutCubic(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        float inv = 1f - t;
        return 1f - inv * inv * inv;
    }

    private static float EaseOutExpo(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        if (t >= 1f) return 1f;
        return 1f - Mathf.Pow(2f, -10f * t);
    }

    private static float EaseOutBack(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float inv = t - 1f;
        return 1f + c3 * inv * inv * inv + c1 * inv * inv;
    }

    private static Texture2D? LoadTexture(string path)
    {
        var texture = ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
        if (texture == null)
        {
            MainFile.Logger.Warn("量子化特效缺少贴图 " + path);
        }

        return texture;
    }

    private static CanvasItemMaterial AdditiveMaterial()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }
}
