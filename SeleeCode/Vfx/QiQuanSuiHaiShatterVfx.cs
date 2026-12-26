using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Seventh-punch cinematic of 「七拳碎海」. Hairline fractures first spread through the darkened
/// battlefield; on <see cref="Break"/> a white-blue pressure core tears the ocean surface into
/// seven massive, irregular slabs and many smaller plate fragments. The fragments grow as they
/// fly outward, reading as debris rushing toward the camera like the reference at 02:26–02:29.
/// Unlike 「如朝露」 these are opaque, blocky ocean plates with one lit cut edge, not spear-like
/// crystals; no butterfly, water wave, blade or expanding crystal ring is used.
/// </summary>
public partial class QiQuanSuiHaiShatterVfx : Node2D
{
    private sealed class Shard
    {
        public Node2D Root = null!;
        public Vector2 Origin;
        public Vector2 Direction;
        public float Travel;
        public float Delay;
        public float StartScale;
        public float EndScale;
        public float StartRotation;
        public float Spin;
        public float Life;
    }

    private sealed class Crack
    {
        public Line2D Glow = null!;
        public Line2D Core = null!;
        public float Delay;
    }

    private readonly List<Shard> _shards = [];
    private readonly List<Crack> _cracks = [];
    private readonly List<Polygon2D> _shafts = [];

    private Vector2 _center;
    private Vector2 _viewport = new(1920f, 1080f);
    private Node2D? _backRoot;
    private ColorRect? _flash;
    private Sprite2D? _core;
    private float _elapsed;
    private float _impactAt;
    private bool _broken;
    private bool _freed;

