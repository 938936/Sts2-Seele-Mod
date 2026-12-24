using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Quantum Collapse feedback of 「永恒=一瞬」, spawned on the target when the debuff is applied:
/// two indigo/violet rings and ten streaks collapse inward onto the target, then on the
/// <see cref="SealSeconds"/> frame a soft violet pulse, a small glint and two counter-rotating
/// diamond seals flash outward. Fixed size, additive, frees itself after <see cref="LifetimeSeconds"/>.
/// </summary>
public partial class YongHengYiShunCollapseVfx : Node2D
{
    public const float SealSeconds = 0.18f;
    public const float LifetimeSeconds = 0.46f;

    private const int RingSegments = 64;
    private const int StreakCount = 10;

    private Vector2 _center;

    public static YongHengYiShunCollapseVfx Create(Vector2 targetPoint)
    {
        return new YongHengYiShunCollapseVfx { _center = targetPoint };
    }

    public override void _Ready()
    {
        GlobalPosition = _center;
        var random = new RandomNumberGenerator();
        random.Randomize();

        AddContractRings();
        AddInwardStreaks(random);
        AddSealPulse();

        var freeTween = CreateTween();
        freeTween.TweenInterval(LifetimeSeconds);
        freeTween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    private void AddContractRings()
    {
        AddContractRing(154f, 3.4f, new Color(0.54f, 0.62f, 1f, 1f), 0.30f, 0.76f, 0.30f, 0.0f);
        AddContractRing(114f, 2.2f, new Color(0.68f, 0.58f, 1f, 1f), 0.32f, 0.66f, -0.46f, 0.03f);
    }

    private void AddContractRing(float radius, float width, Color color, float endScale, float peakAlpha, float spin, float delay)
    {
        var ring = new Line2D
        {
            Points = YongHengYiShunArt.CirclePoints(radius, RingSegments),
            Closed = true,
            Width = width,
            DefaultColor = color,
            Material = YongHengYiShunArt.Additive(),
            Scale = Vector2.One * 0.82f,
            Modulate = new Color(1f, 1f, 1f, 0f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        AddChild(ring);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(ring, "scale", Vector2.One * endScale, SealSeconds)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.In);
        tween.TweenProperty(ring, "rotation", spin, SealSeconds + 0.08f)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        tween.TweenProperty(ring, "modulate:a", peakAlpha, 0.05f).SetDelay(delay);
        tween.TweenProperty(ring, "modulate:a", 0f, 0.07f).SetDelay(SealSeconds - 0.035f);
    }

    private void AddInwardStreaks(RandomNumberGenerator random)
    {
        for (int i = 0; i < StreakCount; i++)
        {
            float angle = Mathf.Tau * i / StreakCount + random.RandfRange(-0.14f, 0.14f);
            var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            float length = random.RandfRange(30f, 54f);
            float startRadius = random.RandfRange(96f, 134f);
            float endRadius = random.RandfRange(26f, 38f);
            bool indigo = i % 2 == 0;
            var color = indigo ? new Color(0.56f, 0.64f, 1f, 1f) : new Color(0.72f, 0.60f, 1f, 1f);

            var streak = new Line2D
            {
                Points = new[] { Vector2.Zero, new Vector2(length, 0f) },
                Width = random.RandfRange(2.2f, 3.6f),
                DefaultColor = color,
                Material = YongHengYiShunArt.Additive(),
                Rotation = angle,
                Position = dir * startRadius,
                Modulate = new Color(1f, 1f, 1f, 0f),
                JointMode = Line2D.LineJointMode.Round,
                BeginCapMode = Line2D.LineCapMode.Round,
                EndCapMode = Line2D.LineCapMode.Round,
                Antialiased = true,
            };
            AddChild(streak);

            float delay = random.RandfRange(0f, 0.035f);
            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(streak, "position", dir * endRadius, SealSeconds - delay)
                .SetDelay(delay)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.In);
            tween.TweenProperty(streak, "modulate:a", 0.78f, 0.035f).SetDelay(delay);
            tween.TweenProperty(streak, "modulate:a", 0f, 0.06f).SetDelay(SealSeconds - 0.035f);
        }
    }

    private void AddSealPulse()
    {
        // Soft violet pulse ring expanding from the sealed target.
        var pulse = new Line2D
        {
            Points = YongHengYiShunArt.CirclePoints(28f, RingSegments),
            Closed = true,
            Width = 3.2f,
            DefaultColor = new Color(0.64f, 0.64f, 1f, 1f),
            Material = YongHengYiShunArt.Additive(),
            Scale = Vector2.One * 0.75f,
            Modulate = new Color(1f, 1f, 1f, 0f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        AddChild(pulse);

        var pulseTween = CreateTween();
        pulseTween.SetParallel(true);
        pulseTween.TweenProperty(pulse, "scale", Vector2.One * 4.3f, 0.22f)
            .SetDelay(SealSeconds)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        pulseTween.TweenProperty(pulse, "modulate:a", 0.72f, 0.03f).SetDelay(SealSeconds);
        pulseTween.TweenProperty(pulse, "modulate:a", 0f, 0.18f).SetDelay(SealSeconds + 0.04f);
        pulseTween.TweenProperty(pulse, "width", 1.0f, 0.22f).SetDelay(SealSeconds);

        // Faint violet soft flash.
        var flashTexture = YongHengYiShunArt.Load(YongHengYiShunArt.FlashPath);
        if (flashTexture != null)
        {
            float flashScale = 280f / flashTexture.GetWidth();
            var flash = new Sprite2D
            {
                Texture = flashTexture,
                Material = YongHengYiShunArt.Additive(),
                Modulate = new Color(0.58f, 0.56f, 1f, 0f),
                Scale = Vector2.One * (flashScale * 0.50f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(flash);

            var flashTween = CreateTween();
            flashTween.SetParallel(true);
            flashTween.TweenProperty(flash, "scale", Vector2.One * flashScale, 0.14f)
                .SetDelay(SealSeconds)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            flashTween.TweenProperty(flash, "modulate:a", 0.58f, 0.03f).SetDelay(SealSeconds);
            flashTween.TweenProperty(flash, "modulate:a", 0f, 0.15f).SetDelay(SealSeconds + 0.05f);
        }

        AddDiamondSeal(42f, 2.6f, new Color(0.60f, 0.68f, 1f, 1f), 0.42f, 0.26f, 0.70f, SealSeconds);
        AddDiamondSeal(34f, 2.0f, new Color(0.74f, 0.60f, 1f, 1f), -0.52f, 0.24f, 0.58f, SealSeconds + 0.015f);
    }

    private void AddDiamondSeal(float radius, float width, Color color, float rotation, float fadeDuration, float peakAlpha, float delay)
    {
        var points = new[]
        {
            new Vector2(0f, -radius),
            new Vector2(radius * 0.78f, 0f),
            new Vector2(0f, radius),
            new Vector2(-radius * 0.78f, 0f),
        };
        var seal = new Line2D
        {
            Points = points,
            Closed = true,
            Width = width,
            DefaultColor = color,
            Material = YongHengYiShunArt.Additive(),
            Rotation = 0f,
            Scale = Vector2.One * 0.45f,
            Modulate = new Color(1f, 1f, 1f, 0f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        AddChild(seal);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(seal, "scale", Vector2.One * 1.18f, 0.16f)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(seal, "rotation", rotation, 0.24f)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(seal, "modulate:a", peakAlpha, 0.04f).SetDelay(delay);
        tween.TweenProperty(seal, "modulate:a", 0f, fadeDuration).SetDelay(delay + 0.05f);
    }
}
