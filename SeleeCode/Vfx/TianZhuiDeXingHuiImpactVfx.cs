using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Hit frame of a 「天坠的星辉」 meteor: a red-orange radial flash plus a short ring of red sparks
/// where the meteor lands, spawned on the same frame the damage is dealt.
/// </summary>
public partial class TianZhuiDeXingHuiImpactVfx : Node2D
{
    private const string FlashPath = MainFile.ResPath + "/images/scenes/vfx/tian_zhui_de_xing_hui_impact.png";

    /// <summary>Short lifetime so rapid multi-hits do not pile up flashes.</summary>
    public const float LifetimeSeconds = 0.20f;

    private const int SparkCount = 10;

    private Vector2 _point;
    private float _size;

    public static TianZhuiDeXingHuiImpactVfx Create(Vector2 point, float size)
    {
        return new TianZhuiDeXingHuiImpactVfx { _point = point, _size = size };
    }

    public override void _Ready()
    {
        GlobalPosition = _point;

        var random = new RandomNumberGenerator();
        random.Randomize();

        float flash = Mathf.Clamp(_size * 1.35f, 300f, 760f);
        var texture = ResourceLoader.Load<Texture2D>(FlashPath, null, ResourceLoader.CacheMode.Reuse);
        if (texture != null)
        {
            AddFlash(
                texture,
                flash,
                new Color(1f, 0.84f, 0.62f, 0f),
                1f,
                random.RandfRange(-0.6f, 0.6f));
            AddFlash(
                texture,
                flash * 1.55f,
                new Color(1f, 0.18f, 0.10f, 0f),
                0.6f,
                random.RandfRange(-0.6f, 0.6f));
        }
        else
        {
            MainFile.Logger.Warn("Missing impact VFX texture: " + FlashPath);
        }

        AddSparks(flash);

        var tween = CreateTween();
        tween.TweenInterval(LifetimeSeconds + 0.08f);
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
            Scale = new Vector2(scale * 0.4f, scale * 0.4f),
            Rotation = rotation,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(sprite);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(sprite, "scale", new Vector2(scale, scale), 0.08f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(sprite, "modulate:a", peakAlpha, 0.03f);
        tween.TweenProperty(sprite, "modulate:a", 0f, LifetimeSeconds - 0.05f).SetDelay(0.05f);
    }

    private void AddSparks(float flashWidth)
    {
        var random = new RandomNumberGenerator();
        random.Randomize();

        for (int i = 0; i < SparkCount; i++)
        {
            float angle = random.RandfRange(-Mathf.Pi, Mathf.Pi);
            float length = Mathf.Clamp(_size * random.RandfRange(0.26f, 0.5f), 60f, 230f);
            float width = Mathf.Clamp(length * 0.05f, 3f, 7f);

            var spark = new Line2D
            {
                Points = new[] { new Vector2(0f, 0f), new Vector2(length, 0f) },
                Width = width,
                DefaultColor = new Color(1f, 0.42f, 0.22f, 1f),
                Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
                Rotation = angle,
                Scale = new Vector2(0.35f, 1f),
                Antialiased = true,
            };
            AddChild(spark);

            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            spark.Position = direction * (flashWidth * 0.06f);
            var finish = direction * (flashWidth * random.RandfRange(0.14f, 0.3f));

            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(spark, "position", finish, LifetimeSeconds - 0.06f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(spark, "scale:x", 1f, 0.08f);
            tween.TweenProperty(spark, "modulate:a", 0f, LifetimeSeconds - 0.08f).SetDelay(0.08f);
        }
    }
}