    public static QiQuanSuiHaiShatterVfx Create(Vector2 center, Vector2 viewport)
    {
        return new QiQuanSuiHaiShatterVfx { _center = center, _viewport = viewport };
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
        BuildFlash();
        BuildCore();
        BuildCracks();
        BuildShards();
        ApplyTimeline();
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

    public void Break()
    {
        if (_broken || _freed) return;
        _broken = true;
        _impactAt = _elapsed;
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
        _backRoot = new Node2D { Name = "QiQuanSuiHaiPressureShafts" };
        room.BackCombatVfxContainer.AddChildSafely(_backRoot);
        _backRoot.GlobalPosition = _center;

        var rng = new RandomNumberGenerator { Seed = 7017 };
        float diagonal = _viewport.Length();
        for (int i = 0; i < 18; i++)
        {
            float angle = Mathf.Tau * i / 18f + rng.RandfRange(-0.10f, 0.10f);
            float length = diagonal * rng.RandfRange(0.54f, 0.94f);
            float halfWidth = rng.RandfRange(18f, 62f);
            var shaft = new Polygon2D
            {
                Rotation = angle,
                Polygon =
                [
                    new Vector2(8f, -3f),
                    new Vector2(length, -halfWidth),
                    new Vector2(length * 1.06f, 0f),
                    new Vector2(length, halfWidth),
                    new Vector2(8f, 3f),
                ],
                Color = new Color(0.28f, 0.72f, 1f, 0f),
                Material = QiQuanSuiHaiArt.Additive(),
            };
            _backRoot.AddChildSafely(shaft);
            _shafts.Add(shaft);
        }
    }

    private void BuildFlash()
    {
        _flash = new ColorRect
        {
            Position = -_viewport * 0.5f,
            Size = _viewport,
            Color = new Color(0.70f, 0.92f, 1f),
            Modulate = new Color(1f, 1f, 1f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(_flash);
    }

    private void BuildCore()
    {
        var texture = QiQuanSuiHaiArt.LoadGlow();
        if (texture == null) return;
        _core = new Sprite2D
        {
            Texture = texture,
            Material = QiQuanSuiHaiArt.Additive(),
            Scale = Vector2.One * (80f / texture.GetWidth()),
            Modulate = new Color(0.76f, 0.95f, 1f, 0f),
        };
        AddChild(_core);
    }

    private void BuildCracks()
    {
        var rng = new RandomNumberGenerator { Seed = 7021 };
        for (int i = 0; i < 13; i++)
        {
            float angle = Mathf.Tau * i / 13f + rng.RandfRange(-0.12f, 0.12f);
            float length = rng.RandfRange(260f, 670f);
            var points = new Vector2[6];
            for (int j = 0; j < points.Length; j++)
            {
                float distance = Mathf.Lerp(10f, length, j / (float)(points.Length - 1));
                float side = j == 0 ? 0f : rng.RandfRange(-27f, 27f) * Mathf.Sin(j * 1.9f);
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                points[j] = direction * distance + direction.Orthogonal() * side;
            }
            var glow = QiQuanSuiHaiArt.MakeLine(this, new Color(0.10f, 0.64f, 1f, 0f), 8f, additive: true);
            var core = QiQuanSuiHaiArt.MakeLine(this, new Color(0.80f, 0.97f, 1f, 0f), 1.7f, additive: true);
            glow.Points = points;
            core.Points = points;
            _cracks.Add(new Crack { Glow = glow, Core = core, Delay = i % 4 * 0.018f });
        }
    }

    private void BuildShards()
    {
        var rng = new RandomNumberGenerator { Seed = 7077 };
        // Seven large slabs are the visual signature: the sea itself breaks into seven plates.
        for (int i = 0; i < 7; i++)
        {
            float angle = Mathf.Tau * i / 7f - 0.36f + rng.RandfRange(-0.11f, 0.11f);
            AddShard(rng, angle, major: true, index: i);
        }
        for (int i = 0; i < 34; i++)
        {
            float angle = rng.RandfRange(0f, Mathf.Tau);
            AddShard(rng, angle, major: false, index: i);
        }
    }

    private void AddShard(RandomNumberGenerator rng, float angle, bool major, int index)
    {
        var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        float radius = major ? rng.RandfRange(90f, 155f) : rng.RandfRange(14f, 48f);
        int vertexCount = major ? 5 + index % 3 : 3 + index % 2;
        var points = new Vector2[vertexCount];
        for (int i = 0; i < vertexCount; i++)
        {
            float a = Mathf.Tau * i / vertexCount + rng.RandfRange(-0.17f, 0.17f);
            float r = radius * rng.RandfRange(0.64f, 1.18f);
            points[i] = new Vector2(Mathf.Cos(a) * r * rng.RandfRange(0.80f, 1.24f), Mathf.Sin(a) * r);
        }

        var root = new Node2D { Modulate = new Color(1f, 1f, 1f, 0f) };
        AddChild(root);
        root.AddChild(new Polygon2D
        {
            Polygon = points,
            Color = new Color(
                rng.RandfRange(0.004f, 0.015f),
                rng.RandfRange(0.018f, 0.050f),
                rng.RandfRange(0.050f, 0.125f),
                0.99f),
        });

        // A broad, dark-blue facet gives each plate thickness without making it a glowing crystal.
        var facetPoints = new Vector2[Mathf.Min(4, vertexCount)];
        for (int i = 0; i < facetPoints.Length; i++)
        {
            facetPoints[i] = points[i] * 0.91f;
        }
        root.AddChild(new Polygon2D
        {
            Polygon = facetPoints,
            Color = new Color(0.025f, 0.15f, 0.25f, major ? 0.58f : 0.42f),
        });

        // Only one cut edge catches the pressure-core light; a full outline would read as crystal.
        var rim = QiQuanSuiHaiArt.MakeLine(
            root,
            new Color(0.50f, 0.88f, 1f, major ? 0.76f : 0.58f),
            major ? 3.2f : 1.5f,
            additive: true);
        rim.Points = [points[0] * 0.98f, points[1] * 0.98f];

        float originDistance = major ? rng.RandfRange(12f, 68f) : rng.RandfRange(0f, 115f);
        _shards.Add(new Shard
        {
            Root = root,
            Origin = direction * originDistance,
            Direction = direction,
            Travel = major ? rng.RandfRange(680f, 1120f) : rng.RandfRange(520f, 1380f),
            Delay = major ? rng.RandfRange(0f, 0.045f) : rng.RandfRange(0f, 0.13f),
            StartScale = major ? 0.10f : 0.16f,
            EndScale = major ? rng.RandfRange(1.55f, 2.65f) : rng.RandfRange(0.65f, 1.85f),
            StartRotation = rng.RandfRange(-Mathf.Pi, Mathf.Pi),
            Spin = rng.RandfRange(-1.25f, 1.25f) * (major ? 0.65f : 1.5f),
            Life = major ? rng.RandfRange(1.05f, 1.32f) : rng.RandfRange(0.74f, 1.18f),
        });
    }

    private void ApplyTimeline()
    {
        float sinceImpact = _broken ? Mathf.Max(_elapsed - _impactAt, 0f) : -1f;
        ApplyCracks(sinceImpact);
        ApplyFlashAndCore(sinceImpact);
        ApplyShards(_shards, sinceImpact);
    }

    private void ApplyCracks(float sinceImpact)
    {
        foreach (var crack in _cracks)
        {
            float alpha;
            float scale;
            if (!_broken)
            {
                float u = QiQuanSuiHaiArt.SmoothStep((_elapsed - crack.Delay) / 0.24f);
                alpha = u * 0.75f;
                scale = Mathf.Lerp(0.04f, 1f, QiQuanSuiHaiArt.EaseOutCubic(u));
            }
            else
            {
                alpha = 0.88f * (1f - QiQuanSuiHaiArt.SmoothStep(sinceImpact / 0.19f));
                scale = 1f + sinceImpact * 0.38f;
            }
            crack.Glow.Scale = Vector2.One * scale;
            crack.Core.Scale = Vector2.One * scale;
            crack.Glow.Modulate = new Color(1f, 1f, 1f, alpha * 0.70f);
            crack.Core.Modulate = new Color(1f, 1f, 1f, alpha);
        }
    }

    private void ApplyFlashAndCore(float sinceImpact)
    {
        if (_flash != null)
        {
            float alpha = 0f;
            if (sinceImpact >= 0f)
            {
                float rise = QiQuanSuiHaiArt.SmoothStep(sinceImpact / 0.025f);
                float fall = 1f - QiQuanSuiHaiArt.SmoothStep((sinceImpact - 0.035f) / 0.22f);
                alpha = rise * fall * 0.78f;
            }
            _flash.Modulate = new Color(1f, 1f, 1f, alpha);
        }

        if (_core != null)
        {
            float alpha = 0f;
            float diameter = 70f;
            if (sinceImpact >= 0f)
            {
                float expand = QiQuanSuiHaiArt.EaseOutQuart(sinceImpact / 0.32f);
                diameter = Mathf.Lerp(90f, 1280f, expand);
                alpha = (1f - QiQuanSuiHaiArt.SmoothStep((sinceImpact - 0.10f) / 0.48f)) * 0.95f;
            }
            _core.Scale = Vector2.One * (diameter / _core.Texture.GetWidth());
            _core.Modulate = new Color(0.76f, 0.95f, 1f, alpha);
        }

        float shaftAlpha = sinceImpact < 0f
            ? 0f
            : QiQuanSuiHaiArt.SmoothStep(sinceImpact / 0.045f)
                * (1f - QiQuanSuiHaiArt.SmoothStep((sinceImpact - 0.18f) / 0.58f));
        foreach (var shaft in _shafts)
        {
            shaft.Modulate = new Color(1f, 1f, 1f, shaftAlpha * 0.22f);
            shaft.Scale = new Vector2(Mathf.Lerp(0.10f, 1f, QiQuanSuiHaiArt.EaseOutQuart(Mathf.Max(sinceImpact, 0f) / 0.36f)), 1f);
        }
    }

    private static void ApplyShards(List<Shard> shards, float sinceImpact)
    {
        foreach (var shard in shards)
        {
            float u = (sinceImpact - shard.Delay) / shard.Life;
            if (u <= 0f || u >= 1f)
            {
                shard.Root.Modulate = new Color(1f, 1f, 1f, 0f);
                continue;
            }
            float move = QiQuanSuiHaiArt.EaseOutQuart(u);
            shard.Root.Position = shard.Origin + shard.Direction * (shard.Travel * move);
            shard.Root.Rotation = shard.StartRotation + shard.Spin * move;
            float scale = Mathf.Lerp(shard.StartScale, shard.EndScale, QiQuanSuiHaiArt.EaseOutCubic(u));
            shard.Root.Scale = Vector2.One * scale;
            float appear = QiQuanSuiHaiArt.SmoothStep(u / 0.035f);
            float disappear = 1f - QiQuanSuiHaiArt.SmoothStep((u - 0.72f) / 0.28f);
            shard.Root.Modulate = new Color(1f, 1f, 1f, appear * disappear);
        }
    }
}
