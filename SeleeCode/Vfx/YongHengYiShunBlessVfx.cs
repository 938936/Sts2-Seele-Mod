using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Quantum Superposition feedback of 「永恒=一瞬」, spawned on the caster when the power is granted:
/// six small starlight glints spiral inward, a thin ring contracts into the caster, and on the
/// <see cref="SealSeconds"/> frame a single cold-blue glint pops and a soft ring breathes out.
/// Fixed size, light enough not to hide the caster, frees itself after <see cref="LifetimeSeconds"/>.
/// </summary>
public partial class YongHengYiShunBlessVfx : Node2D
{
    public const float SealSeconds = 0.20f;
    public const float LifetimeSeconds = 0.46f;

    private const int MoteCount = 6;
    private const int RingSegments = 56;

    private Vector2 _center;

    public static YongHengYiShunBlessVfx Create(Vector2 casterPoint)
    {
        return new YongHengYiShunBlessVfx { _center = casterPoint + new Vector2(0f, -28f) };
    }

    public override void _Ready()
    {
        GlobalPosition = _center;
        var random = new RandomNumberGenerator();
        random.Randomize();

        AddGlow();
        AddContractRing();
        AddMotes(random);
        AddSealPulse();

        var freeTween = CreateTween();
        freeTween.TweenInterval(LifetimeSeconds);
        freeTween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    private void AddGlow()
    {
        var texture = YongHengYiShunArt.Load(YongHengYiShunArt.GlowPath);
        if (texture == null) return;

        float scale = 320f / texture.GetWidth();
        var glow = new Sprite2D
        {
            Texture = texture,
            Material = YongHengYiShunArt.Additive(),
            Modulate = new Color(0.40f, 0.72f, 1f, 0f),
            Scale = Vector2.One * (scale * 0.45f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(glow);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(glow, "scale", Vector2.One * scale, 0.24f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(glow, "modulate:a", 0.30f, 0.06f);
        tween.TweenProperty(glow, "modulate:a", 0f, 0.26f).SetDelay(0.14f);
    }

    private void AddContractRing()
    {
        var ring = new Line2D
        {
            Points = YongHengYiShunArt.CirclePoints(80f, RingSegments),
            Closed = true,
            Width = 2.8f,
            DefaultColor = new Color(0.68f, 0.90f, 1f, 1f),
            Material = YongHengYiShunArt.Additive(),
            Scale = Vector2.One,
            Modulate = new Color(1f, 1f, 1f, 0f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        AddChild(ring);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(ring, "scale", Vector2.One * 0.40f, SealSeconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.In);
        tween.TweenProperty(ring, "rotation", 0.9f, SealSeconds + 0.12f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(ring, "modulate:a", 0.74f, 0.04f);
        tween.TweenProperty(ring, "modulate:a", 0f, 0.10f).SetDelay(0.12f);
    }

    private void AddMotes(RandomNumberGenerator random)
    {
        var texture = YongHengYiShunArt.Load(YongHengYiShunArt.GlintPath);
        if (texture == null) return;

        for (int i = 0; i < MoteCount; i++)
        {
            float angle = Mathf.Tau * i / MoteCount + random.RandfRange(-0.25f, 0.25f);
            var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            float startRadius = random.RandfRange(74f, 102f);
            float endRadius = random.RandfRange(8f, 18f);
            float size = random.RandfRange(26f, 42f) / texture.GetWidth();

            var mote = new Sprite2D
            {
                Texture = texture,
                Material = YongHengYiShunArt.Additive(),
                Modulate = new Color(0.72f, 0.92f, 1f, 0f),
                Position = dir * startRadius,
                Rotation = random.RandfRange(0f, Mathf.Tau),
                Scale = Vector2.One * size,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(mote);

            float delay = random.RandfRange(0f, 0.035f);
            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(mote, "position", dir * endRadius, SealSeconds)
                .SetDelay(delay)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.In);
            tween.TweenProperty(mote, "rotation", mote.Rotation + random.RandfRange(-1.2f, 1.2f), SealSeconds + 0.06f)
                .SetDelay(delay)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(mote, "scale", Vector2.One * (size * 0.55f), SealSeconds)
                .SetDelay(delay)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tween.TweenProperty(mote, "modulate:a", 0.92f, 0.03f).SetDelay(delay);
            tween.TweenProperty(mote, "modulate:a", 0f, 0.07f).SetDelay(delay + SealSeconds - 0.05f);
        }
    }

    private void AddSealPulse()
    {
        // Center glint pops at the seal frame and a cool ring breathes outward.
        var glintTexture = YongHengYiShunArt.Load(YongHengYiShunArt.GlintPath);
        if (glintTexture != null)
        {
            float targetScale = 68f / glintTexture.GetWidth();
            var glint = new Sprite2D
            {
                Texture = glintTexture,
                Material = YongHengYiShunArt.Additive(),
                Modulate = new Color(0.90f, 0.98f, 1f, 0f),
                Scale = Vector2.One * (targetScale * 0.15f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(glint);

            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(glint, "scale", Vector2.One * targetScale, 0.16f)
                .SetDelay(SealSeconds)
                .SetTrans(Tween.TransitionType.Back)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(glint, "rotation", 0.55f, 0.24f)
                .SetDelay(SealSeconds)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(glint, "modulate:a", 0.95f, 0.03f).SetDelay(SealSeconds);
            tween.TweenProperty(glint, "modulate:a", 0f, 0.20f).SetDelay(SealSeconds + 0.05f);
        }

        var ring = new Line2D
        {
            Points = YongHengYiShunArt.CirclePoints(24f, RingSegments),
            Closed = true,
            Width = 2.6f,
            DefaultColor = new Color(0.76f, 0.92f, 1f, 1f),
            Material = YongHengYiShunArt.Additive(),
            Scale = Vector2.One * 0.80f,
            Modulate = new Color(1f, 1f, 1f, 0f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        AddChild(ring);

        var ringTween = CreateTween();
        ringTween.SetParallel(true);
        ringTween.TweenProperty(ring, "scale", Vector2.One * 3.9f, 0.22f)
            .SetDelay(SealSeconds)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        ringTween.TweenProperty(ring, "modulate:a", 0.72f, 0.03f).SetDelay(SealSeconds);
        ringTween.TweenProperty(ring, "modulate:a", 0f, 0.18f).SetDelay(SealSeconds + 0.04f);
        ringTween.TweenProperty(ring, "width", 0.9f, 0.22f).SetDelay(SealSeconds);
    }
}
