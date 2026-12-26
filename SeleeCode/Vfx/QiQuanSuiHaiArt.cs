using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>Shared textures and drawing helpers for 「七拳碎海」.</summary>
internal static class QiQuanSuiHaiArt
{
    public const string GlowPath = MainFile.ResPath + "/images/scenes/vfx/soft_glow.png";

    public static readonly Color PaleCyan = new(0.72f, 0.94f, 1f);
    public static readonly Color OceanBlue = new(0.08f, 0.52f, 0.86f);
    public static readonly Color DeepPlate = new(0.008f, 0.025f, 0.065f);

    public static Texture2D? LoadGlow()
    {
        if (!ResourceLoader.Exists(GlowPath))
        {
            MainFile.Logger.Warn("七拳碎海特效缺少贴图 " + GlowPath);
            return null;
        }
        return ResourceLoader.Load<Texture2D>(GlowPath, null, ResourceLoader.CacheMode.Reuse);
    }

    public static CanvasItemMaterial Additive()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    public static Line2D MakeLine(Node parent, Color color, float width, bool additive = false)
    {
        var line = new Line2D
        {
            DefaultColor = color,
            Width = width,
            Antialiased = true,
            Material = additive ? Additive() : null,
        };
        parent.AddChildSafely(line);
        return line;
    }

    public static Vector2[] PolygonCircle(float radius, int segments)
    {
        var points = new Vector2[segments];
        for (int i = 0; i < segments; i++)
        {
            float angle = Mathf.Tau * i / segments - Mathf.Pi * 0.5f;
            points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }
        return points;
    }

    public static float SmoothStep(float value)
    {
        float t = Mathf.Clamp(value, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    public static float EaseOutCubic(float value)
    {
        float t = 1f - Mathf.Clamp(value, 0f, 1f);
        return 1f - t * t * t;
    }

    public static float EaseOutQuart(float value)
    {
        float t = 1f - Mathf.Clamp(value, 0f, 1f);
        t *= t;
        return 1f - t * t;
    }
}
