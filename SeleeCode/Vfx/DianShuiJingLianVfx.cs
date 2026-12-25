using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Visual timeline of 「点水惊涟」, based on the card art's cyan shallows, violet reflections,
/// transparent bubbles and startled blue butterflies. All sizes are fixed; the caster's hitbox is
/// used only to find the feet anchor.
///
/// 0.00–0.28s: one droplet falls from the right hand toward a small patch of water.
/// 0.28s     : <see cref="Impact"/> — splash crown, cyan/violet twin ripples, bubbles and two
///             butterflies startled out of the water. Two quantum lights rise into the caster.
/// 0.60s     : <see cref="StartDraw"/> — two (three when upgraded) water-light motes follow
///             separate arcs back to the hand, one per drawn card.
/// 1.08–1.42s: the whole scene fades without hiding the caster, UI or health bar.
/// </summary>
public partial class DianShuiJingLianVfx : Node2D
{
    public const float ImpactSeconds = 0.28f;
    public const float DrawSeconds = 0.60f;
    public const float TotalSeconds = 1.42f;

    private const float FadeStartSeconds = 1.08f;
    private const float SplashWidth = 400f;
    private const float RippleRadiusX = 210f;
    private const float RippleRadiusY = 58f;
    private const int RingSegments = 64;
    private const int ArcSegments = 28;

    private const string SplashPath = MainFile.ResPath + "/images/scenes/vfx/dian_shui_jing_lian_splash.png";
    private const string SplashBloomPath = MainFile.ResPath + "/images/scenes/vfx/dian_shui_jing_lian_splash_bloom.png";
    private const string DropPath = MainFile.ResPath + "/images/scenes/vfx/dian_shui_jing_lian_drop.png";
    private const string BubblePath = MainFile.ResPath + "/images/scenes/vfx/dian_shui_jing_lian_bubble.png";
    private const string WingPath = MainFile.ResPath + "/images/scenes/vfx/huan_die_wing.png";
    private const string WingBloomPath = MainFile.ResPath + "/images/scenes/vfx/huan_die_wing_bloom.png";
    private const string GlowPath = MainFile.ResPath + "/images/scenes/vfx/soft_glow.png";
    private const string SparklePath = MainFile.ResPath + "/images/scenes/vfx/diao_ling_sparkle.png";
    private const string QubitPath = MainFile.ResPath + "/images/scenes/vfx/liang_zi_hua_qubit.png";

    private sealed class Ripple
    {
        public Line2D Line = null!;
        public Color Tint;
        public float Width;
        public float Delay;
        public float Duration;
        public float FromScale;
        public float ToScale;
        public float PeakAlpha;
    }

    private sealed class Butterfly
    {
        public Node2D Root = null!;
        public Sprite2D Core = null!;
        public Sprite2D? Bloom;
        public Vector2 Origin;
        public Vector2 Control;
        public Vector2 Destination;
        public float Width;
        public float Delay;
        public float Phase;
        public Color Tint;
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
        public Color Tint;
    }

    private sealed class Sparkle
    {
        public Sprite2D Sprite = null!;
        public Vector2 Origin;
        public Vector2 Direction;
        public float Delay;
        public float Duration;
        public float Travel;
        public float Size;
        public float Phase;
        public Color Tint;
    }

    private sealed class FlyingMote
    {
        public Sprite2D Glow = null!;
        public Sprite2D Core = null!;
        public Sprite2D Spark = null!;
        public Line2D? Trail;
        public Vector2 Origin;
        public Vector2 Control;
        public Vector2 Destination;
        public float Delay;
        public float Duration;
        public float Size;
        public float Phase;
        public Color Tint;
    }

    private readonly List<Ripple> _backRipples = [];
    private readonly List<Ripple> _frontRipples = [];
    private readonly List<Butterfly> _butterflies = [];
    private readonly List<Bubble> _bubbles = [];
    private readonly List<Sparkle> _sparkles = [];
    private readonly List<FlyingMote> _quantumMotes = [];
    private readonly List<FlyingMote> _drawMotes = [];

    private Vector2 _center;
    private Vector2 _feetLocal;
    private Vector2 _waterLocal;
    private Vector2 _handLocal;
    private Vector2 _chestLocal;
    private int _drawCount;

    private Node2D? _backRoot;
    private Sprite2D? _groundGlow;
    private Node2D? _splashRoot;
    private Sprite2D? _splashBody;
    private Sprite2D? _splashBloom;
    private float _splashBaseScale = 1f;
    private float _splashSpriteY;

    private Sprite2D? _dropGlow;
    private Sprite2D? _drop;
    private Sprite2D? _impactFlash;
    private Sprite2D? _chestGlow;

