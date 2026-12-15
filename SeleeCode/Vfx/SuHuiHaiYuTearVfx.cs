using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// The slowly falling tear of "溯回海语的摇篮": a glowing pale-blue droplet that starts above an
/// enemy and drifts down to that enemy's center, where <see cref="SuHuiHaiYuDeYaoLanPresentation"/>
/// swaps it for the shockwave burst.
///
/// Texture generated with Meowa and derived locally (see tools/vfx/make_su_hui_hai_yu.py); both
/// layers are additive so the black background of the render disappears.
/// </summary>
public partial class SuHuiHaiYuTearVfx : Node2D
{
    private const string TearPath = MainFile.ResPath + "/images/scenes/vfx/su_hui_hai_yu_tear.png";
    private const string BloomPath = MainFile.ResPath + "/images/scenes/vfx/su_hui_hai_yu_tear_bloom.png";

    /// <summary>The droplet is ~88% of the source texture height.</summary>
    private const float TextureHeight = 1024f;

    /// <summary>Squeeze the droplet horizontally so it reads as a slender teardrop.</summary>
    private const float WidthRatio = 0.68f;

    private const float FadeInSeconds = 0.45f;

    private Vector2 _start;
    private Vector2 _end;
    private float _fallSeconds = 2.8f;
    private float _height = 140f;
    private float _elapsed;
    private bool _landed;

    private Sprite2D? _bloom;

    public static SuHuiHaiYuTearVfx Create(Vector2 start, Vector2 end, float fallSeconds, float height)
    {
        return new SuHuiHaiYuTearVfx
        {
            _start = start,
            _end = end,
            _fallSeconds = Mathf.Max(fallSeconds, 0.05f),
            _height = Mathf.Max(height, 40f),
        };
    }

    public override void _Ready()
    {
        GlobalPosition = _start;
        Modulate = new Color(1f, 1f, 1f, 0f);

        float scale = _height / TextureHeight;

        var bloomTexture = LoadTexture(BloomPath);
        if (bloomTexture != null)
        {
            _bloom = new Sprite2D
            {
                Texture = bloomTexture,
                Material = Additive(),
                Scale = new Vector2(scale * 1.18f * WidthRatio, scale * 1.18f),
                Modulate = new Color(0.78f, 0.93f, 1f, 0.45f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(_bloom);
        }

        var tearTexture = LoadTexture(TearPath);
        if (tearTexture != null)
        {
            var tear = new Sprite2D
            {
                Texture = tearTexture,
                Material = Additive(),
                Scale = new Vector2(scale * WidthRatio, scale),
                Modulate = new Color(1f, 1f, 1f, 0.92f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(tear);
        }

        // Soft appear so the droplet condenses out of the dark instead of popping in.
        var tween = CreateTween();
        tween.TweenProperty(this, "modulate:a", 1f, FadeInSeconds);
    }

    public override void _Process(double delta)
    {
        if (_landed) return;

        _elapsed += (float)delta;
        float t = Mathf.Clamp(_elapsed / _fallSeconds, 0f, 1f);

        // Gentle acceleration: slow at first, a little quicker as it nears the target.
        float eased = Mathf.Lerp(t, t * t, 0.45f);
        GlobalPosition = _start.Lerp(_end, eased);

        // A soft breathing shimmer keeps a static sprite from looking frozen.
        if (_bloom != null)
        {
            float pulse = 1f + Mathf.Sin(_elapsed * 2.4f) * 0.06f;
            float baseScale = (_height / TextureHeight) * 1.18f * pulse;
            _bloom.Scale = new Vector2(baseScale * WidthRatio, baseScale);
        }
    }

    /// <summary>The tear reached the target: the director spawns the burst in its place.</summary>
    public void Land()
    {
        if (_landed) return;
        _landed = true;
        this.QueueFreeSafely();
    }

    /// <summary>Interrupted before it landed: leave nothing behind.</summary>
    public void Dissolve()
    {
        if (_landed) return;
        _landed = true;

        var tween = CreateTween();
        tween.TweenProperty(this, "modulate:a", 0f, 0.12f);
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    private static CanvasItemMaterial Additive()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    private static Texture2D? LoadTexture(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("Missing tear texture: " + path);
            return null;
        }

        return ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
    }
}
