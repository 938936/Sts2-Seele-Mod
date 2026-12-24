using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Shared textures and small drawing helpers of 「暗影洪流」.
/// </summary>
internal static class AnYingHongLiuArt
{
    public const string WavePath = MainFile.ResPath + "/images/scenes/vfx/an_ying_hong_liu_wave.png";
    public const string WaveBloomPath = MainFile.ResPath + "/images/scenes/vfx/an_ying_hong_liu_wave_bloom.png";
    public const string WaveVioletPath = MainFile.ResPath + "/images/scenes/vfx/an_ying_hong_liu_wave_violet.png";
    public const string WaveVioletBloomPath = MainFile.ResPath + "/images/scenes/vfx/an_ying_hong_liu_wave_violet_bloom.png";
    public const string RingPath = MainFile.ResPath + "/images/scenes/vfx/an_ying_hong_liu_ring.png";
    public const string RingBloomPath = MainFile.ResPath + "/images/scenes/vfx/an_ying_hong_liu_ring_bloom.png";
    public const string FlashPath = MainFile.ResPath + "/images/scenes/vfx/an_ying_hong_liu_flash.png";
    public const string HeartPath = MainFile.ResPath + "/images/scenes/vfx/an_ying_hong_liu_heart.png";
    public const string SparkPath = MainFile.ResPath + "/images/scenes/vfx/an_ying_hong_liu_spark.png";
    public const string GlowPath = MainFile.ResPath + "/images/scenes/vfx/soft_glow.png";

    public static Texture2D? Load(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("暗影洪流特效缺少贴图 " + path);
            return null;
        }

        return ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
    }

    public static CanvasItemMaterial Additive()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    public static Vector2[] CirclePoints(float radius, int segments)
    {
        var points = new Vector2[segments];
        for (int i = 0; i < segments; i++)
        {
            float angle = Mathf.Tau * i / segments;
            points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }
        return points;
    }

    /// <summary>Four-point rhombus used for the resonance sigil.</summary>
    public static Vector2[] DiamondPoints(float radius)
    {
        return
        [
            new Vector2(0f, -radius),
            new Vector2(radius, 0f),
            new Vector2(0f, radius),
            new Vector2(-radius, 0f),
        ];
    }

    public static float Clamp01(float value)
    {
        return Mathf.Clamp(value, 0f, 1f);
    }

    public static float SmoothStep(float t)
    {
        t = Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    public static float EaseOutQuad(float t)
    {
        t = Clamp01(t);
        return 1f - (1f - t) * (1f - t);
    }

    public static float EaseOutCubic(float t)
    {
        t = Clamp01(t);
        return 1f - Mathf.Pow(1f - t, 3f);
    }
}
