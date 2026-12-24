using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Cast lead-in of 「羽落映花」: a soft cyan glow and a pair of expanding ground rings appear at the
/// caster's feet while a swirl of small feathers spirals upward. It lives for
/// <see cref="YuLuoYingHuaPresentation.FallSeconds"/> and is freed the moment the falling feathers
/// land on the enemies.
/// </summary>
public partial class YuLuoYingHuaCastVfx : Node2D
{
    private const int SwirlCount = 11;
    private const int RingSegments = 48;
    private const float RingRadiusX = 150f;
    private const float RingRadiusY = 62f;

    private sealed class SwirlFeather
    {
        public Sprite2D Core = null!;
        public Sprite2D Bloom = null!;
        public float Angle;
        public float Radius;
        public float BaseY;
        public float Rise;
        public float Orbit;
        public float Spin;
        public float Phase;
        public float Size;
        public float Scale;
        public float Delay;
    }

    private readonly List<SwirlFeather> _swirl = new();
    private Vector2 _point;
    private float _fallSeconds;
    private float _elapsed;

    public static YuLuoYingHuaCastVfx Create(Vector2 point, float fallSeconds)
    {
        return new YuLuoYingHuaCastVfx { _point = point, _fallSeconds = fallSeconds };
    }

    public override void _Ready()
    {
        GlobalPosition = _point;
        var random = new RandomNumberGenerator();
        random.Randomize();

        AddGlow();
        AddGroundRings();
        BuildSwirl(random);
    }

    private void AddGlow()
    {
        var glowTexture = YuLuoYingHuaArt.Load(YuLuoYingHuaArt.GlowPath);
        if (glowTexture == null) return;

        float scale = 620f / glowTexture.GetWidth();
        var glow = new Sprite2D
        {
            Texture = glowTexture,
            Material = YuLuoYingHuaArt.Additive(),
            Modulate = new Color(0.40f, 0.72f, 1f, 0f),
            Scale = Vector2.One * (scale * 0.45f),
            Position = new Vector2(0f, -90f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(glow);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(glow, "scale", Vector2.One * scale, _fallSeconds + 0.08f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(glow, "modulate:a", 0.22f, 0.12f);
        tween.TweenProperty(glow, "modulate:a", 0f, _fallSeconds).SetDelay(0.10f);
    }

    private void AddGroundRings()
    {
        AddRing(1.0f, 1.55f, 4.5f, new Color(0.66f, 0.90f, 1f, 1f), 0.62f, 0f);
        AddRing(0.8f, 1.30f, 3.0f, new Color(0.86f, 0.96f, 1f, 1f), 0.50f, 0.05f);
    }

    private void AddRing(float fromScale, float toScale, float width, Color color, float peakAlpha, float delay)
    {
        var points = new Vector2[RingSegments];
        for (int i = 0; i < RingSegments; i++)
        {
            float angle = Mathf.Tau * i / RingSegments;
            points[i] = new Vector2(Mathf.Cos(angle) * RingRadiusX, Mathf.Sin(angle) * RingRadiusY);
        }

        var ring = new Line2D
        {
            Points = points,
            Closed = true,
            Width = width,
            DefaultColor = color,
            Material = YuLuoYingHuaArt.Additive(),
            Position = new Vector2(0f, 16f),
            Scale = Vector2.One * fromScale,
            Modulate = new Color(1f, 1f, 1f, 0f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        AddChild(ring);

        float duration = Mathf.Max(_fallSeconds - delay, 0.1f);
        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(ring, "scale", Vector2.One * toScale, duration)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(ring, "modulate:a", peakAlpha, 0.06f).SetDelay(delay);
        tween.TweenProperty(ring, "modulate:a", 0f, duration * 0.72f).SetDelay(delay + duration * 0.28f);
    }

    private void BuildSwirl(RandomNumberGenerator random)
    {
        var feather = YuLuoYingHuaArt.Load(YuLuoYingHuaArt.FeatherPath);
        var bloom = YuLuoYingHuaArt.Load(YuLuoYingHuaArt.FeatherBloomPath);
        if (feather == null) return;

        for (int i = 0; i < SwirlCount; i++)
        {
            float size = random.RandfRange(0.060f, 0.105f);
            var core = new Sprite2D
            {
                Texture = feather,
                Material = YuLuoYingHuaArt.Additive(),
                Modulate = new Color(0.82f, 0.95f, 1f, 0f),
                Scale = Vector2.One * size,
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
                    TextureFilter = CanvasItem.TextureFilterEnum.Linear,
                };
                AddChild(bloomSprite);
            }

            _swirl.Add(new SwirlFeather
            {
                Core = core,
                Bloom = bloomSprite ?? core,
                Angle = Mathf.Tau * i / SwirlCount + random.RandfRange(-0.25f, 0.25f),
                Radius = random.RandfRange(78f, 128f),
                BaseY = random.RandfRange(8f, 30f),
                Rise = random.RandfRange(150f, 235f),
                Orbit = random.RandfRange(0.65f, 1.15f) * (i % 2 == 0 ? 1f : -1f),
                Spin = random.RandfRange(-2.4f, 2.4f),
                Phase = random.RandfRange(0f, Mathf.Tau),
                Size = size,
                Scale = size,
                Delay = random.RandfRange(0f, 0.10f),
            });
        }

        _elapsed = 0f;
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        _elapsed += (float)delta;
        float life = Mathf.Max(_fallSeconds + 0.06f, 0.2f);

        foreach (var feather in _swirl)
        {
            float t = Mathf.Clamp((_elapsed - feather.Delay) / Mathf.Max(life - feather.Delay, 0.1f), 0f, 1f);
            float eased = t * t * (3f - 2f * t);
            float angle = feather.Angle + feather.Orbit * eased;
            float radius = feather.Radius * (0.72f + 0.28f * eased);
            Vector2 pos = new(
                Mathf.Cos(angle) * radius,
                feather.BaseY + Mathf.Sin(angle) * 14f - feather.Rise * eased);

            float fadeIn = Mathf.Clamp(t / 0.16f, 0f, 1f);
            float fadeOut = 1f - Mathf.Clamp((t - 0.62f) / 0.38f, 0f, 1f);
            float alpha = fadeIn * fadeOut;
            float rotation = -0.9f + feather.Phase + feather.Spin * eased + Mathf.Sin(_elapsed * 5f + feather.Phase) * 0.22f;

            float pulse = 0.85f + 0.15f * Mathf.Sin(_elapsed * 8f + feather.Phase);
            ApplyFeather(feather.Core, pos, rotation, alpha, new Color(0.82f, 0.95f, 1f, 1f), feather.Scale * pulse);
            if (feather.Bloom != feather.Core)
            {
                ApplyFeather(feather.Bloom, pos, rotation, alpha * 0.45f, new Color(0.46f, 0.72f, 1f, 1f), feather.Scale * pulse * 1.12f);
            }

            if (t >= 1f)
            {
                feather.Core.Visible = false;
                if (feather.Bloom != feather.Core) feather.Bloom.Visible = false;
            }
        }
    }

    private static void ApplyFeather(Sprite2D sprite, Vector2 pos, float rotation, float alpha, Color color, float scale)
    {
        if (!GodotObject.IsInstanceValid(sprite)) return;
        sprite.Position = pos;
        sprite.Rotation = rotation;
        sprite.Modulate = new Color(color.R, color.G, color.B, Mathf.Clamp(alpha, 0f, 1f));
        sprite.Scale = Vector2.One * scale;
    }
}