    private float _elapsed;
    private float _impactAt = -1f;
    private float _drawAt = -1f;
    private bool _impacted;
    private bool _drawStarted;
    private bool _freed;

    public static DianShuiJingLianVfx Create(Vector2 center, Vector2 feet, int drawCount)
    {
        Vector2 feetLocal = feet - center;
        return new DianShuiJingLianVfx
        {
            _center = center,
            _feetLocal = feetLocal,
            _waterLocal = feetLocal + new Vector2(52f, 4f),
            _handLocal = feetLocal + new Vector2(48f, -154f),
            _chestLocal = feetLocal + new Vector2(0f, -138f),
            _drawCount = Mathf.Clamp(drawCount, 0, 3),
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
        BuildFrontRipples();
        BuildDroplet();
        BuildButterflies();
        BuildBubbles();
        BuildSparkles();
        BuildQuantumMotes();
        BuildDrawMotes();
        BuildChestGlow();
        ApplyTimeline();
    }

    public override void _ExitTree()
    {
        _freed = true;
        FreeBackLayer();
    }

    /// <summary>Splash, ripples, butterflies, bubbles and the two quantum motes start together.</summary>
    public void Impact()
    {
        if (_impacted || _freed) return;
        _impacted = true;
        _impactAt = _elapsed;
    }

    /// <summary>Launches exactly as many return-to-hand water lights as cards being drawn.</summary>
    public void StartDraw()
    {
        if (_drawStarted || _freed) return;
        _drawStarted = true;
        _drawAt = _elapsed;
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
        float fade = SmoothStep((t - FadeStartSeconds) / (TotalSeconds - FadeStartSeconds));
        float masterAlpha = 1f - fade;
        Modulate = new Color(1f, 1f, 1f, masterAlpha);
        if (_backRoot != null && GodotObject.IsInstanceValid(_backRoot))
        {
            _backRoot.Modulate = new Color(1f, 1f, 1f, masterAlpha);
        }

        float sinceImpact = _impacted ? Mathf.Max(t - _impactAt, 0f) : -1f;
        ApplyGround(t, sinceImpact);
        ApplyDroplet(t);
        ApplySplash(sinceImpact);
        ApplyRipples(_backRipples, sinceImpact);
        ApplyRipples(_frontRipples, sinceImpact);
        ApplyButterflies(t, sinceImpact);
        ApplyBubbles(sinceImpact);
        ApplySparkles(sinceImpact);
        ApplyQuantumMotes(t);
        ApplyDrawMotes(t);
        ApplyChestGlow(t);
    }

    // ---------------------------------------------------------------------------------------
    // Back water, AI splash crown and programmatic elliptical ripples.
    // ---------------------------------------------------------------------------------------

    private void BuildBackLayer()
    {
        var room = NCombatRoom.Instance;
        if (room == null) return;

        var root = new Node2D { Name = "DianShuiJingLianBackLayer" };
        room.BackCombatVfxContainer.AddChildSafely(root);
        root.GlobalPosition = _center;
        _backRoot = root;

        var glowTexture = Load(GlowPath);
        if (glowTexture != null)
        {
            float scale = 650f / glowTexture.GetWidth();
            _groundGlow = new Sprite2D
            {
                Texture = glowTexture,
                Material = Additive(),
                Position = _waterLocal + new Vector2(0f, 10f),
                Scale = new Vector2(scale, scale * 0.30f),
                Modulate = new Color(0.34f, 0.70f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            root.AddChild(_groundGlow);
        }

        BuildSplash(root);
        AddRipple(root, _backRipples, new Color(0.62f, 0.93f, 1f), 5.4f, 0f, 0.64f, 0.12f, 1.55f, 0.82f, false);
        AddRipple(root, _backRipples, new Color(0.64f, 0.49f, 1f), 4.6f, 0.07f, 0.66f, 0.16f, 1.70f, 0.64f, false);
        AddRipple(root, _backRipples, new Color(0.86f, 0.98f, 1f), 3.2f, 0.15f, 0.62f, 0.10f, 1.48f, 0.72f, false);
        AddRipple(root, _backRipples, new Color(0.40f, 0.79f, 1f), 5.0f, 0.24f, 0.68f, 0.18f, 1.86f, 0.54f, false);
    }

    private void BuildSplash(Node2D root)
    {
        var bodyTexture = Load(SplashPath);
        var bloomTexture = Load(SplashBloomPath);
        if (bodyTexture == null && bloomTexture == null) return;

        var reference = bodyTexture ?? bloomTexture!;
        _splashBaseScale = SplashWidth / reference.GetWidth();
        _splashSpriteY = -reference.GetHeight() * _splashBaseScale * 0.25f;
        _splashRoot = new Node2D { Position = _waterLocal, Visible = false };
        root.AddChild(_splashRoot);

        if (bloomTexture != null)
        {
            _splashBloom = new Sprite2D
            {
                Texture = bloomTexture,
                Material = Additive(),
                Position = new Vector2(0f, _splashSpriteY),
                Scale = Vector2.One * _splashBaseScale,
                Modulate = new Color(0.40f, 0.60f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            _splashRoot.AddChild(_splashBloom);
        }

        if (bodyTexture != null)
        {
            _splashBody = new Sprite2D
            {
                Texture = bodyTexture,
                Material = Additive(),
                Position = new Vector2(0f, _splashSpriteY),
                Scale = Vector2.One * _splashBaseScale,
                Modulate = new Color(0.86f, 0.94f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            _splashRoot.AddChild(_splashBody);
        }
    }

    private void BuildFrontRipples()
    {
        AddRipple(this, _frontRipples, new Color(0.76f, 0.97f, 1f), 4.2f, 0.04f, 0.62f, 0.14f, 1.56f, 0.72f, true);
        AddRipple(this, _frontRipples, new Color(0.69f, 0.52f, 1f), 3.4f, 0.17f, 0.64f, 0.18f, 1.72f, 0.52f, true);
    }

    private void AddRipple(Node2D parent, List<Ripple> list, Color tint, float width, float delay, float duration, float fromScale, float toScale, float peakAlpha, bool frontArc)
    {
        Vector2[] points;
        if (frontArc)
        {
            points = new Vector2[ArcSegments + 1];
            for (int i = 0; i <= ArcSegments; i++)
            {
                float angle = Mathf.Lerp(Mathf.Pi * 0.08f, Mathf.Pi * 0.92f, i / (float)ArcSegments);
                points[i] = new Vector2(Mathf.Cos(angle) * RippleRadiusX, Mathf.Sin(angle) * RippleRadiusY);
            }
        }
        else
        {
            points = new Vector2[RingSegments];
            for (int i = 0; i < RingSegments; i++)
            {
                float angle = Mathf.Tau * i / RingSegments;
                points[i] = new Vector2(Mathf.Cos(angle) * RippleRadiusX, Mathf.Sin(angle) * RippleRadiusY);
            }
        }

        var line = new Line2D
        {
            Points = points,
            Closed = !frontArc,
            Width = width,
            DefaultColor = tint,
            Material = Additive(),
            Position = _waterLocal + new Vector2(0f, 10f),
            Scale = Vector2.One * fromScale,
            Modulate = new Color(tint.R, tint.G, tint.B, 0f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        parent.AddChild(line);
        list.Add(new Ripple
        {
            Line = line,
            Tint = tint,
            Width = width,
            Delay = delay,
            Duration = duration,
            FromScale = fromScale,
            ToScale = toScale,
            PeakAlpha = peakAlpha,
        });
    }

    private void ApplyGround(float t, float sinceImpact)
    {
        if (_groundGlow == null) return;
        float waiting = SmoothStep(t / 0.20f) * 0.10f;
        float pulse = sinceImpact >= 0f ? Mathf.Exp(-sinceImpact * 3.4f) : 0f;
        float alpha = waiting + pulse * 0.23f;
        _groundGlow.Modulate = new Color(0.34f, 0.70f, 1f, Mathf.Clamp(alpha, 0f, 1f));
    }

    private void ApplySplash(float sinceImpact)
    {
        if (_splashRoot == null) return;
        if (sinceImpact < 0f || sinceImpact > 1.02f)
        {
            _splashRoot.Visible = false;
            return;
        }

        _splashRoot.Visible = true;
        float grow = EaseOutCubic(sinceImpact / 0.28f);
        float scale = Mathf.Lerp(0.26f, 1f, grow);
        _splashRoot.Scale = Vector2.One * scale;
        float appear = SmoothStep(sinceImpact / 0.045f);
        float disappear = 1f - SmoothStep((sinceImpact - 0.40f) / 0.58f);
        if (_splashBody != null)
        {
            _splashBody.Modulate = new Color(0.86f, 0.94f, 1f, appear * disappear * 0.88f);
        }
        if (_splashBloom != null)
        {
            _splashBloom.Modulate = new Color(0.40f, 0.60f, 1f, appear * disappear * 0.42f);
        }
    }

    private void ApplyRipples(List<Ripple> ripples, float sinceImpact)
    {
        foreach (var ripple in ripples)
        {
            float u = sinceImpact < 0f ? -1f : (sinceImpact - ripple.Delay) / ripple.Duration;
            if (u <= 0f || u >= 1f)
            {
                ripple.Line.Modulate = new Color(ripple.Tint.R, ripple.Tint.G, ripple.Tint.B, 0f);
                continue;
            }

            ripple.Line.Scale = Vector2.One * Mathf.Lerp(ripple.FromScale, ripple.ToScale, EaseOutCubic(u));
            ripple.Line.Width = ripple.Width * Mathf.Lerp(1f, 0.32f, u);
            float alpha = SmoothStep(u / 0.09f) * (1f - SmoothStep((u - 0.28f) / 0.72f)) * ripple.PeakAlpha;
            ripple.Line.Modulate = new Color(ripple.Tint.R, ripple.Tint.G, ripple.Tint.B, alpha);
        }
    }

    private void FreeBackLayer()
    {
        if (_backRoot != null && GodotObject.IsInstanceValid(_backRoot))
        {
            _backRoot.QueueFreeSafely();
        }
        _backRoot = null;
        _groundGlow = null;
        _splashRoot = null;
        _splashBody = null;
        _splashBloom = null;
    }

    // ---------------------------------------------------------------------------------------
    // Falling droplet and impact flash.
    // ---------------------------------------------------------------------------------------

    private void BuildDroplet()
    {
        var glowTexture = Load(GlowPath);
        var dropTexture = Load(DropPath);
        if (glowTexture != null)
        {
            _dropGlow = MakeSprite(glowTexture, 88f, new Color(0.56f, 0.84f, 1f, 0f));
            AddChild(_dropGlow);

            _impactFlash = new Sprite2D
            {
                Texture = glowTexture,
                Material = Additive(),
                Position = _waterLocal + new Vector2(0f, -20f),
                Scale = Vector2.Zero,
                Modulate = new Color(0.68f, 0.90f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(_impactFlash);
        }

        if (dropTexture != null)
        {
            _drop = MakeSprite(dropTexture, 42f, new Color(0.90f, 0.98f, 1f, 0f));
            AddChild(_drop);
        }
    }

    private void ApplyDroplet(float t)
    {
        float u = Clamp01(t / ImpactSeconds);
        bool falling = !_impacted && t < ImpactSeconds;
        Vector2 end = _waterLocal + new Vector2(0f, -24f);
        Vector2 position = new(
            Mathf.Lerp(_handLocal.X, end.X, SmoothStep(u)),
            Mathf.Lerp(_handLocal.Y, end.Y, u * u));
        float alpha = falling ? SmoothStep(t / 0.045f) : 0f;

        if (_drop != null)
        {
            _drop.Position = position;
            float baseScale = 42f / _drop.Texture!.GetWidth();
            _drop.Scale = new Vector2(baseScale * (1f - 0.10f * u), baseScale * (1f + 0.28f * u));
            _drop.Modulate = new Color(0.90f, 0.98f, 1f, alpha * 0.96f);
        }
        if (_dropGlow != null)
        {
            _dropGlow.Position = position;
            float scale = 88f / _dropGlow.Texture!.GetWidth();
            _dropGlow.Scale = Vector2.One * scale * (0.76f + 0.24f * u);
            _dropGlow.Modulate = new Color(0.56f, 0.84f, 1f, alpha * 0.52f);
        }

        if (_impactFlash != null)
        {
            float age = _impacted ? t - _impactAt : -1f;
            if (age >= 0f && age < 0.32f)
            {
                float grow = EaseOutCubic(age / 0.20f);
                float scaleBase = 360f / _impactFlash.Texture!.GetWidth();
                _impactFlash.Scale = new Vector2(scaleBase * Mathf.Lerp(0.16f, 1f, grow), scaleBase * 0.52f * Mathf.Lerp(0.16f, 1f, grow));
                float flashAlpha = SmoothStep(age / 0.025f) * (1f - SmoothStep(age / 0.32f)) * 0.46f;
                _impactFlash.Modulate = new Color(0.68f, 0.90f, 1f, flashAlpha);
            }
            else
            {
                _impactFlash.Modulate = new Color(0.68f, 0.90f, 1f, 0f);
            }
        }
    }

    // ---------------------------------------------------------------------------------------
    // Startled butterflies, rising bubbles and water sparkles.
    // ---------------------------------------------------------------------------------------

    private void BuildButterflies()
    {
        var wingTexture = Load(WingPath);
        if (wingTexture == null) return;
        var bloomTexture = Load(WingBloomPath);

        AddButterfly(wingTexture, bloomTexture, _waterLocal + new Vector2(-58f, -8f), _waterLocal + new Vector2(-180f, -170f), _waterLocal + new Vector2(-255f, -282f), 88f, 0f, 0.3f, new Color(0.67f, 0.90f, 1f));
        AddButterfly(wingTexture, bloomTexture, _waterLocal + new Vector2(72f, -4f), _waterLocal + new Vector2(188f, -142f), _waterLocal + new Vector2(225f, -248f), 74f, 0.055f, 2.2f, new Color(0.75f, 0.69f, 1f));
    }

    private void AddButterfly(Texture2D wingTexture, Texture2D? bloomTexture, Vector2 origin, Vector2 control, Vector2 destination, float width, float delay, float phase, Color tint)
    {
        var root = new Node2D { Position = origin, Visible = false };
        AddChild(root);
        float scale = width / wingTexture.GetWidth();

        Sprite2D? bloom = null;
        if (bloomTexture != null)
        {
            bloom = new Sprite2D
            {
                Texture = bloomTexture,
                Material = Additive(),
                Scale = Vector2.One * scale,
                Modulate = new Color(0.38f, 0.62f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            root.AddChild(bloom);
        }

        var core = new Sprite2D
        {
            Texture = wingTexture,
            Material = Additive(),
            Scale = Vector2.One * scale,
            Modulate = new Color(tint.R, tint.G, tint.B, 0f),
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        };
        root.AddChild(core);
        _butterflies.Add(new Butterfly
        {
            Root = root,
            Core = core,
            Bloom = bloom,
            Origin = origin,
            Control = control,
            Destination = destination,
            Width = width,
            Delay = delay,
            Phase = phase,
            Tint = tint,
        });
    }

    private void ApplyButterflies(float t, float sinceImpact)
    {
        foreach (var butterfly in _butterflies)
        {
            if (!_impacted)
            {
                float waiting = SmoothStep((t - 0.12f) / 0.12f) * 0.52f;
                butterfly.Root.Visible = waiting > 0.01f;
                butterfly.Root.Position = butterfly.Origin;
                butterfly.Root.Scale = new Vector2(0.88f + 0.12f * Mathf.Abs(Mathf.Cos(t * 8f + butterfly.Phase)), 1f);
                butterfly.Core.Modulate = new Color(butterfly.Tint.R, butterfly.Tint.G, butterfly.Tint.B, waiting);
                if (butterfly.Bloom != null) butterfly.Bloom.Modulate = new Color(0.38f, 0.62f, 1f, waiting * 0.35f);
                continue;
            }

            float u = (sinceImpact - butterfly.Delay) / 0.76f;
            if (u <= 0f || u >= 1f)
            {
                butterfly.Root.Visible = false;
                continue;
            }

            butterfly.Root.Visible = true;
            float eased = EaseOutCubic(u);
            Vector2 position = Bezier(butterfly.Origin, butterfly.Control, butterfly.Destination, eased);
            position.Y += Mathf.Sin(u * 19f + butterfly.Phase) * 8f;
            butterfly.Root.Position = position;
            Vector2 tangent = BezierTangent(butterfly.Origin, butterfly.Control, butterfly.Destination, eased);
            butterfly.Root.Rotation = tangent.Angle() * 0.18f + Mathf.Sin(u * 15f + butterfly.Phase) * 0.10f;
            float flap = 0.42f + 0.58f * Mathf.Abs(Mathf.Cos(sinceImpact * 30f + butterfly.Phase));
            butterfly.Root.Scale = new Vector2(flap, 1f);
            float alpha = SmoothStep(u / 0.07f) * (1f - SmoothStep((u - 0.60f) / 0.40f));
            butterfly.Core.Modulate = new Color(butterfly.Tint.R, butterfly.Tint.G, butterfly.Tint.B, alpha * 0.90f);
            if (butterfly.Bloom != null) butterfly.Bloom.Modulate = new Color(0.38f, 0.62f, 1f, alpha * 0.44f);
        }
    }

    private void BuildBubbles()
    {
        var texture = Load(BubblePath);
        if (texture == null) return;

        for (int i = 0; i < 12; i++)
        {
            var sprite = MakeSprite(texture, 32f, new Color(0.74f, 0.92f, 1f, 0f));
            AddChild(sprite);
            _bubbles.Add(new Bubble
            {
                Sprite = sprite,
                Origin = _waterLocal + new Vector2(Mathf.Lerp(-90f, 90f, Hash(i, 1.2f)), Mathf.Lerp(-18f, 12f, Hash(i, 2.3f))),
                Drift = new Vector2(Mathf.Lerp(-58f, 58f, Hash(i, 3.4f)), 0f),
                Rise = Mathf.Lerp(100f, 220f, Hash(i, 4.5f)),
                Delay = Mathf.Lerp(0f, 0.26f, Hash(i, 5.6f)),
                Duration = Mathf.Lerp(0.72f, 1.02f, Hash(i, 6.7f)),
                Size = Mathf.Lerp(15f, 34f, Hash(i, 7.8f)),
                Phase = Hash(i, 8.9f) * Mathf.Tau,
                Tint = i % 3 == 0 ? new Color(0.76f, 0.68f, 1f) : new Color(0.70f, 0.93f, 1f),
            });
        }
    }

    private void ApplyBubbles(float sinceImpact)
    {
        foreach (var bubble in _bubbles)
        {
            float u = sinceImpact < 0f ? -1f : (sinceImpact - bubble.Delay) / bubble.Duration;
            if (u <= 0f || u >= 1f)
            {
                bubble.Sprite.Modulate = new Color(bubble.Tint.R, bubble.Tint.G, bubble.Tint.B, 0f);
                continue;
            }

            float eased = EaseOutQuad(u);
            bubble.Sprite.Position = bubble.Origin + bubble.Drift * eased + new Vector2(Mathf.Sin(u * 9f + bubble.Phase) * 12f, -bubble.Rise * eased);
            bubble.Sprite.Scale = Vector2.One * (bubble.Size / bubble.Sprite.Texture!.GetWidth());
            float alpha = SmoothStep(u / 0.10f) * (1f - SmoothStep((u - 0.56f) / 0.44f)) * 0.76f;
            bubble.Sprite.Modulate = new Color(bubble.Tint.R, bubble.Tint.G, bubble.Tint.B, alpha);
        }
    }

    private void BuildSparkles()
    {
        var texture = Load(SparklePath);
        if (texture == null) return;

        for (int i = 0; i < 18; i++)
        {
            var sprite = MakeSprite(texture, 24f, new Color(0.82f, 0.95f, 1f, 0f));
            AddChild(sprite);
            float angle = Mathf.Lerp(-Mathf.Pi * 0.92f, -Mathf.Pi * 0.08f, Hash(i, 10.1f));
            _sparkles.Add(new Sparkle
            {
                Sprite = sprite,
                Origin = _waterLocal + new Vector2(Mathf.Lerp(-45f, 45f, Hash(i, 11.2f)), -18f),
                Direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)),
                Delay = Mathf.Lerp(0f, 0.20f, Hash(i, 12.3f)),
                Duration = Mathf.Lerp(0.42f, 0.72f, Hash(i, 13.4f)),
                Travel = Mathf.Lerp(80f, 230f, Hash(i, 14.5f)),
                Size = Mathf.Lerp(12f, 28f, Hash(i, 15.6f)),
                Phase = Hash(i, 16.7f) * Mathf.Tau,
                Tint = i % 4 == 0 ? new Color(0.80f, 0.65f, 1f) : new Color(0.82f, 0.96f, 1f),
            });
        }
    }

    private void ApplySparkles(float sinceImpact)
    {
        foreach (var sparkle in _sparkles)
        {
            float u = sinceImpact < 0f ? -1f : (sinceImpact - sparkle.Delay) / sparkle.Duration;
            if (u <= 0f || u >= 1f)
            {
                sparkle.Sprite.Modulate = new Color(sparkle.Tint.R, sparkle.Tint.G, sparkle.Tint.B, 0f);
                continue;
            }

            float eased = EaseOutCubic(u);
            sparkle.Sprite.Position = sparkle.Origin + sparkle.Direction * (sparkle.Travel * eased) + new Vector2(0f, 46f * u * u);
            sparkle.Sprite.Rotation = sparkle.Phase + u * 2.2f;
            sparkle.Sprite.Scale = Vector2.One * (sparkle.Size / sparkle.Sprite.Texture!.GetWidth() * (0.72f + 0.28f * Mathf.Sin(u * 18f + sparkle.Phase)));
            float alpha = Mathf.Sin(Mathf.Pi * u) * 0.86f;
            sparkle.Sprite.Modulate = new Color(sparkle.Tint.R, sparkle.Tint.G, sparkle.Tint.B, alpha);
        }
    }

    // ---------------------------------------------------------------------------------------
    // Two quantum motes and two/three draw motes, all on separate curved paths.
    // ---------------------------------------------------------------------------------------

    private void BuildQuantumMotes()
    {
        var qubit = Load(QubitPath);
        var glow = Load(GlowPath);
        var spark = Load(SparklePath);
        if (qubit == null || glow == null || spark == null) return;

        AddFlyingMote(_quantumMotes, qubit, glow, spark, _waterLocal + new Vector2(-38f, -24f), _waterLocal + new Vector2(-110f, -142f), _chestLocal, 0.10f, 0.48f, 30f, 0f, new Color(0.54f, 0.91f, 1f), false);
        AddFlyingMote(_quantumMotes, qubit, glow, spark, _waterLocal + new Vector2(42f, -20f), _waterLocal + new Vector2(112f, -150f), _chestLocal + new Vector2(8f, -6f), 0.17f, 0.48f, 30f, 1.7f, new Color(0.72f, 0.56f, 1f), false);
    }

    private void BuildDrawMotes()
    {
        var drop = Load(DropPath);
        var glow = Load(GlowPath);
        var spark = Load(SparklePath);
        if (drop == null || glow == null || spark == null) return;

        AddFlyingMote(_drawMotes, drop, glow, spark, _waterLocal + new Vector2(-168f, 8f), _waterLocal + new Vector2(-238f, -174f), _handLocal, 0f, 0.46f, 30f, 0.4f, new Color(0.62f, 0.93f, 1f), true);
        AddFlyingMote(_drawMotes, drop, glow, spark, _waterLocal + new Vector2(164f, 8f), _waterLocal + new Vector2(238f, -176f), _handLocal + new Vector2(5f, -4f), 0.055f, 0.46f, 30f, 2.0f, new Color(0.78f, 0.68f, 1f), true);
        AddFlyingMote(_drawMotes, drop, glow, spark, _waterLocal + new Vector2(0f, 22f), _waterLocal + new Vector2(-12f, -245f), _handLocal + new Vector2(-5f, 2f), 0.11f, 0.46f, 28f, 3.5f, new Color(0.90f, 0.97f, 1f), true);
    }

    private void AddFlyingMote(List<FlyingMote> list, Texture2D coreTexture, Texture2D glowTexture, Texture2D sparkTexture, Vector2 origin, Vector2 control, Vector2 destination, float delay, float duration, float size, float phase, Color tint, bool trail)
    {
        var glow = MakeSprite(glowTexture, size * 2.4f, new Color(tint.R, tint.G, tint.B, 0f));
        var core = MakeSprite(coreTexture, size, new Color(tint.R, tint.G, tint.B, 0f));
        var spark = MakeSprite(sparkTexture, size * 0.70f, new Color(0.94f, 0.99f, 1f, 0f));
        AddChild(glow);
        AddChild(core);
        AddChild(spark);

        Line2D? line = null;
        if (trail)
        {
            var gradient = new Gradient();
            gradient.SetColor(0, new Color(tint.R, tint.G, tint.B, 0f));
            gradient.SetColor(1, new Color(tint.R, tint.G, tint.B, 0.85f));
            line = new Line2D
            {
                Width = 5f,
                DefaultColor = new Color(1f, 1f, 1f, 0.68f),
                Gradient = gradient,
                Material = Additive(),
                JointMode = Line2D.LineJointMode.Round,
                BeginCapMode = Line2D.LineCapMode.Round,
                EndCapMode = Line2D.LineCapMode.Round,
                Antialiased = true,
                Modulate = new Color(1f, 1f, 1f, 0f),
            };
            AddChild(line);
        }

        list.Add(new FlyingMote
        {
            Glow = glow,
            Core = core,
            Spark = spark,
            Trail = line,
            Origin = origin,
            Control = control,
            Destination = destination,
            Delay = delay,
            Duration = duration,
            Size = size,
            Phase = phase,
            Tint = tint,
        });
    }

    private void ApplyQuantumMotes(float t)
    {
        float start = _impacted ? _impactAt : float.PositiveInfinity;
        foreach (var mote in _quantumMotes)
        {
            ApplyMote(mote, t, start, false);
        }
    }

    private void ApplyDrawMotes(float t)
    {
        float start = _drawStarted ? _drawAt : float.PositiveInfinity;
        for (int i = 0; i < _drawMotes.Count; i++)
        {
            if (i < _drawCount)
            {
                ApplyMote(_drawMotes[i], t, start, true);
            }
            else
            {
                HideMote(_drawMotes[i]);
            }
        }
    }

    private static void ApplyMote(FlyingMote mote, float t, float start, bool trail)
    {
        float u = (t - start - mote.Delay) / mote.Duration;
        if (float.IsInfinity(start) || u <= 0f || u >= 1f)
        {
            HideMote(mote);
            return;
        }

        float eased = u * u * (3f - 2f * u);
        Vector2 position = Bezier(mote.Origin, mote.Control, mote.Destination, eased);
        Vector2 tangent = BezierTangent(mote.Origin, mote.Control, mote.Destination, eased);
        float alpha = SmoothStep(u / 0.08f) * (1f - SmoothStep((u - 0.82f) / 0.18f));

        mote.Glow.Position = position;
        mote.Glow.Scale = Vector2.One * (mote.Size * 2.4f / mote.Glow.Texture!.GetWidth() * (0.85f + 0.15f * Mathf.Sin(u * 16f + mote.Phase)));
        mote.Glow.Modulate = new Color(mote.Tint.R, mote.Tint.G, mote.Tint.B, alpha * 0.58f);

        mote.Core.Position = position;
        mote.Core.Rotation = tangent.Angle() - Mathf.Pi * 0.5f;
        mote.Core.Scale = Vector2.One * (mote.Size / mote.Core.Texture!.GetWidth());
        mote.Core.Modulate = new Color(mote.Tint.R, mote.Tint.G, mote.Tint.B, alpha * 0.96f);

        mote.Spark.Position = position + new Vector2(Mathf.Cos(u * 12f + mote.Phase), Mathf.Sin(u * 12f + mote.Phase)) * 9f;
        mote.Spark.Rotation = mote.Phase + u * 4f;
        mote.Spark.Scale = Vector2.One * (mote.Size * 0.70f / mote.Spark.Texture!.GetWidth());
        mote.Spark.Modulate = new Color(0.94f, 0.99f, 1f, alpha * 0.82f);

        if (mote.Trail != null)
        {
            const int segments = 12;
            var points = new Vector2[segments];
            for (int i = 0; i < segments; i++)
            {
                float sample = Mathf.Max(0f, eased - (1f - i / (float)(segments - 1)) * 0.18f);
                points[i] = Bezier(mote.Origin, mote.Control, mote.Destination, sample);
            }
            mote.Trail.Points = points;
            mote.Trail.Modulate = new Color(1f, 1f, 1f, alpha * (trail ? 0.74f : 0f));
        }
    }

    private static void HideMote(FlyingMote mote)
    {
        mote.Glow.Modulate = new Color(mote.Tint.R, mote.Tint.G, mote.Tint.B, 0f);
        mote.Core.Modulate = new Color(mote.Tint.R, mote.Tint.G, mote.Tint.B, 0f);
        mote.Spark.Modulate = new Color(0.94f, 0.99f, 1f, 0f);
        if (mote.Trail != null) mote.Trail.Modulate = new Color(1f, 1f, 1f, 0f);
    }

    private void BuildChestGlow()
    {
        var texture = Load(GlowPath);
        if (texture == null) return;
        _chestGlow = new Sprite2D
        {
            Texture = texture,
            Material = Additive(),
            Position = _chestLocal,
            Scale = Vector2.Zero,
            Modulate = new Color(0.54f, 0.76f, 1f, 0f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(_chestGlow);
    }

    private void ApplyChestGlow(float t)
    {
        if (_chestGlow == null) return;
        float age = _impacted ? t - _impactAt - 0.46f : -1f;
        if (age >= 0f && age < 0.42f)
        {
            float u = age / 0.42f;
            float scale = 230f / _chestGlow.Texture!.GetWidth() * (0.72f + 0.28f * EaseOutCubic(u));
            _chestGlow.Scale = Vector2.One * scale;
            _chestGlow.Modulate = new Color(0.54f, 0.76f, 1f, Mathf.Sin(Mathf.Pi * u) * 0.24f);
        }
        else
        {
            _chestGlow.Modulate = new Color(0.54f, 0.76f, 1f, 0f);
        }
    }

    // ---------------------------------------------------------------------------------------
    // Shared drawing / loading helpers.
    // ---------------------------------------------------------------------------------------

    private static Sprite2D MakeSprite(Texture2D texture, float width, Color tint)
    {
        return new Sprite2D
        {
            Texture = texture,
            Material = Additive(),
            Scale = Vector2.One * (width / texture.GetWidth()),
            Modulate = tint,
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        };
    }

    private static Texture2D? Load(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("点水惊涟特效缺少贴图 " + path);
            return null;
        }
        return ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
    }

    private static CanvasItemMaterial Additive()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    private static float Clamp01(float value) => Mathf.Clamp(value, 0f, 1f);

    private static float SmoothStep(float t)
    {
        t = Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    private static float EaseOutCubic(float t)
    {
        t = Clamp01(t);
        return 1f - Mathf.Pow(1f - t, 3f);
    }

    private static float EaseOutQuad(float t)
    {
        t = Clamp01(t);
        return 1f - (1f - t) * (1f - t);
    }

    private static float Hash(int index, float salt)
    {
        float value = Mathf.Sin(index * 12.9898f + salt * 78.233f) * 43758.5453f;
        return value - Mathf.Floor(value);
    }

    private static Vector2 Bezier(Vector2 p0, Vector2 p1, Vector2 p2, float t)
    {
        float u = 1f - t;
        return u * u * p0 + 2f * u * t * p1 + t * t * p2;
    }

    private static Vector2 BezierTangent(Vector2 p0, Vector2 p1, Vector2 p2, float t)
    {
        return 2f * (1f - t) * (p1 - p0) + 2f * t * (p2 - p1);
    }
}
