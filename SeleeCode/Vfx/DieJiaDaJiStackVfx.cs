using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Two quantum diamonds converge over the caster, one cyan and one violet. They overlap and lock
/// on the exact frame the card grants its two 量子叠加 stacks, then release a small cross-star and
/// an expanding diamond pulse. The whole effect is fixed-size and self-destructs after its fade.
/// </summary>
public partial class DieJiaDaJiStackVfx : Node2D
{
    private Vector2 _point;
    private Line2D? _cyan;
    private Line2D? _violet;
    private bool _locked;

    public static DieJiaDaJiStackVfx Create(Vector2 point)
    {
        return new DieJiaDaJiStackVfx { _point = point };
    }

    public override void _Ready()
    {
        GlobalPosition = _point;
        AddGlow();
        _cyan = AddDiamond(
            new Color(0.50f, 0.92f, 1f, 1f),
            new Vector2(-108f, -34f),
            -0.64f);
        _violet = AddDiamond(
            new Color(0.72f, 0.40f, 1f, 1f),
            new Vector2(108f, 34f),
            0.64f);

        var cleanup = CreateTween();
        cleanup.TweenInterval(0.82f);
        cleanup.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    private void AddGlow()
    {
        var texture = DieJiaDaJiArt.Load(DieJiaDaJiArt.GlowPath);
        if (texture == null) return;
        float scale = 470f / texture.GetWidth();
        var glow = new Sprite2D
        {
            Texture = texture,
            Material = DieJiaDaJiArt.Additive(),
            Modulate = new Color(0.30f, 0.54f, 1f, 0f),
            Scale = Vector2.One * scale * 0.50f,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(glow);
        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(glow, "scale", Vector2.One * scale, DieJiaDaJiPresentation.StackSeconds)
            .SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(glow, "modulate:a", 0.24f, 0.12f);
        tween.TweenProperty(glow, "modulate:a", 0f, 0.40f).SetDelay(0.28f);
    }

    private Line2D AddDiamond(Color color, Vector2 start, float rotation)
    {
        var diamond = new Line2D
        {
            Points = DieJiaDaJiArt.DiamondPoints(92f),
            Closed = true,
            Width = 5.2f,
            DefaultColor = color,
            Material = DieJiaDaJiArt.Additive(),
            Position = start,
            Rotation = rotation,
            Scale = Vector2.One * 0.58f,
            Modulate = new Color(1f, 1f, 1f, 0f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        AddChild(diamond);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(diamond, "position", Vector2.Zero, DieJiaDaJiPresentation.StackSeconds)
            .SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(diamond, "rotation", 0f, DieJiaDaJiPresentation.StackSeconds)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(diamond, "scale", Vector2.One, DieJiaDaJiPresentation.StackSeconds)
            .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(diamond, "modulate:a", 0.94f, 0.08f);
        return diamond;
    }

    /// <summary>Locks the two overlapping diamonds on the power-application frame.</summary>
    public void Lock()
    {
        if (_locked) return;
        _locked = true;

        foreach (var diamond in new[] { _cyan, _violet })
        {
            if (diamond == null) continue;
            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(diamond, "scale", Vector2.One * 1.18f, 0.10f)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(diamond, "modulate:a", 0f, 0.32f).SetDelay(0.12f);
        }

        AddPulse();
        AddLockFlash();
        AddGlints();
    }

    private void AddPulse()
    {
        var pulse = new Line2D
        {
            Points = DieJiaDaJiArt.DiamondPoints(104f),
            Closed = true,
            Width = 4.4f,
            DefaultColor = new Color(0.76f, 0.94f, 1f, 1f),
            Material = DieJiaDaJiArt.Additive(),
            Scale = Vector2.One * 0.76f,
            Modulate = new Color(1f, 1f, 1f, 0.90f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        AddChild(pulse);
        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(pulse, "scale", Vector2.One * 1.86f, 0.38f)
            .SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(pulse, "modulate:a", 0f, 0.36f).SetDelay(0.025f);
        tween.TweenProperty(pulse, "width", 1.2f, 0.38f);
    }

    private void AddLockFlash()
    {
        var texture = DieJiaDaJiArt.Load(DieJiaDaJiArt.FlashPath);
        if (texture == null) return;
        float scale = 310f / texture.GetWidth();
        var flash = new Sprite2D
        {
            Texture = texture,
            Material = DieJiaDaJiArt.Additive(),
            Modulate = new Color(0.80f, 0.90f, 1f, 0f),
            Scale = Vector2.One * scale * 0.32f,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(flash);
        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(flash, "scale", Vector2.One * scale, 0.18f)
            .SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(flash, "modulate:a", 0.72f, 0.025f);
        tween.TweenProperty(flash, "modulate:a", 0f, 0.34f).SetDelay(0.06f);
    }

    private void AddGlints()
    {
        var texture = DieJiaDaJiArt.Load(DieJiaDaJiArt.GlintPath);
        if (texture == null) return;
        for (int i = 0; i < 8; i++)
        {
            float angle = Mathf.Tau * i / 8 + Mathf.Pi * 0.125f;
            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            var glint = new Sprite2D
            {
                Texture = texture,
                Material = DieJiaDaJiArt.Additive(),
                Modulate = i % 2 == 0
                    ? new Color(0.62f, 0.94f, 1f, 0.90f)
                    : new Color(0.76f, 0.46f, 1f, 0.86f),
                Position = direction * 46f,
                Scale = Vector2.One * 0.20f,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(glint);
            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(glint, "position", direction * 150f, 0.40f)
                .SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(glint, "modulate:a", 0f, 0.30f).SetDelay(0.10f);
        }
    }
}
