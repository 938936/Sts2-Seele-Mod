using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// The crimson spinning ring of 「暗潮」: the orb extracted from the card art plus a blurred bloom,
/// additive motion ghosts and a tapered crimson ribbon that follows its curved flight path.
///
/// The presentation drives the global position along each bounce arc; this node only handles spin,
/// pulse, afterimages and the trail, so a new bounce can reuse the same orb without recreating it.
/// </summary>
public partial class AnChaoOrbVfx : Node2D
{
    private const string OrbPath = MainFile.ResPath + "/images/scenes/vfx/an_chao_orb.png";
    private const string BloomPath = MainFile.ResPath + "/images/scenes/vfx/an_chao_orb_bloom.png";

    /// <summary>How long the afterimage / trail history is kept (a little longer than one 0.12s bounce).</summary>
    private const float TrailLifeSeconds = 0.16f;

    private const int GhostCount = 4;
    private static readonly float[] GhostAges = { 0.020f, 0.045f, 0.070f, 0.095f };
    private static readonly float[] GhostAlphas = { 0.34f, 0.24f, 0.16f, 0.10f };

    private struct TrailSample
    {
        public Vector2 Position;
        public float Rotation;
        public float Age;
    }

    private readonly List<TrailSample> _history = new();
    private readonly List<Sprite2D> _ghosts = new();
    private readonly List<Line2D> _trailLines = new();

    private Sprite2D? _core;
    private Sprite2D? _bloom;
    private Texture2D? _orbTexture;
    private float _textureWidth = 880f;
    private float _orbWidth = 190f;
    private float _baseScale = 0.2f;

    private float _age;
    private float _spin;
    private float _spinSpeed = 10f;
    private float _kick;
    private bool _dissolving;

    /// <param name="start">Initial world position (the caster's hand on the first launch).</param>
    /// <param name="orbWidth">Fixed on-screen width of the orb texture, independent of enemy size.</param>
    public static AnChaoOrbVfx Create(Vector2 start, float orbWidth)
    {
        return new AnChaoOrbVfx { _orbWidth = orbWidth, _kick = 0.25f, GlobalPosition = start };
    }

