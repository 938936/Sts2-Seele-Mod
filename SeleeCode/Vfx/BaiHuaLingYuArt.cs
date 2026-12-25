using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Shared textures and small drawing helpers of 「白花领域」.
/// </summary>
internal static class BaiHuaLingYuArt
{
    public const string OrbPath = MainFile.ResPath + "/images/scenes/vfx/bai_hua_ling_yu_orb.png";
    public const string OrbBloomPath = MainFile.ResPath + "/images/scenes/vfx/bai_hua_ling_yu_orb_bloom.png";
    public const string FlowerPath = MainFile.ResPath + "/images/scenes/vfx/bai_hua_ling_yu_flower.png";
    public const string FlowerGlowPath = MainFile.ResPath + "/images/scenes/vfx/bai_hua_ling_yu_flower_glow.png";
    public const string PetalPath = MainFile.ResPath + "/images/scenes/vfx/bai_hua_ling_yu_petal.png";
    public const string RayPath = MainFile.ResPath + "/images/scenes/vfx/bai_hua_ling_yu_ray.png";
    public const string GlowPath = MainFile.ResPath + "/images/scenes/vfx/soft_glow.png";
    public const string SparklePath = MainFile.ResPath + "/images/scenes/vfx/diao_ling_sparkle.png";

    public static Texture2D? Load(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("白花领域特效缺少贴图 " + path);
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

    /// <summary>Deterministic 0..1 hash so the petal / mote layout never flickers between runs.</summary>
    public static float Hash(int index, float salt)
    {
        float value = Mathf.Sin(index * 12.9898f + salt * 78.233f) * 43758.5453f;
        return value - Mathf.Floor(value);
    }
}
