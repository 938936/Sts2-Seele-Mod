using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>Shared textures and small drawing / easing helpers of 「开启门扉」.</summary>
internal static class KaiQiMenFeiArt
{
    public const string PortalPath = MainFile.ResPath + "/images/scenes/vfx/kai_qi_men_fei_portal.png";
    public const string PortalBloomPath = MainFile.ResPath + "/images/scenes/vfx/kai_qi_men_fei_portal_bloom.png";
    public const string GlowPath = MainFile.ResPath + "/images/scenes/vfx/soft_glow.png";
    public const string SparklePath = MainFile.ResPath + "/images/scenes/vfx/diao_ling_sparkle.png";

    public static readonly Color Cyan = new(0.20f, 0.86f, 1f);
    public static readonly Color PaleCyan = new(0.72f, 0.97f, 1f);
    public static readonly Color Violet = new(0.62f, 0.32f, 1f);
    public static readonly Color Ink = new(0.018f, 0.012f, 0.045f);

    public static Texture2D? Load(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("开启门扉特效缺少贴图 " + path);
            return null;
        }
        return ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
    }

    public static CanvasItemMaterial Additive()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    public static float Clamp01(float value) => Mathf.Clamp(value, 0f, 1f);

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

    public static Vector2 Bezier(Vector2 a, Vector2 b, Vector2 c, float t)
    {
        float u = 1f - t;
        return u * u * a + 2f * u * t * b + t * t * c;
    }

    public static Line2D MakeLine(Node parent, Color color, float width, bool additive = false)
    {
        var line = new Line2D
        {
            Width = width,
            DefaultColor = color,
            Material = additive ? Additive() : null,
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            Antialiased = true,
        };
        parent.AddChildSafely(line);
        return line;
    }
}
