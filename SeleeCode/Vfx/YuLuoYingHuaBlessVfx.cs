using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Blessing phase of 「羽落映花」 (only when 简并动能 is granted): a vertical cyan pillar of light
/// rises behind the caster (on the room's back VFX container, mirroring the centre light line of
/// the card art), glowing rings spread across the ground at the caster's feet, four small crystal
/// feather-flowers bloom around them and feathers drift upward. The pillar peaks at
/// <see cref="PeakSeconds"/>, the moment the card applies 简并动能.
/// </summary>
public partial class YuLuoYingHuaBlessVfx : Node2D
{
    private const int RingSegments = 56;
    private const int RisingFeatherCount = 12;
    private const float PillarHeight = 350f;
    private const float FadeStartSeconds = 0.58f;
    private const float FadeSeconds = 0.42f;

    private sealed class RisingFeather
    {
        public Sprite2D Core = null!;
        public Sprite2D? Bloom;
        public float X;
        public float StartY;
        public float Rise;
        public float Drift;
        public float Spin;
        public float Phase;
        public float Scale;
        public float Delay;
        public float Duration;
    }

    private readonly List<RisingFeather> _rising = new();
    private Vector2 _point;
    private float _peakSeconds;
    private float _totalSeconds;
    private float _elapsed;
    private Node2D? _backRoot;

    public static YuLuoYingHuaBlessVfx Create(Vector2 point, float peakSeconds, float totalSeconds)
    {
        return new YuLuoYingHuaBlessVfx { _point = point, _peakSeconds = peakSeconds, _totalSeconds = totalSeconds };
    }

