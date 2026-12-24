using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Hit frame of one 「暗潮」 bounce: a crimson radial flash, two expanding shockwave rings and a
/// short ring of red sparks at the target's centre. Spawned on the same frame the damage is dealt.
/// All sizes are fixed so the hit reads identically against every enemy.
/// </summary>
public partial class AnChaoImpactVfx : Node2D
{
    private const string FlashPath = MainFile.ResPath + "/images/scenes/vfx/an_chao_impact.png";

    /// <summary>Short lifetime so rapid bounces do not pile up flashes.</summary>
    public const float LifetimeSeconds = 0.34f;

    private const float FlashWidth = 220f;
    private const float RingRadius = 100f;
    private const int RingSegments = 40;
    private const int SparkCount = 11;

    private Vector2 _point;

    public static AnChaoImpactVfx Create(Vector2 point)
    {
        return new AnChaoImpactVfx { _point = point };
    }

    public override void _Ready()
    {
        GlobalPosition = _point;

        var random = new RandomNumberGenerator();
        random.Randomize();

        var texture = ResourceLoader.Load<Texture2D>(FlashPath, null, ResourceLoader.CacheMode.Reuse);
        if (texture != null)
        {
            AddFlash(
                texture,
                FlashWidth,
                new Color(1f, 0.88f, 0.84f, 0f),
                1f,
                random.RandfRange(-0.7f, 0.7f),
                0.075f);
            AddFlash(
                texture,
                FlashWidth * 1.65f,
                new Color(1f, 0.22f, 0.15f, 0f),
                0.66f,
                random.RandfRange(-0.7f, 0.7f),
                0.10f);
        }
        else
        {
            MainFile.Logger.Warn("Missing AnChao impact VFX texture: " + FlashPath);
        }

        AddRing(1.18f, 0.28f, 9f, new Color(1f, 0.24f, 0.17f, 0.9f));
        AddRing(0.86f, 0.22f, 4f, new Color(1f, 0.76f, 0.62f, 0.95f));

        AddSparks(random);

        var tween = CreateTween();
        tween.TweenInterval(LifetimeSeconds + 0.10f);
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    private void AddFlash(Texture2D texture, float targetWidth, Color tint, float peakAlpha, float rotation, float expandSeconds)
    {
        float scale = targetWidth / texture.GetWidth();
        var sprite = new Sprite2D
        {
            Texture = texture,
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
            Modulate = tint,
            Scale = Vector2.One * (scale * 0.38f),
            Rotation = rotation,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(sprite);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(sprite, "scale", Vector2.One * scale, expandSeconds)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(sprite, "modulate:a", peakAlpha, 0.03f);
        tween.TweenProperty(sprite, "modulate:a", 0f, LifetimeSeconds - 0.04f).SetDelay(0.04f);
    }

    private void AddRing(float targetScale, float duration, float width, Color color)
    {
        var points = new Vector2[RingSegments];
        for (int i = 0; i < RingSegments; i++)
        {
            float angle = Mathf.Tau * i / RingSegments;
            points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * RingRadius;
        }

        var ring = new Line2D
        {
            Points = points,
            Closed = true,
            Width = width,
            DefaultColor = color,
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
            Scale = Vector2.One * 0.28f,
            Modulate = new Color(1f, 1f, 1f, 0f),
        };
        AddChild(ring);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(ring, "scale", Vector2.One * targetScale, duration)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(ring, "modulate:a", 1f, 0.04f);
        tween.TweenProperty(ring, "modulate:a", 0f, duration - 0.05f).SetDelay(0.05f);
        tween.Chain().TweenCallback(Callable.From(() => ring.QueueFreeSafely()));
    }

    private void AddSparks(RandomNumberGenerator random)
    {
        for (int i = 0; i < SparkCount; i++)
        {
            float angle = Mathf.Tau * i / SparkCount + random.RandfRange(-0.16f, 0.16f);
            float length = random.RandfRange(46f, 108f);
            float width = random.RandfRange(4f, 7f);

            var spark = new Line2D
            {
                Points = new[] { new Vector2(0f, 0f), new Vector2(length, 0f) },
                Width = width,
                DefaultColor = new Color(1f, 0.46f, 0.28f, 1f),
                Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
                Rotation = angle,
                Scale = new Vector2(0.30f, 1f),
                Antialiased = true,
            };
            AddChild(spark);

            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            spark.Position = direction * 22f;
            var finish = direction * random.RandfRange(72f, 132f);

            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(spark, "position", finish, LifetimeSeconds - 0.08f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(spark, "scale:x", 1f, 0.08f);
            tween.TweenProperty(spark, "modulate:a", 0f, LifetimeSeconds - 0.12f).SetDelay(0.12f);
        }
    }
}
