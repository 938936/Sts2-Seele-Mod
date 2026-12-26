using Godot;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Cast-side charge of 「七拳碎海」. Seven blocky knuckle seals arrive one at a time from a wide
/// arc and compress into a single white-blue point above the caster. The deliberately heavy,
/// angular fist glyphs and stepped timing distinguish this from the mod's rings, blades and water
/// waves. Everything is procedural; all dimensions are fixed.
/// </summary>
public partial class QiQuanSuiHaiChargeVfx : Node2D
{
    public const float ChargeSeconds = 0.70f;
    public const float TotalSeconds = 1.05f;

    private sealed class Seal
    {
        public Node2D Root = null!;
        public Line2D Pulse = null!;
        public Vector2 Start;
        public float Angle;
        public float Arrival;
    }

    private readonly List<Seal> _seals = [];
    private Vector2 _center;
    private Sprite2D? _core;
    private Line2D? _pressureGlow;
    private Line2D? _pressureCore;
    private float _elapsed;
    private bool _freed;

    public static QiQuanSuiHaiChargeVfx Create(Vector2 center)
    {
        return new QiQuanSuiHaiChargeVfx { _center = center };
    }

    public override void _Ready()
    {
        if (_freed)
        {
            QueueFree();
            return;
        }

        GlobalPosition = _center;
        BuildPressureSeam();
        BuildSeals();
        BuildCore();
        ApplyTimeline();
    }

    public override void _ExitTree()
    {
        _freed = true;
    }

    public override void _Process(double delta)
    {
        if (_freed) return;
        _elapsed += (float)delta;
        ApplyTimeline();
        if (_elapsed >= TotalSeconds)
        {
            _freed = true;
            QueueFree();
        }
    }

    private void BuildPressureSeam()
    {
        _pressureGlow = QiQuanSuiHaiArt.MakeLine(this, new Color(0.10f, 0.62f, 1f, 0f), 18f, additive: true);
        _pressureCore = QiQuanSuiHaiArt.MakeLine(this, new Color(0.80f, 0.98f, 1f, 0f), 2.4f, additive: true);
        Vector2[] points = [new(0f, -112f), new(0f, 112f)];
        _pressureGlow.Points = points;
        _pressureCore.Points = points;
    }

    private void BuildSeals()
    {
        for (int i = 0; i < 7; i++)
        {
            float angle = Mathf.Lerp(-2.72f, -0.42f, i / 6f);
            var start = new Vector2(Mathf.Cos(angle) * 188f, Mathf.Sin(angle) * 142f);
            var root = new Node2D { Position = start, Rotation = angle + Mathf.Pi * 0.5f };
            AddChild(root);

            Vector2[] fist =
            [
                new(-19f, 5f), new(-18f, -10f), new(-12f, -19f), new(-5f, -20f),
                new(0f, -16f), new(6f, -21f), new(13f, -19f), new(19f, -12f),
                new(18f, 7f), new(10f, 20f), new(-10f, 20f),
            ];
            root.AddChild(new Polygon2D
            {
                Polygon = fist,
                Color = new Color(0.018f, 0.075f, 0.17f, 0.94f),
            });
            var rim = QiQuanSuiHaiArt.MakeLine(root, new Color(0.38f, 0.88f, 1f, 0.88f), 2.2f, additive: true);
            rim.Points = [.. fist, fist[0]];
            rim.Closed = true;
            for (int knuckle = 0; knuckle < 3; knuckle++)
            {
                float x = -9f + knuckle * 9f;
                var groove = QiQuanSuiHaiArt.MakeLine(root, new Color(0.62f, 0.94f, 1f, 0.68f), 1.5f, additive: true);
                groove.Points = [new(x, -14f), new(x + 1f, -3f)];
            }
            var palm = QiQuanSuiHaiArt.MakeLine(root, new Color(0.20f, 0.65f, 1f, 0.60f), 2f, additive: true);
            palm.Points = [new(-10f, 7f), new(0f, 2f), new(11f, 7f)];

            var pulse = QiQuanSuiHaiArt.MakeLine(this, new Color(0.52f, 0.91f, 1f, 0f), 2.6f, additive: true);
            pulse.Points = QiQuanSuiHaiArt.PolygonCircle(34f, 8);
            pulse.Closed = true;
            _seals.Add(new Seal
            {
                Root = root,
                Pulse = pulse,
                Start = start,
                Angle = angle,
                Arrival = 0.08f + i * 0.078f,
            });
        }
    }