    public override void _Ready()
    {
        GlobalPosition = _point;
        var random = new RandomNumberGenerator();
        random.Randomize();

        BuildBackPillar();
        AddGroundRings();
        AddGroundFlowers(random);
        BuildRisingFeathers(random);

        float fadeStart = Mathf.Max(_peakSeconds + 0.16f, 0.30f);
        var fade = CreateTween();
        fade.TweenInterval(fadeStart);
        fade.TweenProperty(this, "modulate:a", 0f, FadeSeconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.In);
        fade.TweenInterval(0.06f);
        fade.TweenCallback(Callable.From(() => this.QueueFreeSafely()));

        if (_backRoot != null && GodotObject.IsInstanceValid(_backRoot))
        {
            var backFade = _backRoot.CreateTween();
            backFade.TweenInterval(fadeStart);
            backFade.TweenProperty(_backRoot, "modulate:a", 0f, FadeSeconds)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.In);
        }
    }

    public override void _ExitTree()
    {
        if (_backRoot != null && GodotObject.IsInstanceValid(_backRoot))
        {
            _backRoot.QueueFreeSafely();
        }
        _backRoot = null;
    }

    private void BuildBackPillar()
    {
        var room = NCombatRoom.Instance;
        if (room == null) return;

        var root = new Node2D();
        room.BackCombatVfxContainer.AddChildSafely(root);
        root.GlobalPosition = _point + new Vector2(0f, -40f);
        _backRoot = root;

        var glowTexture = YuLuoYingHuaArt.Load(YuLuoYingHuaArt.GlowPath);
        if (glowTexture != null)
        {
            AddColumn(root, glowTexture, targetWidth: 300f, targetHeight: 780f, tint: new Color(0.28f, 0.58f, 1f, 0f), peakAlpha: 0.30f, riseSeconds: 0.22f);
            AddColumn(root, glowTexture, targetWidth: 128f, targetHeight: 700f, tint: new Color(0.56f, 0.88f, 1f, 0f), peakAlpha: 0.36f, riseSeconds: 0.18f);
        }

        // Vertical light lines: wide blue haze -> cyan body -> white-cyan core (the card art's line).
        AddBeamLine(root, 20f, new Color(0.26f, 0.56f, 1f, 0f), 0.26f, 0.24f);
        AddBeamLine(root, 8f, new Color(0.48f, 0.82f, 1f, 0f), 0.56f, 0.20f);
        AddBeamLine(root, 4.5f, new Color(0.92f, 0.98f, 1f, 0f), 1.0f, 0.16f);
    }

    private void AddColumn(Node2D root, Texture2D texture, float targetWidth, float targetHeight, Color tint, float peakAlpha, float riseSeconds)
    {
        Vector2 finalScale = new(targetWidth / texture.GetWidth(), targetHeight / texture.GetHeight());
        var sprite = new Sprite2D
        {
            Texture = texture,
            Material = YuLuoYingHuaArt.Additive(),
            Modulate = tint,
            Scale = new Vector2(finalScale.X * 0.20f, finalScale.Y * 0.24f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        root.AddChild(sprite);

        var tween = sprite.CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(sprite, "scale", finalScale, riseSeconds)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(sprite, "modulate:a", peakAlpha, 0.07f);
    }

    private void AddBeamLine(Node2D root, float width, Color color, float peakAlpha, float riseSeconds)
    {
        var points = new Vector2[9];
        for (int i = 0; i < points.Length; i++)
        {
            float t = i / (float)(points.Length - 1);
            points[i] = new Vector2(0f, 10f - t * PillarHeight);
        }

        var line = new Line2D
        {
            Points = points,
            Width = width,
            DefaultColor = color,
            Material = YuLuoYingHuaArt.Additive(),
            Scale = new Vector2(1f, 0.12f),
            Modulate = new Color(1f, 1f, 1f, 0f),
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            Antialiased = true,
        };
        root.AddChild(line);

        var tween = line.CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(line, "scale", new Vector2(1f, 1f), riseSeconds)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(line, "modulate:a", peakAlpha, 0.06f);
    }

    private void AddGroundRings()
    {
        // A held glowing ring around the caster's feet, plus two rings spreading outward.
        AddRing(new Vector2(154f, 64f), 3.6f, new Color(0.62f, 0.88f, 1f, 1f), 0.36f, 1.0f, 0.0f, 0.24f, 0.62f, 14f);
        AddRing(new Vector2(154f, 64f), 5.0f, new Color(0.70f, 0.90f, 1f, 1f), 0.34f, 1.62f, 0.02f, 0.52f, 0.80f, 14f);
        AddRing(new Vector2(154f, 64f), 3.0f, new Color(0.94f, 0.99f, 1f, 1f), 0.30f, 1.28f, 0.12f, 0.46f, 0.58f, 14f);
    }

    private void AddRing(Vector2 radius, float width, Color color, float fromScale, float toScale, float delay, float duration, float peakAlpha, float offsetY)
    {
        var points = new Vector2[RingSegments];
        for (int i = 0; i < RingSegments; i++)
        {
            float angle = Mathf.Tau * i / RingSegments;
            points[i] = new Vector2(Mathf.Cos(angle) * radius.X, Mathf.Sin(angle) * radius.Y);
        }

        var ring = new Line2D
        {
            Points = points,
            Closed = true,
            Width = width,
            DefaultColor = color,
            Material = YuLuoYingHuaArt.Additive(),
            Position = new Vector2(0f, offsetY),
            Scale = Vector2.One * fromScale,
            Modulate = new Color(1f, 1f, 1f, 0f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        AddChild(ring);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(ring, "scale", Vector2.One * toScale, duration)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(ring, "modulate:a", peakAlpha, 0.06f).SetDelay(delay);
        if (toScale > 1.05f)
        {
            tween.TweenProperty(ring, "modulate:a", 0f, duration * 0.62f).SetDelay(delay + duration * 0.38f);
            tween.TweenProperty(ring, "width", width * 0.35f, duration)
                .SetDelay(delay)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
        }
    }

    private void AddGroundFlowers(RandomNumberGenerator random)
    {
        var feather = YuLuoYingHuaArt.Load(YuLuoYingHuaArt.FeatherPath);
        var bloom = YuLuoYingHuaArt.Load(YuLuoYingHuaArt.FeatherBloomPath);
        if (feather == null) return;

        // Four small feather-flowers on the ground plane around the caster (flattened in Y).
        (float X, float Y, float Size)[] spots =
        {
            (-158f, -4f, 74f),
            (158f, -4f, 74f),
            (-92f, 30f, 60f),
            (92f, 30f, 60f),
        };

        for (int f = 0; f < spots.Length; f++)
        {
            var spot = spots[f];
            var flower = new Node2D
            {
                Position = new Vector2(spot.X, spot.Y),
                Scale = new Vector2(1f, 0.52f),
            };
            AddChild(flower);

            const int petals = 6;
            float start = random.RandfRange(0f, Mathf.Tau);
            for (int i = 0; i < petals; i++)
            {
                float angle = start + Mathf.Tau * i / petals;
                YuLuoYingHuaArt.AddPetal(
                    flower,
                    feather,
                    bloom,
                    Vector2.Zero,
                    angle,
                    spot.Size,
                    innerRadius: 1f,
                    openSeconds: 0.18f,
                    delay: 0.06f + f * 0.035f + i * 0.014f,
                    fadeStart: FadeStartSeconds,
                    fadeSeconds: FadeSeconds,
                    tint: new Color(0.78f, 0.94f, 1f, 0.92f),
                    bloomAlpha: 0.40f);
            }
        }
    }

    private void BuildRisingFeathers(RandomNumberGenerator random)
    {
        var feather = YuLuoYingHuaArt.Load(YuLuoYingHuaArt.FeatherPath);
        var bloom = YuLuoYingHuaArt.Load(YuLuoYingHuaArt.FeatherBloomPath);
        if (feather == null) return;

        for (int i = 0; i < RisingFeatherCount; i++)
        {
            float size = random.RandfRange(0.048f, 0.082f);
            var core = new Sprite2D
            {
                Texture = feather,
                Material = YuLuoYingHuaArt.Additive(),
                Modulate = new Color(0.84f, 0.96f, 1f, 0f),
                Scale = Vector2.One * size,
                Visible = false,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(core);

            Sprite2D? bloomSprite = null;
            if (bloom != null)
            {
                bloomSprite = new Sprite2D
                {
                    Texture = bloom,
                    Material = YuLuoYingHuaArt.Additive(),
                    Modulate = new Color(0.46f, 0.72f, 1f, 0f),
                    Scale = Vector2.One * (size * 1.12f),
                    Visible = false,
                    TextureFilter = CanvasItem.TextureFilterEnum.Linear,
                };
                AddChild(bloomSprite);
            }

            float side = i % 2 == 0 ? 1f : -1f;
            _rising.Add(new RisingFeather
            {
                Core = core,
                Bloom = bloomSprite,
                X = side * random.RandfRange(34f, 150f),
                StartY = random.RandfRange(10f, 34f),
                Rise = random.RandfRange(170f, 265f),
                Drift = -side * random.RandfRange(8f, 28f),
                Spin = random.RandfRange(-2.6f, 2.6f),
                Phase = random.RandfRange(0f, Mathf.Tau),
                Scale = size,
                Delay = random.RandfRange(0f, 0.24f),
                Duration = random.RandfRange(0.52f, 0.74f),
            });
        }
    }

    public override void _Process(double delta)
    {
        _elapsed += (float)delta;

        foreach (var feather in _rising)
        {
            float t = (_elapsed - feather.Delay) / feather.Duration;
            if (t <= 0f || t >= 1f)
            {
                feather.Core.Visible = false;
                if (feather.Bloom != null) feather.Bloom.Visible = false;
                continue;
            }

            float eased = 1f - (1f - t) * (1f - t);
            Vector2 pos = new(
                feather.X + feather.Drift * eased + Mathf.Sin(t * Mathf.Tau + feather.Phase) * 14f,
                feather.StartY - feather.Rise * eased);
            float rotation = feather.Phase + feather.Spin * eased;
            float fadeIn = Mathf.Clamp(t / 0.18f, 0f, 1f);
            float fadeOut = 1f - Mathf.Clamp((t - 0.58f) / 0.42f, 0f, 1f);
            float alpha = fadeIn * fadeOut;

            ApplyFeather(feather.Core, pos, rotation, alpha, new Color(0.84f, 0.96f, 1f, 1f), feather.Scale);
            if (feather.Bloom != null)
            {
                ApplyFeather(feather.Bloom, pos, rotation, alpha * 0.45f, new Color(0.46f, 0.72f, 1f, 1f), feather.Scale * 1.12f);
            }
        }
    }

    private static void ApplyFeather(Sprite2D sprite, Vector2 pos, float rotation, float alpha, Color color, float scale)
    {
        if (!GodotObject.IsInstanceValid(sprite)) return;
        sprite.Visible = true;
        sprite.Position = pos;
        sprite.Rotation = rotation;
        sprite.Modulate = new Color(color.R, color.G, color.B, Mathf.Clamp(alpha, 0f, 1f));
        sprite.Scale = Vector2.One * scale;
    }
}
