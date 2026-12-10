using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Pale-blue blade light that sweeps horizontally across the enemy side and stops at the
/// rightmost enemy. Built in code so it can be spawned without a dedicated .tscn.
/// </summary>
public partial class DanShengSweepVfx : Node2D
{
    private const string TexturePath = MainFile.ResPath + "/images/scenes/vfx/dan_sheng_sweep.png";
    private const float Duration = 0.36f;

    private Vector2 _targetPosition;
    private float _bladeWidth;
    private float _startOffset;

    /// <param name="targetPosition">Final center position of the blade.</param>
    /// <param name="bladeWidth">Rendered width of the blade.</param>
    /// <param name="startOffset">Offset from the final center before the sweep starts (negative = left).</param>
    public static DanShengSweepVfx Create(Vector2 targetPosition, float bladeWidth, float startOffset)
    {
        return new DanShengSweepVfx
        {
            _targetPosition = targetPosition,
            _bladeWidth = bladeWidth,
            _startOffset = startOffset,
        };
    }

    public override void _Ready()
    {
        GlobalPosition = _targetPosition;

        var texture = ResourceLoader.Load<Texture2D>(TexturePath, null, ResourceLoader.CacheMode.Reuse);
        if (texture == null)
        {
            MainFile.Logger.Warn("Missing sweep VFX texture: " + TexturePath);
            this.QueueFreeSafely();
            return;
        }

        float baseScale = _bladeWidth / texture.GetWidth();

        // Soft outer glow: slightly larger and weaker than the core blade.
        var glow = MakeSprite(texture, new Color(0.35f, 0.72f, 1f, 0f), baseScale * 1.06f);
        glow.Position = new Vector2(_startOffset - 18f, 0f);
        glow.Rotation = 0f;
        glow.ZIndex = -1;
        AddChild(glow);

        // Bright core blade.
        var blade = MakeSprite(texture, new Color(0.78f, 0.94f, 1f, 0f), baseScale);
        blade.Position = new Vector2(_startOffset, 0f);
        blade.Rotation = 0f;
        AddChild(blade);

        var tween = CreateTween();
        tween.SetParallel(true);

        tween.TweenProperty(blade, "position:x", 0f, Duration)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(blade, "modulate:a", 1f, 0.05f);
        tween.TweenProperty(blade, "modulate:a", 0f, 0.17f).SetDelay(0.19f);

        tween.TweenProperty(glow, "position:x", 0f, Duration + 0.02f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(glow, "modulate:a", 0.55f, 0.07f);
        tween.TweenProperty(glow, "modulate:a", 0f, 0.22f).SetDelay(0.17f);

        tween.Finished += this.QueueFreeSafely;
    }

    private static Sprite2D MakeSprite(Texture2D texture, Color tint, float scale)
    {
        return new Sprite2D
        {
            Texture = texture,
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
            Modulate = tint,
            Scale = new Vector2(scale, scale),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
    }
}
