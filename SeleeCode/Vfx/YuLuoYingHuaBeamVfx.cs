using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// The fast sky beam of 「羽落映花」: a single vertical light beam plunges from above the screen
/// down onto the middle of the enemy row in <see cref="FallSeconds"/>. A slim feather points down
/// at its leading head, so the falling "feather" reads as a streak of light rather than a drifting
/// sprite. On arrival the director frees this node and spawns the single shared splash burst.
///
/// Everything is drawn additively in code (three layered Line2D beams + soft glow + feather head),
/// so there is no extra texture besides the existing feather and soft glow.
/// </summary>
public partial class YuLuoYingHuaBeamVfx : Node2D
{
    private const float SkyDrop = 760f;
    private const float BeamTail = 600f;

    /// <summary>The feather texture points up-right; rotate it so the tip points straight down.</summary>
    private const float DownwardFeatherRotation = 2.416f;

    private const float FeatherHeadLength = 170f;

    private Vector2 _impact;
    private float _fallSeconds;
    private float _elapsed;
    private bool _landed;

    private Line2D? _beamWide;
    private Line2D? _beamMid;
    private Line2D? _beamCore;
    private Sprite2D? _headGlow;
    private Sprite2D? _headFeather;
    private Sprite2D? _headFeatherBloom;
    private Sprite2D? _trailFeatherA;
    private Sprite2D? _trailFeatherB;

    private float _featherScale = 0.16f;
    private float _trailScale = 0.08f;

    public static YuLuoYingHuaBeamVfx Create(Vector2 impact, float fallSeconds)
    {
        return new YuLuoYingHuaBeamVfx { _impact = impact, _fallSeconds = Mathf.Max(fallSeconds, 0.05f) };
    }

    public override void _Ready()
    {
        GlobalPosition = _impact;
        Modulate = new Color(1f, 1f, 1f, 0f);

        BuildBeams();
        BuildHead();

        // Quick fade in while the head is still above the screen.
        var tween = CreateTween();
        tween.TweenProperty(this, "modulate:a", 1f, 0.06f);

        UpdateVisuals(0f);
    }

    private void BuildBeams()
    {
        _beamWide = AddBeam(118f, new Color(0.22f, 0.52f, 1f, 1f), 0.22f);
        _beamMid = AddBeam(44f, new Color(0.42f, 0.78f, 1f, 1f), 0.55f);
        _beamCore = AddBeam(12f, new Color(0.84f, 0.96f, 1f, 1f), 0.92f);
    }