    public override void _Ready()
    {
        _orbTexture = LoadTexture(OrbPath);
        var bloomTexture = LoadTexture(BloomPath);

        if (_orbTexture != null)
        {
            _textureWidth = _orbTexture.GetWidth();
            _baseScale = _orbWidth / _textureWidth;
        }

        BuildTrail();
        BuildGhosts();

        if (bloomTexture != null)
        {
            _bloom = new Sprite2D
            {
                Texture = bloomTexture,
                Material = Additive(),
                Modulate = new Color(1f, 0.52f, 0.46f, 0.62f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(_bloom);
        }

        if (_orbTexture != null)
        {
            _core = new Sprite2D
            {
                Texture = _orbTexture,
                Material = Additive(),
                Modulate = new Color(1f, 0.95f, 0.93f, 1f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(_core);
        }

        UpdateVisuals();
    }

    private void BuildTrail()
    {
        // Nested additive ribbons: wide red haze -> soft glow -> bright body -> white-hot core.
        float baseWidth = _orbWidth * 0.44f;
        _trailLines.Add(MakeTrailLine(baseWidth, new Color(0.95f, 0.10f, 0.08f, 0.10f)));
        _trailLines.Add(MakeTrailLine(baseWidth * 0.62f, new Color(1.0f, 0.18f, 0.12f, 0.22f)));
        _trailLines.Add(MakeTrailLine(baseWidth * 0.28f, new Color(1.0f, 0.36f, 0.24f, 0.72f)));
        _trailLines.Add(MakeTrailLine(baseWidth * 0.10f, new Color(1.0f, 0.86f, 0.78f, 0.92f)));
    }

    private Line2D MakeTrailLine(float width, Color color)
    {
        var curve = new Curve();
        curve.MinValue = 0f;
        curve.MaxValue = 1f;
        curve.AddPoint(new Vector2(0f, 0.08f));
        curve.AddPoint(new Vector2(0.55f, 0.55f));
        curve.AddPoint(new Vector2(0.88f, 0.90f));
        curve.AddPoint(new Vector2(1f, 1f));

        var gradient = new Gradient();
        gradient.AddPoint(0f, new Color(color.R, color.G, color.B, 0f));
        gradient.AddPoint(0.35f, new Color(color.R, color.G, color.B, color.A * 0.45f));
        gradient.AddPoint(0.75f, new Color(color.R, color.G, color.B, color.A * 0.85f));
        gradient.AddPoint(1f, new Color(color.R, color.G, color.B, color.A));

        var line = new Line2D
        {
            Width = width,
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
        // Trail is added first so it draws behind ghosts and the core without using negative ZIndex:
        // a negative ZIndex would drop it behind the whole combat scene (the container is at z = 0).
        AddChild(line);
        return line;
    }

    private void BuildGhosts()
    {
        if (_orbTexture == null) return;

        for (int i = 0; i < GhostCount; i++)
        {
            var ghost = new Sprite2D
            {
                Texture = _orbTexture,
                Material = Additive(),
                Modulate = new Color(1f, 0.42f, 0.34f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
                Scale = Vector2.One * (_baseScale * (0.94f - i * 0.06f)),
                Visible = false,
            };
            AddChild(ghost);
            _ghosts.Add(ghost);
        }
    }

    /// <summary>Start a new ricochet arc: reset the trail, kick the pulse and spin a little faster.</summary>
    public void BeginBounce(Vector2 from, int bounceIndex)
    {
        if (_dissolving) return;
        GlobalPosition = from;
        _history.Clear();
        _history.Add(new TrailSample { Position = from, Rotation = _spin, Age = 0f });
        _spinSpeed = 10.5f + bounceIndex * 0.7f;
        _kick = 0.26f;
    }

    /// <summary>The orb reached the target: snap to its centre and pulse on the hit frame.</summary>
    public void Arrive(Vector2 point)
    {
        if (_dissolving) return;
        GlobalPosition = point;
        _kick = 0.34f;
    }

    public override void _Process(double delta)
    {
        if (_dissolving) return;

        float dt = (float)delta;
        _age += dt;
        _spin += dt * _spinSpeed;
        _kick = Mathf.MoveToward(_kick, 0f, dt * 1.8f);

        // Age and append the trail history. The oldest sample fades out first.
        for (int i = 0; i < _history.Count; i++)
        {
            var sample = _history[i];
            sample.Age += dt;
            _history[i] = sample;
        }
        // _history is ordered newest (index 0) -> oldest, so insert the current sample at the front.
        _history.Insert(0, new TrailSample { Position = GlobalPosition, Rotation = _spin, Age = 0f });
        _history.RemoveAll(s => s.Age > TrailLifeSeconds);

        UpdateVisuals();
    }

    private void UpdateVisuals()
    {
        float pulse = 1f + Mathf.Sin(_age * 17f) * 0.035f;
        if (_core != null)
        {
            _core.Rotation = _spin;
            _core.Scale = Vector2.One * (_baseScale * (pulse + _kick));
        }

        if (_bloom != null)
        {
            _bloom.Rotation = _spin * 0.55f;
            float bloomPulse = 1f + Mathf.Sin(_age * 13f + 0.8f) * 0.06f;
            _bloom.Scale = Vector2.One * (_baseScale * 1.12f * (bloomPulse + _kick * 0.8f));
        }

        UpdateGhosts();
        UpdateTrail();
    }

    private void UpdateGhosts()
    {
        for (int i = 0; i < _ghosts.Count; i++)
        {
            var ghost = _ghosts[i];
            if (!GodotObject.IsInstanceValid(ghost)) continue;

            if (!TrySample(GhostAges[i], out Vector2 pos, out float rot))
            {
                ghost.Visible = false;
                continue;
            }

            ghost.Visible = true;
            // History stores world positions; the orb node itself is already at GlobalPosition.
            ghost.Position = pos - GlobalPosition;
            ghost.Rotation = rot;
            ghost.Modulate = new Color(1f, 0.42f, 0.34f, GhostAlphas[i]);
        }
    }

    private bool TrySample(float age, out Vector2 pos, out float rot)
    {
        pos = Vector2.Zero;
        rot = 0f;
        if (_history.Count == 0) return false;

        // _history is ordered newest (index 0) -> oldest.
        if (_history[^1].Age < age) return false;

        for (int i = 0; i < _history.Count; i++)
        {
            if (_history[i].Age >= age)
            {
                if (i == 0)
                {
                    pos = _history[0].Position;
                    rot = _history[0].Rotation;
                    return true;
                }

                TrailSample newer = _history[i - 1];
                TrailSample older = _history[i];
                float span = Mathf.Max(older.Age - newer.Age, 0.0001f);
                float t = Mathf.Clamp((age - newer.Age) / span, 0f, 1f);
                pos = newer.Position.Lerp(older.Position, t);
                rot = Mathf.LerpAngle(newer.Rotation, older.Rotation, t);
                return true;
            }
        }

        return false;
    }

    private void UpdateTrail()
    {
        bool visible = _history.Count >= 3 && _history[^1].Age > 0.035f;
        if (visible)
        {
            // Ignore stationary history when the orb sits on a target between hits.
            Vector2 newest = _history[0].Position;
            Vector2 oldest = _history[^1].Position;
            visible = newest.DistanceTo(oldest) > 8f;
        }

        foreach (var line in _trailLines)
        {
            if (!GodotObject.IsInstanceValid(line)) continue;
            line.Visible = visible;
            if (!visible) continue;

            // Points run tail (oldest) -> head (newest), matching the width curve and gradient.
            // They are local to this orb node, so subtract its current world position.
            Vector2 origin = GlobalPosition;
            line.ClearPoints();
            for (int i = _history.Count - 1; i >= 0; i--)
            {
                line.AddPoint(_history[i].Position - origin);
            }
        }
    }

    /// <summary>Fade the orb and its trail out, then free the node.</summary>
    public void Dissolve(float seconds)
    {
        if (_dissolving) return;
        _dissolving = true;
        SetProcess(false);

        var tween = CreateTween();
        tween.TweenProperty(this, "modulate:a", 0f, Mathf.Max(seconds, 0.01f));
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    private static CanvasItemMaterial Additive()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    private static Texture2D? LoadTexture(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("Missing AnChao orb VFX texture: " + path);
            return null;
        }

        return ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
    }
}
