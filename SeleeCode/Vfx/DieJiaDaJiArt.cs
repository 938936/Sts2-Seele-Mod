using Godot;

namespace Selee.SeleeCode.Vfx;

/// <summary>Shared textures and drawing helpers for 「叠加打击」.</summary>
internal static class DieJiaDaJiArt
{
    public const string SlashPath = MainFile.ResPath + "/images/scenes/vfx/die_jia_da_ji_slash.png";
    public const string SlashBloomPath = MainFile.ResPath + "/images/scenes/vfx/die_jia_da_ji_slash_bloom.png";
    public const string FlashPath = MainFile.ResPath + "/images/scenes/vfx/die_jia_da_ji_flash.png";
    public const string GlintPath = MainFile.ResPath + "/images/scenes/vfx/die_jia_da_ji_glint.png";
    public const string GlowPath = MainFile.ResPath + "/images/scenes/vfx/soft_glow.png";

    public static Texture2D? Load(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("叠加打击特效缺少贴图 " + path);
            return null;
        }

        return ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
    }

    public static CanvasItemMaterial Additive()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    public static Vector2[] DiamondPoints(float radius)
    {
        return
        [
            new Vector2(0f, -radius),
            new Vector2(radius * 0.72f, 0f),
            new Vector2(0f, radius),
            new Vector2(-radius * 0.72f, 0f),
        ];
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
}
