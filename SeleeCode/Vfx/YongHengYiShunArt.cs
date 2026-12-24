using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Shared textures and small drawing helpers of 「永恒=一瞬」.
/// </summary>
internal static class YongHengYiShunArt
{
    public const string StarPath = MainFile.ResPath + "/images/scenes/vfx/yong_heng_star.png";
    public const string StarBloomPath = MainFile.ResPath + "/images/scenes/vfx/yong_heng_star_bloom.png";
    public const string ShardPath = MainFile.ResPath + "/images/scenes/vfx/yong_heng_shard.png";
    public const string GlintPath = MainFile.ResPath + "/images/scenes/vfx/yong_heng_glint.png";
    public const string GlowPath = MainFile.ResPath + "/images/scenes/vfx/soft_glow.png";
    public const string FlashPath = MainFile.ResPath + "/images/scenes/vfx/liang_zi_aura.png";

    public static Texture2D? Load(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("Missing YongHengYiShun VFX texture: " + path);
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

    public static Vector2[] ArcPoints(float radius, float startAngle, float spanAngle, int segments)
    {
        var points = new Vector2[segments + 1];
        for (int i = 0; i <= segments; i++)
        {
            float angle = startAngle + spanAngle * i / segments;
            points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }
        return points;
    }
}
