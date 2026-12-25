using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>Shared textures and small drawing / easing helpers of 「急救训练」.</summary>
internal static class JiJiuXunLianArt
{
    public const string BandagePath = MainFile.ResPath + "/images/scenes/vfx/ji_jiu_xun_lian_bandage.png";
    public const string BandageBloomPath = MainFile.ResPath + "/images/scenes/vfx/ji_jiu_xun_lian_bandage_bloom.png";
    public const string HealCrossPath = MainFile.ResPath + "/images/scenes/vfx/ji_jiu_xun_lian_heal_cross.png";
    public const string LeafPath = MainFile.ResPath + "/images/scenes/vfx/ji_jiu_xun_lian_leaf.png";
    public const string GlowPath = MainFile.ResPath + "/images/scenes/vfx/soft_glow.png";
    public const string SparklePath = MainFile.ResPath + "/images/scenes/vfx/diao_ling_sparkle.png";

    public static Texture2D? Load(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("急救训练特效缺少贴图 " + path);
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

    /// <summary>Deterministic 0..1 hash so the mote layout never flickers between runs.</summary>
    public static float Hash(int index, float salt)
    {
        float value = Mathf.Sin(index * 12.9898f + salt * 78.233f) * 43758.5453f;
        return value - Mathf.Floor(value);
    }
}
