using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// The phantom scythe of 「跨过黑夜的晨曦」: a translucent blue scythe is raised above-left of the
/// target, swings over the top and comes down onto it. The blade's cutting edge leads the motion and
/// a semicircular trail of blade light follows right behind it, ending on the target center at
/// <see cref="ImpactSeconds"/>.
///
/// The trail is drawn procedurally as a tapered ring band (three additive <see cref="Line2D"/>
/// layers) along the very circle the blade cuts, so the light always sits behind the blade instead of
/// being a separate crescent sprite. The whole swing is driven by one clock in <see cref="_Process"/>,
/// which keeps the weapon, the blade light and the hit frame in sync.
/// </summary>
public partial class KuaGuoHeiYeSlashVfx : Node2D
{
    private const string ScythePath = MainFile.ResPath + "/images/scenes/vfx/kua_guo_hei_ye_scythe.png";
    private const string ScytheBloomPath = MainFile.ResPath + "/images/scenes/vfx/kua_guo_hei_ye_scythe_bloom.png";

    /// <summary>Time from the card being played to the blade light hitting the target.</summary>
    public const float ImpactSeconds = 0.42f;

    /// <summary>How long the cut keeps fading after the hit.</summary>
    public const float FadeSeconds = 0.30f;

    /// <summary>The scythe is raised for a moment before the cut starts.</summary>
    private const float WindupSeconds = 0.14f;

    // Swing geometry. The pivot sits below-left of the target; the cutting edge travels clockwise
    // from the lower-left, over the top, and descends onto the target at ~55 degrees below
    // horizontal, which gives the semicircular "overhead" arc.
    private const float EndDirectionRadians = -0.206f; // target direction from the pivot (-11.8 deg)
    private const float SweepRadians = 3.02f;          // arc length (~173 degrees, a semicircle)

    // Fixed size, relative to the reference height passed in by the presentation (the target's own
    // hitbox is deliberately ignored so the slash never grows or shrinks with the enemy). The arc
    // radius was increased by 60% on request.
    private const float BaseRadiusPerTargetHeight = 0.93f;
    private const float BaseMinRadius = 230f;
    private const float BaseMaxRadius = 330f;
    private const float SizeScale = 1.6f;

    // Anchors in the scythe texture, as fractions of its size (measured on the source art):
    // the grip at the bottom of the pole and the middle of the bright cutting edge. The sprites are
    // drawn horizontally mirrored (FlipH) so the blade is NOT hooked backwards - with the mirrored
    // art the sharp end of the blade leads the clockwise swing and faces the target, so the U
    // anchors are mirrored too (1 - U).
    private const float GripU = 1f - 0.270f;
    private const float GripV = 0.950f;
    private const float CutU = 1f - 0.380f;
    private const float CutV = 0.185f;

    private const int TrailSteps = 72;
    private const float TrailFadeStart = 0.04f;

    private Vector2 _hitPoint;
    private float _size;

    private Vector2 _pivot;
    private float _radius;
    private float _thetaStart;
    private float _thetaEnd;
    private float _spanAngle;
    private float _scytheScale;

    private Node2D? _scythePivot;
    private Sprite2D? _scythe;
    private Sprite2D? _scytheBloom;
    private readonly List<Line2D> _trailLines = new();

    private float _age;
    private bool _dissolving;

    /// <param name="hitPoint">Center of the target, where the cutting edge lands.</param>
    /// <param name="size">Reference height for the effect; the presentation passes a fixed value so
    /// the slash is the same size against every enemy.</param>
    public static KuaGuoHeiYeSlashVfx Create(Vector2 hitPoint, float size)
    {
        return new KuaGuoHeiYeSlashVfx { _hitPoint = hitPoint, _size = size };
    }