    private Line2D AddBeam(float width, Color color, float peakAlpha)
    {
        var gradient = new Gradient();
        gradient.SetColor(0, new Color(color.R, color.G, color.B, 0f));
        gradient.AddPoint(0.35f, new Color(color.R, color.G, color.B, peakAlpha * 0.22f));
        gradient.AddPoint(0.78f, new Color(color.R, color.G, color.B, peakAlpha * 0.72f));
        gradient.SetColor(1, new Color(color.R, color.G, color.B, peakAlpha));

        var curve = new Curve();
        curve.MinValue = 0f;
        curve.MaxValue = 1f;
        curve.AddPoint(new Vector2(0f, 0.18f));
        curve.AddPoint(new Vector2(0.55f, 0.62f));
        curve.AddPoint(new Vector2(1f, 1f));

        var line = new Line2D
        {
            Points = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f) },
            Width = width,
            WidthCurve = curve,
            Gradient = gradient,
            DefaultColor = color,
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            Antialiased = true,
            Material = YuLuoYingHuaArt.Additive(),
        };
        AddChild(line);
        return line;
    }

    private void BuildHead()
    {
        var glowTexture = YuLuoYingHuaArt.Load(YuLuoYingHuaArt.GlowPath);
        if (glowTexture != null)
        {
            float scale = 420f / glowTexture.GetWidth();
            _headGlow = new Sprite2D
            {
                Texture = glowTexture,
                Material = YuLuoYingHuaArt.Additive(),
                Modulate = new Color(0.48f, 0.80f, 1f, 0.52f),
                Scale = Vector2.One * scale,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(_headGlow);
        }

        var feather = YuLuoYingHuaArt.Load(YuLuoYingHuaArt.FeatherPath);
        var bloom = YuLuoYingHuaArt.Load(YuLuoYingHuaArt.FeatherBloomPath);
        if (feather == null) return;

        _featherScale = FeatherHeadLength / (feather.GetWidth() * 1.258f);
        _trailScale = _featherScale * 0.42f;

        if (bloom != null)
        {
            _headFeatherBloom = new Sprite2D
            {
                Texture = bloom,
                Material = YuLuoYingHuaArt.Additive(),
                Modulate = new Color(0.52f, 0.80f, 1f, 0.60f),
                Rotation = DownwardFeatherRotation,
                Scale = Vector2.One * (_featherScale * 1.12f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(_headFeatherBloom);
        }

        _headFeather = new Sprite2D
        {
            Texture = feather,
            Material = YuLuoYingHuaArt.Additive(),
            Modulate = new Color(0.80f, 0.94f, 1f, 0.92f),
            Rotation = DownwardFeatherRotation,
            Scale = Vector2.One * _featherScale,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(_headFeather);

        _trailFeatherA = new Sprite2D
        {
            Texture = feather,
            Material = YuLuoYingHuaArt.Additive(),
            Modulate = new Color(0.80f, 0.94f, 1f, 0.55f),
            Rotation = DownwardFeatherRotation - 0.35f,
            Scale = Vector2.One * _trailScale,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(_trailFeatherA);

        _trailFeatherB = new Sprite2D
        {
            Texture = feather,
            Material = YuLuoYingHuaArt.Additive(),
            Modulate = new Color(0.80f, 0.94f, 1f, 0.40f),
            Rotation = DownwardFeatherRotation + 0.42f,
            Scale = Vector2.One * (_trailScale * 0.82f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(_trailFeatherB);
    }

    public override void _Process(double delta)
    {
        if (_landed) return;
        _elapsed += (float)delta;
        UpdateVisuals(_elapsed);
    }

    private void UpdateVisuals(float elapsed)
    {
        float t = Mathf.Clamp(elapsed / _fallSeconds, 0f, 1f);
        // Accelerate into the strike: the beam picks up speed as it plunges onto the row.
        float eased = Mathf.Pow(t, 1.65f);
        float headY = -SkyDrop * (1f - eased);

        // The beam trails behind the head and is clipped above the entry point of the screen.
        float tailY = Mathf.Max(headY - BeamTail, -SkyDrop - 420f);
        var points = new[] { new Vector2(0f, tailY), new Vector2(0f, headY) };
        if (_beamWide != null) _beamWide.Points = points;
        if (_beamMid != null) _beamMid.Points = points;
        if (_beamCore != null) _beamCore.Points = points;

        if (_headGlow != null)
        {
            float pulse = 1f + Mathf.Sin(elapsed * 34f) * 0.08f;
            _headGlow.Position = new Vector2(0f, headY);
            _headGlow.Scale = Vector2.One * (420f / _headGlow.Texture!.GetWidth() * (0.85f + 0.25f * eased) * pulse);
        }

        // The feather head is centered slightly above the beam tip so its tip is the leading point.
        float featherLead = _headFeather != null ? _headFeather.Texture!.GetWidth() * 1.258f * _featherScale * 0.42f : 0f;
        Vector2 headPos = new(0f, headY - featherLead * 0.55f);
        if (_headFeather != null) _headFeather.Position = headPos;
        if (_headFeatherBloom != null) _headFeatherBloom.Position = headPos;

        if (_trailFeatherA != null)
        {
            _trailFeatherA.Position = new Vector2(-26f + Mathf.Sin(elapsed * 20f) * 6f, headY - 150f);
        }
        if (_trailFeatherB != null)
        {
            _trailFeatherB.Position = new Vector2(24f + Mathf.Cos(elapsed * 17f) * 6f, headY - 230f);
        }
    }

    /// <summary>The beam reached the enemy row: the director spawns the shared burst in its place.</summary>
    public void Land()
    {
        if (_landed) return;
        _landed = true;
        this.QueueFreeSafely();
    }

    /// <summary>Interrupted before landing: drop the beam with a tiny fade.</summary>
    public void Dissolve()
    {
        if (_landed) return;
        _landed = true;
        SetProcess(false);

        var tween = CreateTween();
        tween.TweenProperty(this, "modulate:a", 0f, 0.10f);
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }
}