    private void BuildCore()
    {
        var texture = QiQuanSuiHaiArt.LoadGlow();
        if (texture == null) return;
        _core = new Sprite2D
        {
            Texture = texture,
            Material = QiQuanSuiHaiArt.Additive(),
            Scale = Vector2.One * (36f / texture.GetWidth()),
            Modulate = new Color(0.52f, 0.88f, 1f, 0f),
        };
        AddChild(_core);
    }

    private void ApplyTimeline()
    {
        float t = _elapsed;
        float master = 1f - QiQuanSuiHaiArt.SmoothStep((t - 0.79f) / (TotalSeconds - 0.79f));
        Modulate = new Color(1f, 1f, 1f, master);

        float charge = QiQuanSuiHaiArt.SmoothStep(t / ChargeSeconds);
        if (_pressureGlow != null && _pressureCore != null)
        {
            float seamAlpha = Mathf.Sin(Mathf.Clamp(t / 0.79f, 0f, 1f) * Mathf.Pi) * 0.75f;
            _pressureGlow.Modulate = new Color(1f, 1f, 1f, seamAlpha * 0.44f);
            _pressureCore.Modulate = new Color(1f, 1f, 1f, seamAlpha * 0.76f);
            float height = Mathf.Lerp(1f, 0.16f, charge);
            _pressureGlow.Scale = new Vector2(1f, height);
            _pressureCore.Scale = new Vector2(1f, height);
        }

        int arrived = 0;
        foreach (var seal in _seals)
        {
            float u = (t - seal.Arrival) / 0.24f;
            if (u <= 0f)
            {
                seal.Root.Position = seal.Start;
                seal.Root.Scale = Vector2.One * 0.62f;
                seal.Root.Modulate = new Color(1f, 1f, 1f, 0f);
            }
            else
            {
                float move = QiQuanSuiHaiArt.EaseOutQuart(u);
                seal.Root.Position = seal.Start.Lerp(Vector2.Zero, move);
                seal.Root.Rotation = Mathf.Lerp(seal.Angle + Mathf.Pi * 0.5f, seal.Angle + Mathf.Pi * 1.5f, move);
                seal.Root.Scale = Vector2.One * Mathf.Lerp(0.62f, 0.20f, move);
                float appear = QiQuanSuiHaiArt.SmoothStep(u / 0.18f);
                float vanish = 1f - QiQuanSuiHaiArt.SmoothStep((u - 0.86f) / 0.22f);
                seal.Root.Modulate = new Color(1f, 1f, 1f, appear * vanish);
                if (u >= 1f) arrived++;
            }

            float pulseAge = t - seal.Arrival - 0.24f;
            if (pulseAge <= 0f || pulseAge >= 0.30f)
            {
                seal.Pulse.Modulate = new Color(1f, 1f, 1f, 0f);
            }
            else
            {
                float p = pulseAge / 0.30f;
                seal.Pulse.Scale = Vector2.One * Mathf.Lerp(0.22f, 1.25f, QiQuanSuiHaiArt.EaseOutCubic(p));
                seal.Pulse.Modulate = new Color(1f, 1f, 1f, (1f - p) * 0.72f);
            }
        }

        if (_core != null)
        {
            float lockFlash = Mathf.Exp(-Mathf.Max(t - ChargeSeconds, 0f) * 8f) * (t >= ChargeSeconds ? 1f : 0f);
            float diameter = 42f + arrived * 11f + lockFlash * 92f;
            float baseWidth = _core.Texture.GetWidth();
            _core.Scale = Vector2.One * (diameter / baseWidth);
            _core.Modulate = new Color(0.64f, 0.91f, 1f, Mathf.Min(0.96f, 0.10f + arrived * 0.105f + lockFlash * 0.45f));
        }
    }
}