    public override void _Ready()
    {
        var scytheTexture = LoadTexture(ScythePath);
        if (scytheTexture == null)
        {
            this.QueueFreeSafely();
            return;
        }

        _radius = Mathf.Clamp(_size * BaseRadiusPerTargetHeight, BaseMinRadius, BaseMaxRadius) * SizeScale;
        _thetaEnd = EndDirectionRadians;
        _thetaStart = _thetaEnd - SweepRadians;
        _pivot = _hitPoint - new Vector2(Mathf.Cos(_thetaEnd), Mathf.Sin(_thetaEnd)) * _radius;

        float textureWidth = scytheTexture.GetWidth();
        float textureHeight = scytheTexture.GetHeight();
        var gripPx = new Vector2(textureWidth * GripU, textureHeight * GripV);
        var cutPx = new Vector2(textureWidth * CutU, textureHeight * CutV);
        var cutVector = cutPx - gripPx;
        _scytheScale = _radius / cutVector.Length();
        _spanAngle = Mathf.Atan2(cutVector.Y, cutVector.X);

        // Trail first so the weapon draws over it.
        BuildTrail();
        BuildScythe(scytheTexture, LoadTexture(ScytheBloomPath), gripPx);

        UpdatePose(0f);
    }

    private void BuildTrail()
    {
        // Nested additive bands (wide faint halo -> soft glow -> bright body -> white-hot core)
        // give the trail a soft falloff without needing a blurred texture.
        _trailLines.Add(MakeTrailLine(0.38f, new Color(0.14f, 0.42f, 1.0f, 0.10f)));
        _trailLines.Add(MakeTrailLine(0.25f, new Color(0.18f, 0.54f, 1.0f, 0.20f)));
        _trailLines.Add(MakeTrailLine(0.11f, new Color(0.45f, 0.84f, 1.0f, 0.90f)));
        _trailLines.Add(MakeTrailLine(0.040f, new Color(0.97f, 1.0f, 1.0f, 1.0f)));
    }

    private Line2D MakeTrailLine(float widthFactor, Color color)
    {
        // Thin tail, full width at the blade.
        var curve = new Curve();
        curve.MinValue = 0f;
        curve.MaxValue = 1f;
        curve.AddPoint(new Vector2(0f, 0.16f));
        curve.AddPoint(new Vector2(0.55f, 0.62f));
        curve.AddPoint(new Vector2(0.85f, 0.92f));
        curve.AddPoint(new Vector2(1f, 1f));

        // Fade in from the tail so the start of the arc does not look cut off.
        var gradient = new Gradient();
        gradient.AddPoint(0f, new Color(color.R, color.G, color.B, 0f));
        gradient.AddPoint(0.28f, new Color(color.R, color.G, color.B, color.A * 0.40f));
        gradient.AddPoint(0.65f, new Color(color.R, color.G, color.B, color.A * 0.82f));
        gradient.AddPoint(1f, new Color(color.R, color.G, color.B, color.A));

        var line = new Line2D
        {
            Position = _pivot,
            Width = _radius * widthFactor,
            WidthCurve = curve,
            Gradient = gradient,
            DefaultColor = color,
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            Antialiased = true,
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
            Visible = false,
        };
        AddChild(line);
        return line;
    }

    private void BuildScythe(Texture2D texture, Texture2D? bloomTexture, Vector2 gripPx)
    {
        // The grip is the swing pivot; the sprite is shifted so the grip sits on the pivot origin
        // (Sprite2D is centered by default, so offset by the grip's distance from the texture center).
        _scythePivot = new Node2D { Position = _pivot };
        AddChild(_scythePivot);

        var centerPx = new Vector2(texture.GetWidth() * 0.5f, texture.GetHeight() * 0.5f);
        Vector2 local = (centerPx - gripPx) * _scytheScale;

        _scythe = MakeSprite(texture, new Color(0.72f, 0.92f, 1f, 0f), _scytheScale);
        _scythe.FlipH = true;
        _scythe.Position = local;
        _scythePivot.AddChild(_scythe);

        // The bloom layer is the same picture on a symmetrically padded canvas, so the same
        // transform lines it up with the core sprite.
        if (bloomTexture != null)
        {
            _scytheBloom = MakeSprite(bloomTexture, new Color(0.30f, 0.72f, 1f, 0f), _scytheScale);
            _scytheBloom.FlipH = true;
            _scytheBloom.Position = local;
            _scytheBloom.ZIndex = -1;
            _scythePivot.AddChild(_scytheBloom);
        }
    }

