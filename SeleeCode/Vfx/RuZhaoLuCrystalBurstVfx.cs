using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Crystal burst of "如朝露，消散于晨曦", following the card art: a bright core with long deep-blue
/// crystal shards and pale-blue light streaks radiating outward from the middle of the enemy group.
/// The shards shoot out over 0.25s, hold for a beat, then the whole burst fades out.
///
/// Built from <see cref="Polygon2D"/> shards plus one additive glow sprite, so there is no
/// silhouette/outline — only the shards themselves. Mounted on
/// <see cref="NCombatRoom.CombatVfxContainer"/> (above the creatures, below the combat UI) and freed
/// with the room if the animation is interrupted.
/// </summary>
public partial class RuZhaoLuCrystalBurstVfx : Node2D
{
    private const string GlowPath = MainFile.ResPath + "/images/scenes/vfx/liang_zi_aura.png";

    private const float SpreadSeconds = 0.25f;
    private const float HoldSeconds = 0.08f;
    private const float FadeSeconds = 0.28f;

    private Vector2 _center;
    private float _radius = 380f;

    /// <summary>Builds the burst at the middle of the current enemy group.</summary>
    public static RuZhaoLuCrystalBurstVfx? Create(ICombatState combatState)
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        float minX = float.MaxValue;
        float maxX = float.MinValue;
        float sumY = 0f;
        int count = 0;

        foreach (var enemy in combatState.HittableEnemies)
        {
            var node = enemy.GetCreatureNode();
            if (node == null) continue;

            var position = node.VfxSpawnPosition;
            minX = Mathf.Min(minX, position.X);
            maxX = Mathf.Max(maxX, position.X);
            sumY += position.Y;
            count++;
        }

        if (count == 0) return null;

        float span = maxX - minX;
        float radius = Mathf.Clamp(span * 0.55f + 240f, 320f, 560f);

        var viewport = room.GetViewportRect().Size;

        // Center on the group, but nudge it inward when the group hugs a screen edge so the burst
        // is not half off-screen (enemies normally stand on the right side of the battlefield).
        var center = new Vector2(
            Mathf.Clamp((minX + maxX) * 0.5f, radius * 0.55f, viewport.X - radius * 0.45f),
            Mathf.Clamp(sumY / count, radius * 0.35f + 120f, viewport.Y - radius * 0.35f));

