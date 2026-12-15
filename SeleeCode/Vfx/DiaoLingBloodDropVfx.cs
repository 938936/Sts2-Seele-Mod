using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// The small blood drop of "凋零，只为盛开": it appears above the caster, falls onto the caster's
/// body and, on impact, bursts into a few red droplets.
///
/// The fall is driven by the director through <see cref="SetFallProgress"/>, so the drop is on the
/// body exactly in the frame the card settles the HP loss. Textures are drawn locally, no credits
/// (see tools/vfx/make_diao_ling.py).
/// </summary>
public partial class DiaoLingBloodDropVfx : Node2D
{
    private const string DropPath = MainFile.ResPath + "/images/scenes/vfx/diao_ling_blood_drop.png";
    private const string BlobPath = MainFile.ResPath + "/images/scenes/vfx/diao_ling_blood_blob.png";
    private const string FlashPath = MainFile.ResPath + "/images/scenes/vfx/soft_glow.png";

    /// <summary>On-screen height of the drop: small on purpose, it must not read as a projectile.</summary>
    private const float DropHeight = 56f;

    private const float SplashSeconds = 0.46f;
    private const int SplashCount = 9;

    private Vector2 _start;
    private Vector2 _end;
    private Sprite2D? _drop;
    private float _dropScale = 1f;
    private bool _landed;

    /// <param name="start">Where the drop appears (above the caster).</param>
    /// <param name="end">Where the bottom of the drop touches the caster.</param>
    public static DiaoLingBloodDropVfx Create(Vector2 start, Vector2 end)
    {
        return new DiaoLingBloodDropVfx
        {
            _start = start,
            _end = end,
        };
    }

    public override void _Ready()
    {
        GlobalPosition = _start;

        var texture = LoadTexture(DropPath);
        if (texture == null)
        {
            return;
        }

        _dropScale = DropHeight / texture.GetHeight();
        _drop = new Sprite2D
        {
            Texture = texture,
            Centered = false,
            // The round bulb leads the fall, so the node sits on the bottom of the texture: the
            // node position is the contact point.
            Offset = new Vector2(-texture.GetWidth() * 0.5f, -texture.GetHeight()),
            Scale = Vector2.One * _dropScale,
            Modulate = new Color(1f, 1f, 1f, 0f),
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        };
        AddChild(_drop);
    }

    /// <summary>Moves the drop along its fall; <paramref name="t"/> is 0..1 over the fall time.</summary>
    public void SetFallProgress(float t)
    {
        if (_landed || _drop == null)
        {
            return;
        }

        t = Mathf.Clamp(t, 0f, 1f);

        // Gravity-like: slow at first, quick at the end.
        float eased = Mathf.Lerp(t, t * t, 0.8f);
        GlobalPosition = _start.Lerp(_end, eased);

        // Stretch with the speed, and condense out of nothing over the first few frames.
        float stretch = 1f + 0.30f * t;
        _drop.Scale = new Vector2(_dropScale / Mathf.Sqrt(stretch), _dropScale * stretch);
        _drop.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(t / 0.10f, 0f, 1f));
    }

    /// <summary>The drop touches the caster: it bursts into a short splash. Idempotent.</summary>
    public void Land()
    {
        if (_landed)
        {
            return;
        }

        _landed = true;
        GlobalPosition = _end;

        SpawnFlash();
        SpawnSplash();

        if (_drop != null)
        {
            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(_drop, "scale", new Vector2(_dropScale * 1.8f, _dropScale * 0.22f), 0.09f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(_drop, "modulate:a", 0f, 0.11f);
        }

        var lifetime = CreateTween();
        lifetime.TweenInterval(SplashSeconds + 0.1f);
        lifetime.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    /// <summary>Short red glow on the impact point.</summary>
    private void SpawnFlash()
    {
        var texture = LoadTexture(FlashPath);
        if (texture == null)
        {
            return;
        }

        var flash = new Sprite2D
        {
            Texture = texture,
            Material = Additive(),
            Modulate = new Color(1f, 0.12f, 0.18f, 0f),
            Scale = Vector2.One * 0.35f,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(flash);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(flash, "scale", Vector2.One * 1.05f, 0.22f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(flash, "modulate:a", 0.9f, 0.03f);
        tween.TweenProperty(flash, "modulate:a", 0f, 0.24f).SetDelay(0.04f);
    }

    /// <summary>A few droplets thrown up and outward, then pulled down by gravity.</summary>
    private void SpawnSplash()
    {
        var texture = LoadTexture(BlobPath);
        if (texture == null)
        {
            return;
        }

        var gradient = new Gradient();
        gradient.SetColor(0, new Color(1f, 1f, 1f, 1f));
        gradient.SetColor(1, new Color(1f, 1f, 1f, 0f));

        AddChild(new CpuParticles2D
        {
            Texture = texture,
            Emitting = true,
            OneShot = true,
            Explosiveness = 0.95f,
            Amount = SplashCount,
            Lifetime = SplashSeconds,
            LocalCoords = false,
            Direction = new Vector2(0f, -1f),
            Spread = 78f,
            Gravity = new Vector2(0f, 1100f),
            InitialVelocityMin = 150f,
            InitialVelocityMax = 380f,
            ScaleAmountMin = 0.16f,
            ScaleAmountMax = 0.38f,
            ColorRamp = gradient,
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        });
    }

    private static CanvasItemMaterial Additive()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    private static Texture2D? LoadTexture(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("凋零，只为盛开：缺少贴图 " + path);
            return null;
        }

        return ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
    }
}
