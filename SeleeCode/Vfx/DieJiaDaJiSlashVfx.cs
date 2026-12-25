using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// The target-side effect of 「叠加打击」. A cyan-white crescent sweeps into place with a close
/// violet afterimage. On the damage frame a second violet crescent crosses it, the card art's
/// long cross-star flashes, and two rings plus quantum glints burst outward. Every size is fixed;
/// the target supplies only the centre point.
/// </summary>
public partial class DieJiaDaJiSlashVfx : Node2D
{
    private const float SlashWidth = 660f;
    private const float LifetimeSeconds = 0.94f;

    private Vector2 _point;
    private Sprite2D? _body;
    private Sprite2D? _bloom;
    private bool _impacted;

    public static DieJiaDaJiSlashVfx Create(Vector2 point)
    {
        return new DieJiaDaJiSlashVfx { _point = point };
    }

    public override void _Ready()
    {
        GlobalPosition = _point;
        BuildPrimarySlash();

        var cleanup = CreateTween();
        cleanup.TweenInterval(LifetimeSeconds);
        cleanup.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    private void BuildPrimarySlash()
    {
        _bloom = AddSlashLayer(
            DieJiaDaJiArt.Load(DieJiaDaJiArt.SlashBloomPath),
            new Color(0.42f, 0.66f, 1f, 0f),
            1.08f,
            -0.52f);
        _body = AddSlashLayer(
            DieJiaDaJiArt.Load(DieJiaDaJiArt.SlashPath),
            new Color(0.88f, 0.98f, 1f, 0f),
            1f,
            -0.52f);

        foreach (var sprite in new[] { _bloom, _body })
        {
            if (sprite == null) continue;
            bool bloom = ReferenceEquals(sprite, _bloom);
            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(sprite, "position", Vector2.Zero, DieJiaDaJiPresentation.StrikeSeconds)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(sprite, "scale", Vector2.One * (SlashWidth / sprite.Texture.GetWidth()) * (bloom ? 1.08f : 1f), DieJiaDaJiPresentation.StrikeSeconds)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(sprite, "modulate:a", bloom ? 0.50f : 0.96f, 0.075f);
        }
    }

    private Sprite2D? AddSlashLayer(Texture2D? texture, Color tint, float sizeMultiplier, float rotation)
    {
        if (texture == null) return null;
        float scale = SlashWidth / texture.GetWidth() * sizeMultiplier;
        var sprite = new Sprite2D
        {
            Texture = texture,
            Material = DieJiaDaJiArt.Additive(),
            Modulate = tint,
            Position = new Vector2(-100f, 44f),
            Rotation = rotation - 0.18f,
            Scale = new Vector2(scale * 0.52f, scale * 0.72f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(sprite);
        return sprite;
    }

    /// <summary>Called by the director immediately before damage is dealt.</summary>
    public void Impact()
    {
        if (_impacted) return;
        _impacted = true;

        foreach (var sprite in new[] { _bloom, _body })
        {
            if (sprite == null) continue;
            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(sprite, "rotation", -0.44f, 0.12f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(sprite, "modulate:a", 0f, 0.34f).SetDelay(0.09f);
        }

        AddCrossingAfterimage();
        AddFlash();
        AddRings();
        AddGlints();
    }

    private void AddCrossingAfterimage()
    {
        AddCrossLayer(DieJiaDaJiArt.Load(DieJiaDaJiArt.SlashBloomPath), 1.10f, 0.44f);
        AddCrossLayer(DieJiaDaJiArt.Load(DieJiaDaJiArt.SlashPath), 0.92f, 0.82f);
    }

    private void AddCrossLayer(Texture2D? texture, float sizeMultiplier, float peakAlpha)
    {
        if (texture == null) return;
        float scale = SlashWidth / texture.GetWidth() * sizeMultiplier;
        var sprite = new Sprite2D
        {
            Texture = texture,
            Material = DieJiaDaJiArt.Additive(),
            Modulate = new Color(0.68f, 0.34f, 1f, 0f),
            Rotation = 0.76f,
            Scale = new Vector2(scale * 0.42f, scale * 0.72f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(sprite);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(sprite, "scale", new Vector2(scale * 1.06f, scale * 0.48f), 0.26f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(sprite, "rotation", 0.64f, 0.20f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(sprite, "modulate:a", peakAlpha, 0.035f);
        tween.TweenProperty(sprite, "modulate:a", 0f, 0.30f).SetDelay(0.055f);
    }

    private void AddFlash()
    {
        var flashTexture = DieJiaDaJiArt.Load(DieJiaDaJiArt.FlashPath);
        if (flashTexture != null)
        {
            float scale = 540f / flashTexture.GetWidth();
            var flash = new Sprite2D
            {
                Texture = flashTexture,
                Material = DieJiaDaJiArt.Additive(),
                Modulate = new Color(0.80f, 0.95f, 1f, 0f),
                Scale = Vector2.One * scale * 0.28f,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(flash);

            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(flash, "scale", Vector2.One * scale, 0.16f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(flash, "modulate:a", 0.92f, 0.025f);
            tween.TweenProperty(flash, "modulate:a", 0f, 0.34f).SetDelay(0.065f);
        }

        var glowTexture = DieJiaDaJiArt.Load(DieJiaDaJiArt.GlowPath);
        if (glowTexture == null) return;
        float glowScale = 700f / glowTexture.GetWidth();
        var glow = new Sprite2D
        {
            Texture = glowTexture,
            Material = DieJiaDaJiArt.Additive(),
            Modulate = new Color(0.28f, 0.56f, 1f, 0f),
            Scale = Vector2.One * glowScale * 0.45f,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(glow);
        var glowTween = CreateTween();
        glowTween.SetParallel(true);
        glowTween.TweenProperty(glow, "scale", Vector2.One * glowScale, 0.42f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        glowTween.TweenProperty(glow, "modulate:a", 0.25f, 0.05f);
        glowTween.TweenProperty(glow, "modulate:a", 0f, 0.38f).SetDelay(0.06f);
    }

    private void AddRings()
    {
        AddRing(94f, 4.2f, new Color(0.74f, 0.96f, 1f, 1f), 1.95f, 0f, 0.38f, 0.86f);
        AddRing(126f, 3.0f, new Color(0.66f, 0.34f, 1f, 1f), 1.58f, 0.045f, 0.40f, 0.68f);
    }

    private void AddRing(float radius, float width, Color color, float endScale, float delay, float duration, float peakAlpha)
    {
        var ring = new Line2D
        {
            Points = DieJiaDaJiArt.CirclePoints(radius, 56),
            Closed = true,
            Width = width,
            DefaultColor = color,
            Material = DieJiaDaJiArt.Additive(),
            Scale = Vector2.One * 0.30f,
            Modulate = new Color(1f, 1f, 1f, 0f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        AddChild(ring);
        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(ring, "scale", Vector2.One * endScale, duration).SetDelay(delay)
            .SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(ring, "modulate:a", peakAlpha, 0.035f).SetDelay(delay);
        tween.TweenProperty(ring, "modulate:a", 0f, duration - 0.04f).SetDelay(delay + 0.04f);
        tween.TweenProperty(ring, "width", width * 0.28f, duration).SetDelay(delay);
    }

    private void AddGlints()
    {
        var texture = DieJiaDaJiArt.Load(DieJiaDaJiArt.GlintPath);
        if (texture == null) return;
        var random = new RandomNumberGenerator();
        random.Randomize();

        for (int i = 0; i < 12; i++)
        {
            float angle = Mathf.Tau * i / 12 + random.RandfRange(-0.14f, 0.14f);
            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            var glint = new Sprite2D
            {
                Texture = texture,
                Material = DieJiaDaJiArt.Additive(),
                Modulate = i % 2 == 0
                    ? new Color(0.72f, 0.96f, 1f, 0.95f)
                    : new Color(0.72f, 0.42f, 1f, 0.90f),
                Position = direction * 24f,
                Rotation = random.RandfRange(-0.5f, 0.5f),
                Scale = Vector2.One * random.RandfRange(0.14f, 0.25f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(glint);
            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(glint, "position", direction * random.RandfRange(120f, 205f), 0.44f)
                .SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(glint, "rotation", glint.Rotation + random.RandfRange(-1.2f, 1.2f), 0.44f);
            tween.TweenProperty(glint, "modulate:a", 0f, 0.32f).SetDelay(0.12f);
        }
    }
}
