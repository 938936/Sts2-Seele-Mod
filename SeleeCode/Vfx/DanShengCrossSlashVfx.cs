using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// X-shaped blade light that appears on a quantum-collapsed enemy, with a red afterglow
/// and a short blood spray to sell the HP-loss hit.
/// </summary>
public partial class DanShengCrossSlashVfx : Node2D
{
    private const string TexturePath = MainFile.ResPath + "/images/scenes/vfx/dan_sheng_cross_slash.png";
    private const float TargetSize = 430f;

    private Vector2 _targetPosition;

    public static DanShengCrossSlashVfx Create(Vector2 targetPosition)
    {
        return new DanShengCrossSlashVfx { _targetPosition = targetPosition };
    }

    public override void _Ready()
    {
        GlobalPosition = _targetPosition;

        var texture = ResourceLoader.Load<Texture2D>(TexturePath, null, ResourceLoader.CacheMode.Reuse);
        if (texture == null)
        {
            MainFile.Logger.Warn("Missing cross slash VFX texture: " + TexturePath);
            this.QueueFreeSafely();
            return;
        }

        float baseScale = TargetSize / texture.GetWidth();

        // Red afterglow behind the blue cut marks.
        var afterglow = MakeSprite(texture, new Color(1f, 0.18f, 0.24f, 0f), baseScale * 1.18f);
        afterglow.Rotation = Mathf.DegToRad(-7f);
        afterglow.Scale = new Vector2(baseScale * 0.72f, baseScale * 0.72f);
        AddChild(afterglow);

        var cross = MakeSprite(texture, new Color(0.80f, 0.95f, 1f, 0f), baseScale);
        cross.Rotation = Mathf.DegToRad(-6f);
        cross.Scale = new Vector2(baseScale * 0.58f, baseScale * 0.58f);
        AddChild(cross);

        SpawnImpactFlash();
        SpawnBlood();

        var tween = CreateTween();
        tween.SetParallel(true);

        tween.TweenProperty(cross, "scale", new Vector2(baseScale * 1.02f, baseScale * 1.02f), 0.13f)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(cross, "modulate:a", 1f, 0.04f);
        tween.TweenProperty(cross, "modulate:a", 0f, 0.24f).SetDelay(0.11f);

        tween.TweenProperty(afterglow, "scale", new Vector2(baseScale * 1.36f, baseScale * 1.36f), 0.28f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(afterglow, "modulate:a", 0.55f, 0.05f);
        tween.TweenProperty(afterglow, "modulate:a", 0f, 0.22f).SetDelay(0.07f);

        tween.Finished += this.QueueFreeSafely;
    }

    private void SpawnImpactFlash()
    {
        var flash = new Polygon2D
        {
            Polygon = MakeCircle(24),
            Color = new Color(0.85f, 0.97f, 1f, 0.0f),
            Scale = new Vector2(8f, 8f),
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
        };
        AddChild(flash);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(flash, "modulate:a", 0.55f, 0.03f);
        tween.TweenProperty(flash, "modulate:a", 0f, 0.13f).SetDelay(0.03f);
        tween.TweenProperty(flash, "scale", new Vector2(46f, 46f), 0.16f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
    }

    private void SpawnBlood()
    {
        var rng = new RandomNumberGenerator();
        rng.Randomize();

        const int count = 16;
        for (int i = 0; i < count; i++)
        {
            float size = rng.RandfRange(2.5f, 6.5f);
            var drop = new Polygon2D
            {
                Polygon = MakeDiamond(size),
                Color = new Color(rng.RandfRange(0.55f, 0.72f), 0.02f, 0.06f, rng.RandfRange(0.75f, 0.95f)),
                Position = new Vector2(rng.RandfRange(-14f, 14f), rng.RandfRange(-10f, 10f)),
                Scale = new Vector2(0.55f, 1.9f),
                Rotation = rng.RandfRange(0f, Mathf.Pi),
            };
            AddChild(drop);

            // Downward-biased spray: screen coordinates have +Y pointing down.
            float angle = rng.RandfRange(Mathf.Pi * 0.12f, Mathf.Pi * 0.88f);
            float distance = rng.RandfRange(80f, 220f);
            var target = drop.Position + new Vector2(Mathf.Cos(angle) * distance, Mathf.Sin(angle) * distance);

            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(drop, "position", target, rng.RandfRange(0.30f, 0.48f))
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(drop, "scale", new Vector2(0.25f, 0.55f), 0.42f);
            tween.TweenProperty(drop, "modulate:a", 0f, 0.30f).SetDelay(0.14f);
        }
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

    private static Vector2[] MakeDiamond(float size)
    {
        return
        [
            new Vector2(0f, -size),
            new Vector2(size * 0.55f, 0f),
            new Vector2(0f, size),
            new Vector2(-size * 0.55f, 0f),
        ];
    }

    private static Vector2[] MakeCircle(int segments)
    {
        var points = new Vector2[segments];
        for (int i = 0; i < segments; i++)
        {
            float angle = Mathf.Tau * i / segments;
            points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }
        return points;
    }
}