    public override void _Process(double delta)
    {
        if (_dissolving) return;

        _age += (float)delta;
        UpdatePose(_age);

        if (_age > ImpactSeconds + TrailFadeStart + FadeSeconds + 0.10f)
        {
            this.QueueFreeSafely();
        }
    }

    private void UpdatePose(float age)
    {
        float theta;
        if (age <= WindupSeconds)
        {
            theta = _thetaStart;
        }
        else if (age >= ImpactSeconds)
        {
            theta = _thetaEnd;
        }
        else
        {
            float u = (age - WindupSeconds) / (ImpactSeconds - WindupSeconds);
            // Slow windup, whipping finish: the blade accelerates into the target.
            theta = _thetaStart + (_thetaEnd - _thetaStart) * Mathf.Pow(u, 2.2f);
        }

        if (_scythePivot != null)
        {
            _scythePivot.Rotation = theta - _spanAngle;
        }

        float scytheAlpha;
        if (age < 0.10f)
        {
            scytheAlpha = Mathf.Lerp(0f, 0.95f, age / 0.10f);
        }
        else if (age < ImpactSeconds)
        {
            scytheAlpha = Mathf.Lerp(0.95f, 0.72f, (age - 0.10f) / (ImpactSeconds - 0.10f));
        }
        else
        {
            scytheAlpha = Mathf.Lerp(0.72f, 0f, Mathf.Clamp((age - ImpactSeconds) / 0.22f, 0f, 1f));
        }

        if (_scythe != null)
        {
            _scythe.Modulate = new Color(0.72f, 0.92f, 1f, scytheAlpha);
        }

        if (_scytheBloom != null)
        {
            _scytheBloom.Modulate = new Color(0.30f, 0.72f, 1f, scytheAlpha * 0.6f);
        }

        UpdateTrail(theta, age);
    }

    private void UpdateTrail(float theta, float age)
    {
        float fade;
        if (age <= WindupSeconds)
        {
            fade = 0f;
        }
        else if (age <= ImpactSeconds + TrailFadeStart)
        {
            fade = 1f;
        }
        else
        {
            fade = 1f - Mathf.Clamp((age - ImpactSeconds - TrailFadeStart) / FadeSeconds, 0f, 1f);
        }

        float span = theta - _thetaStart;
        bool visible = fade > 0.001f && span > 0.02f;

        foreach (var line in _trailLines)
        {
            if (line != null && GodotObject.IsInstanceValid(line))
            {
                line.Visible = visible;
            }
        }
        if (!visible) return;

        int steps = Mathf.Clamp(Mathf.CeilToInt(TrailSteps * Mathf.Clamp(span / SweepRadians, 0.08f, 1f)), 4, TrailSteps);

        foreach (var line in _trailLines)
        {
            if (line == null || !GodotObject.IsInstanceValid(line)) continue;

            line.ClearPoints();
            for (int i = 0; i <= steps; i++)
            {
                float angle = _thetaStart + span * i / steps;
                line.AddPoint(new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * _radius);
            }

            line.Modulate = new Color(1f, 1f, 1f, fade);
        }
    }

    /// <summary>Interrupted play: drop the weapon and the blade light without waiting out the hit.</summary>
    public void Dissolve()
    {
        if (_dissolving) return;
        _dissolving = true;
        SetProcess(false);

        var tween = CreateTween();
        tween.TweenProperty(this, "modulate:a", 0f, 0.10f);
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    private static Texture2D? LoadTexture(string path)
    {
        var texture = ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
        if (texture == null)
        {
            MainFile.Logger.Warn("Missing scythe slash VFX texture: " + path);
        }

        return texture;
    }

    private static Sprite2D MakeSprite(Texture2D texture, Color tint, float scale)
    {
        return new Sprite2D
        {
            Texture = texture,
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
            Modulate = tint,
            Scale = new Vector2(scale, scale),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
    }
}