        return new RuZhaoLuCrystalBurstVfx
        {
            _center = center,
            _radius = radius,
        };
    }

    public override void _Ready()
    {
        GlobalPosition = _center;

        SpawnCoreGlow();
        SpawnShards();
        SpawnStreaks();

        // Hold the finished burst for a beat, then fade the whole thing and clean up.
        var tween = CreateTween();
        tween.TweenInterval(SpreadSeconds + HoldSeconds);
        tween.TweenProperty(this, "modulate:a", 0f, FadeSeconds);
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    /// <summary>Bright core + soft pale-blue bloom behind the shards.</summary>
    private void SpawnCoreGlow()
    {
        var texture = ResourceLoader.Load<Texture2D>(GlowPath, null, ResourceLoader.CacheMode.Reuse);
        if (texture == null)
        {
            MainFile.Logger.Warn("Missing burst glow texture: " + GlowPath);
            return;
        }

        float fullScale = _radius * 2.4f / texture.GetWidth();

        var glow = new Sprite2D
        {
            Texture = texture,
            Material = Additive(),
            Modulate = new Color(0.65f, 0.88f, 1f, 0f),
            Scale = Vector2.One * fullScale * 0.35f,
        };
        AddChild(glow);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(glow, "scale", Vector2.One * fullScale, 0.2f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(glow, "modulate:a", 0.95f, 0.05f);
        tween.TweenProperty(glow, "modulate:a", 0f, 0.34f).SetDelay(0.12f);
    }

    /// <summary>Deep-blue crystal shards: long spearheads growing outward from the core.</summary>
    private void SpawnShards()
    {
        var rng = new RandomNumberGenerator();
        rng.Randomize();

        const int count = 30;
        for (int i = 0; i < count; i++)
        {
            float angle = Mathf.Tau * i / count + rng.RandfRange(-0.10f, 0.10f);

            // A few hero shards reach past the burst, the rest are slivers and plates.
            float length = i % 9 == 0
                ? _radius * rng.RandfRange(0.95f, 1.25f)
                : _radius * rng.RandfRange(0.38f, 0.95f);
            float halfWidth = length * (i % 4 == 0
                ? rng.RandfRange(0.035f, 0.07f)
                : rng.RandfRange(0.08f, 0.16f));

            var shard = new Node2D
            {
                Rotation = angle,
                Scale = Vector2.One * 0.16f,
            };
            AddChild(shard);

            var points = MakeShardPoints(length, halfWidth);

            shard.AddChild(new Polygon2D
            {
                Polygon = points,
                Color = new Color(
                    rng.RandfRange(0.04f, 0.10f),
                    rng.RandfRange(0.20f, 0.32f),
                    rng.RandfRange(0.68f, 0.88f),
                    rng.RandfRange(0.70f, 0.92f)),
            });

            // Bright cut edge: the light the crystal throws off.
            shard.AddChild(new Line2D
            {
                Points = [.. points, points[0]],
                Width = rng.RandfRange(1.2f, 2.2f),
                DefaultColor = new Color(0.78f, 0.93f, 1f, rng.RandfRange(0.35f, 0.65f)),
                Antialiased = true,
                Material = Additive(),
            });

            // Pale-blue lit facet along one side: reads as a refracting crystal face.
            shard.AddChild(new Polygon2D
            {
                Polygon = MakeFacet(length, halfWidth),
                Color = new Color(0.55f, 0.85f, 1f, rng.RandfRange(0.25f, 0.5f)),
                Material = Additive(),
            });

            float delay = rng.RandfRange(0f, 0.05f);
            var tween = CreateTween();
            tween.TweenProperty(shard, "scale", Vector2.One, rng.RandfRange(0.14f, 0.24f))
                .SetDelay(delay)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
        }
    }

    /// <summary>Thin pale-blue light streaks shooting past the shards.</summary>
    private void SpawnStreaks()
    {
        var rng = new RandomNumberGenerator();
        rng.Randomize();

        for (int i = 0; i < 12; i++)
        {
            float angle = rng.RandfRange(0f, Mathf.Tau);
            float length = _radius * rng.RandfRange(0.7f, 1.35f);
            float halfWidth = rng.RandfRange(1.5f, 3.5f);

            var streak = new Node2D
            {
                Rotation = angle,
                Scale = new Vector2(0.1f, 1f),
            };
            AddChild(streak);

            var line = new Polygon2D
            {
                Polygon =
                [
                    new Vector2(length * 0.08f, -halfWidth),
                    new Vector2(length, -halfWidth * 0.25f),
                    new Vector2(length, halfWidth * 0.25f),
                    new Vector2(length * 0.08f, halfWidth),
                ],
                Color = new Color(0.78f, 0.94f, 1f, 0.75f),
                Material = Additive(),
            };
            streak.AddChild(line);

            float delay = rng.RandfRange(0f, 0.04f);
            var tween = CreateTween();
            tween.TweenProperty(streak, "scale", new Vector2(1f, 1f), rng.RandfRange(0.10f, 0.18f))
                .SetDelay(delay)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(line, "modulate:a", 0f, 0.18f).SetDelay(0.2f + delay);
        }
    }

    /// <summary>Spearhead shard along +X: apex at the core, sharp tip outward.</summary>
    private static Vector2[] MakeShardPoints(float length, float halfWidth)
    {
        return
        [
            new Vector2(0f, 0f),
            new Vector2(length * 0.18f, -halfWidth),
            new Vector2(length * 0.74f, -halfWidth * 0.82f),
            new Vector2(length, 0f),
            new Vector2(length * 0.74f, halfWidth * 0.82f),
            new Vector2(length * 0.18f, halfWidth),
        ];
    }

    /// <summary>Lit facet: the upper half of the shard, slightly inset.</summary>
    private static Vector2[] MakeFacet(float length, float halfWidth)
    {
        return
        [
            new Vector2(length * 0.06f, -halfWidth * 0.10f),
            new Vector2(length * 0.20f, -halfWidth * 0.82f),
            new Vector2(length * 0.72f, -halfWidth * 0.66f),
            new Vector2(length * 0.92f, -halfWidth * 0.04f),
        ];
    }

    private static CanvasItemMaterial Additive()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }
}
