using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Shared textures and the feather-petal builder of 「羽落映花」. The AI feather runs diagonally
/// from its quill (bottom-left) to its tip (top-right); <see cref="AddPetal"/> rotates and offsets a
/// feather sprite so it radiates from a flower centre like a petal.
/// </summary>
internal static class YuLuoYingHuaArt
{
    public const string FeatherPath = MainFile.ResPath + "/images/scenes/vfx/yu_luo_feather.png";
    public const string FeatherBloomPath = MainFile.ResPath + "/images/scenes/vfx/yu_luo_feather_bloom.png";
    public const string BurstPath = MainFile.ResPath + "/images/scenes/vfx/yu_luo_burst.png";
    public const string BurstBloomPath = MainFile.ResPath + "/images/scenes/vfx/yu_luo_burst_bloom.png";
    public const string SparkPath = MainFile.ResPath + "/images/scenes/vfx/yu_luo_spark.png";
    public const string GlowPath = MainFile.ResPath + "/images/scenes/vfx/soft_glow.png";
    public const string FlashPath = MainFile.ResPath + "/images/scenes/vfx/liang_zi_aura.png";

    /// <summary>Direction of the feather quill -> tip axis inside the texture canvas.</summary>
    private const float FeatherAxisAngle = -0.845f;

    /// <summary>Feather length (quill to tip) relative to the texture width.</summary>
    private const float FeatherDiagonalRatio = 1.258f;

    public static Texture2D? Load(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("Missing YuLuoYingHua VFX texture: " + path);
            return null;
        }

        return ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
    }

    public static CanvasItemMaterial Additive()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    /// <summary>
    /// Adds one feather petal radiating from <paramref name="origin"/> at <paramref name="angle"/>
    /// (radians, 0 = right, -π/2 = up). The sprite starts collapsed and folded at the flower centre,
    /// then unfolds outward with a soft overshoot and fades out at <paramref name="fadeStart"/>
    /// (seconds from creation). A blurred bloom copy follows the same motion. All sizes are fixed.
    /// </summary>
    public static void AddPetal(
        Node2D parent,
        Texture2D? feather,
        Texture2D? bloom,
        Vector2 origin,
        float angle,
        float length,
        float innerRadius,
        float openSeconds,
        float delay,
        float fadeStart,
        float fadeSeconds,
        Color tint,
        float bloomAlpha = 0.45f,
        float startFold = 0.55f)
    {
        if (feather == null) return;

        float scale = length / (feather.GetWidth() * FeatherDiagonalRatio);
        float rotation = angle - FeatherAxisAngle;
        Vector2 dir = new(Mathf.Cos(angle), Mathf.Sin(angle));
        Vector2 finalPos = origin + dir * (length * 0.5f - innerRadius);
        Vector2 startPos = origin + dir * (length * 0.05f);

        AddPetalLayer(parent, feather, finalPos, startPos, rotation, scale, openSeconds, delay, fadeStart, fadeSeconds, tint, tint.A, startFold);
        if (bloom != null)
        {
            var bloomTint = new Color(0.52f, 0.78f, 1f, 1f);
            AddPetalLayer(parent, bloom, finalPos, startPos, rotation, scale * 1.12f, openSeconds, delay, fadeStart, fadeSeconds, bloomTint, tint.A * bloomAlpha, startFold);
        }
    }

    private static void AddPetalLayer(
        Node2D parent,
        Texture2D texture,
        Vector2 finalPos,
        Vector2 startPos,
        float rotation,
        float scale,
        float openSeconds,
        float delay,
        float fadeStart,
        float fadeSeconds,
        Color tint,
        float peakAlpha,
        float startFold)
    {
        var sprite = new Sprite2D
        {
            Texture = texture,
            Material = Additive(),
            Modulate = new Color(tint.R, tint.G, tint.B, 0f),
            Position = startPos,
            Rotation = rotation - startFold,
            Scale = Vector2.One * (scale * 0.22f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        parent.AddChild(sprite);

        var tween = sprite.CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(sprite, "position", finalPos, openSeconds)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(sprite, "rotation", rotation, openSeconds)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(sprite, "scale", Vector2.One * scale, openSeconds)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(sprite, "modulate:a", peakAlpha, 0.05f).SetDelay(delay);
        tween.TweenProperty(sprite, "modulate:a", 0f, fadeSeconds)
            .SetDelay(fadeStart)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.In);
    }
}
