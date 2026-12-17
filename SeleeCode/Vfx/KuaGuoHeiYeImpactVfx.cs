using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Hit frame of 「跨过黑夜的晨曦」: a white-blue impact flash plus a short ring of sparks where the
/// scythe blade light lands. Spawned by the card on the damage frame so the flash, the heavy impact
/// sound and the damage number all appear together.
/// </summary>
public partial class KuaGuoHeiYeImpactVfx : Node2D
{
    private const string FlashPath = MainFile.ResPath + "/images/scenes/vfx/kua_guo_hei_ye_impact.png";

    /// <summary>Matches the slash's own fade so the whole cut is over at the same time.</summary>
    public const float LifetimeSeconds = 0.40f;

    private const int SparkCount = 9;

    private Vector2 _point;
    private float _size;

    public static KuaGuoHeiYeImpactVfx Create(Vector2 point, float size)
    {
        return new KuaGuoHeiYeImpactVfx { _point = point, _size = size };
    }

    public override void _Ready()
    {
        GlobalPosition = _point;

        var random = new RandomNumberGenerator();
        random.Randomize();

        float flash = Mathf.Clamp(_size * 1.6f, 380f, 950f);
        var texture = ResourceLoader.Load<Texture2D>(FlashPath, null, ResourceLoader.CacheMode.Reuse);
        if (texture != null)
        {
            AddFlash(texture, flash, new Color(1f, 1f, 1f, 0f), 1f, random.RandfRange(-0.5f, 0.5f));
            AddFlash(
                texture,
                flash * 1.55f,
                new Color(0.40f, 0.78f, 1f, 0f),
                0.55f,
                random.RandfRange(-0.5f, 0.5f));
        }
        else
        {
            MainFile.Logger.Warn("Missing impact VFX texture: " + FlashPath);
        }

        AddSparks(flash);

        var tween = CreateTween();
        tween.TweenInterval(LifetimeSeconds + 0.06f);
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    private void AddFlash(Texture2D texture, float targetWidth, Color tint, float peakAlpha, float rotation)
    {
        float scale = targetWidth / texture.GetWidth();
        var sprite = new Sprite2D
        {
            Texture = texture,
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
            Modulate = tint,
            Scale = new Vector2(scale * 0.45f, scale * 0.45f),
            Rotation = rotation,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(sprite);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(sprite, "scale", new Vector2(scale, scale), 0.09f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(sprite, "modulate:a", peakAlpha, 0.04f);
        tween.TweenProperty(sprite, "modulate:a", 0f, LifetimeSeconds - 0.06f).SetDelay(0.06f);
    }

    private void AddSparks(float flashWidth)
    {
        var random = new RandomNumberGenerator();
        random.Randomize();

        for (int i = 0; i < SparkCount; i++)
        {
            float angle = random.RandfRange(-Mathf.Pi, Mathf.Pi);
            float length = Mathf.Clamp(_size * random.RandfRange(0.28f, 0.52f), 70f, 260f);
            float width = Mathf.Clamp(length * 0.055f, 3f, 8f);

            var spark = new Line2D
            {
                Points = new[] { new Vector2(0f, 0f), new Vector2(length, 0f) },
                Width = width,
                DefaultColor = new Color(0.80f, 0.94f, 1f, 1f),
                Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
                Rotation = angle,
                Scale = new Vector2(0.35f, 1f),
                Antialiased = true,
            };
            AddChild(spark);

            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            var start = direction * (flashWidth * 0.06f);
            var finish = direction * (flashWidth * random.RandfRange(0.14f, 0.30f));
            spark.Position = start;

            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(spark, "position", finish, LifetimeSeconds - 0.08f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(spark, "scale:x", 1f, 0.10f);
            tween.TweenProperty(spark, "modulate:a", 0f, LifetimeSeconds - 0.10f).SetDelay(0.10f);
        }
    }
}
