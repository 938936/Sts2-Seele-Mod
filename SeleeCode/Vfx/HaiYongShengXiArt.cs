using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Shared textures and small drawing / easing helpers of 「海涌生息」.
/// </summary>
internal static class HaiYongShengXiArt
{
    public const string RingPath = MainFile.ResPath + "/images/scenes/vfx/hai_yong_sheng_xi_ring.png";
    public const string RingBloomPath = MainFile.ResPath + "/images/scenes/vfx/hai_yong_sheng_xi_ring_bloom.png";
    public const string WavePath = MainFile.ResPath + "/images/scenes/vfx/hai_yong_sheng_xi_wave.png";
    public const string WaveBloomPath = MainFile.ResPath + "/images/scenes/vfx/hai_yong_sheng_xi_wave_bloom.png";
    public const string StreamPath = MainFile.ResPath + "/images/scenes/vfx/hai_yong_sheng_xi_stream.png";
    public const string StreamBloomPath = MainFile.ResPath + "/images/scenes/vfx/hai_yong_sheng_xi_stream_bloom.png";
    public const string RayPath = MainFile.ResPath + "/images/scenes/vfx/hai_yong_sheng_xi_ray.png";
    public const string BubblePath = MainFile.ResPath + "/images/scenes/vfx/hai_yong_sheng_xi_bubble.png";
    public const string GlowPath = MainFile.ResPath + "/images/scenes/vfx/soft_glow.png";
    public const string SparklePath = MainFile.ResPath + "/images/scenes/vfx/diao_ling_sparkle.png";
    public const string AuraPath = MainFile.ResPath + "/images/scenes/vfx/liang_zi_aura.png";

    public static Texture2D? Load(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("海涌生息特效缺少贴图 " + path);
            return null;
        }

        return ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
    }

    public static CanvasItemMaterial Additive()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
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

    public static float EaseOutCubic(float t)
    {
        t = Clamp01(t);
        return 1f - Mathf.Pow(1f - t, 3f);
    }

    public static float EaseOutQuad(float t)
    {
        t = Clamp01(t);
        return 1f - (1f - t) * (1f - t);
    }

    public static float EaseInOutCubic(float t)
    {
        t = Clamp01(t);
        return t < 0.5f
            ? 4f * t * t * t
            : 1f - Mathf.Pow(-2f * t + 2f, 3f) * 0.5f;
    }

    /// <summary>Deterministic 0..1 hash so the bubble / sparkle layout never flickers between runs.</summary>
    public static float Hash(int index, float salt)
    {
        float value = Mathf.Sin(index * 12.9898f + salt * 78.233f) * 43758.5453f;
        return value - Mathf.Floor(value);
    }

    public static Vector2 Bezier2(Vector2 p0, Vector2 p1, Vector2 p2, float t)
    {
        float u = 1f - t;
        return u * u * p0 + 2f * u * t * p1 + t * t * p2;
    }

    public static Vector2 Bezier3(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
    {
        float u = 1f - t;
        return u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3;
    }
}
