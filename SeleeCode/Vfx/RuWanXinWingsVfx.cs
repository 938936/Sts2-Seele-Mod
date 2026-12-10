using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Light wings of "如晚星，谧引归途": a pair of pale-blue glowing wings unfolds across the middle of
/// the screen, backed by a soft bloom, a white core flash and a burst of star motes.
///
/// Mounted on <see cref="NCombatRoom.BackCombatVfxContainer"/> so the wings open *behind* the
/// creatures — the card art shows the character silhouetted against the light, not washed out by it.
/// The node is a one-shot: it opens, holds a beat, fades out and frees itself, so an interrupted
/// card play can never leave the light on screen.
/// </summary>
public partial class RuWanXinWingsVfx : Node2D
{
    private const string WingsPath = MainFile.ResPath + "/images/scenes/vfx/ru_wan_xin_wings.png";
    private const string BloomPath = MainFile.ResPath + "/images/scenes/vfx/ru_wan_xin_wings_bloom.png";
    private const string AuraPath = MainFile.ResPath + "/images/scenes/vfx/liang_zi_aura.png";
    private const string MotePath = MainFile.ResPath + "/images/scenes/vfx/liang_zi_mote.png";

    private const float OpenSeconds = 0.4f;
    private const float HoldSeconds = 0.6f;
    private const float FadeSeconds = 0.5f;

    private Vector2 _center;
    private float _targetWidth = 1700f;

    /// <summary>Builds the effect centered on the screen. Null outside a live combat.</summary>
    public static RuWanXinWingsVfx? Create()
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var size = room.GetViewportRect().Size;
        if (size.X < 100f || size.Y < 100f) return null;

        return new RuWanXinWingsVfx
        {
            _center = size * 0.5f,
            // Slightly wider than the screen: the feathers should bleed past both edges.
            _targetWidth = size.X * 1.08f,
        };
    }

    public override void _Ready()
    {
        GlobalPosition = _center;

        SpawnBloom();
        SpawnWings();
        SpawnCoreFlash();
        SpawnMotes();

        var tween = CreateTween();
        tween.TweenInterval(OpenSeconds + HoldSeconds);
        tween.TweenProperty(this, "modulate:a", 0f, FadeSeconds)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.InOut);
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    /// <summary>Diffuse pale-blue haze behind the feather: the light source of the whole effect.</summary>
    private void SpawnBloom()
    {
        var texture = LoadTexture(BloomPath);
        if (texture == null) return;

        float scale = _targetWidth * 1.12f / texture.GetWidth();

        var bloom = new Sprite2D
        {
            Texture = texture,
            Material = AdditiveMaterial(),
            Modulate = new Color(0.72f, 0.92f, 1f, 0f),
            Scale = new Vector2(scale * 0.45f, scale * 0.62f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(bloom);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(bloom, "scale", new Vector2(scale, scale), OpenSeconds * 1.35f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(bloom, "modulate:a", 0.62f, 0.16f);
    }

    /// <summary>Main wing sprite: unfolds horizontally from the center.</summary>
    private void SpawnWings()
    {
        var texture = LoadTexture(WingsPath);
        if (texture == null) return;

        float scale = _targetWidth / texture.GetWidth();

        var wings = new Sprite2D
        {
            Texture = texture,
            Material = AdditiveMaterial(),
            Modulate = new Color(1f, 1f, 1f, 0f),
            Scale = new Vector2(scale * 0.18f, scale * 0.66f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(wings);

        var tween = CreateTween();
        tween.SetParallel(true);

        // Horizontal expansion sells the "wings opening"; the slight vertical growth keeps it
        // from looking like a flat image stretched sideways.
        tween.TweenProperty(wings, "scale", new Vector2(scale, scale), OpenSeconds)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(wings, "modulate:a", 1f, 0.11f);
    }

    /// <summary>White flash at the center of the halo right as the wings snap open.</summary>
    private void SpawnCoreFlash()
    {
        var texture = LoadTexture(AuraPath);
        if (texture == null) return;

        float scale = _targetWidth * 0.62f / texture.GetWidth();

        var flash = new Sprite2D
        {
            Texture = texture,
            Material = AdditiveMaterial(),
            Modulate = new Color(0.85f, 0.97f, 1f, 0f),
            Scale = Vector2.One * scale * 0.35f,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(flash);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(flash, "scale", Vector2.One * scale * 1.15f, 0.3f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(flash, "modulate:a", 1f, 0.05f);
        tween.TweenProperty(flash, "modulate:a", 0f, 0.34f).SetDelay(0.12f);
    }

    /// <summary>Stardust thrown outward from the halo.</summary>
    private void SpawnMotes()
    {
        var texture = LoadTexture(MotePath);
        if (texture == null) return;

        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0.72f, 0.95f, 1f, 0f));
        gradient.AddPoint(0.18f, new Color(0.92f, 0.99f, 1f, 1f));
        gradient.AddPoint(0.6f, new Color(0.62f, 0.86f, 1f, 0.7f));
        gradient.SetColor(1, new Color(0.5f, 0.72f, 1f, 0f));

        AddChild(new CpuParticles2D
        {
            Texture = texture,
            Material = AdditiveMaterial(),
            Emitting = true,
            OneShot = true,
            Explosiveness = 1f,
            Amount = 26,
            Lifetime = 1.0,
            LocalCoords = true,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 120f,
            Direction = new Vector2(0f, -1f),
            Spread = 180f,
            Gravity = Vector2.Zero,
            InitialVelocityMin = 120f,
            InitialVelocityMax = 320f,
            DampingMin = 90f,
            DampingMax = 160f,
            AngularVelocityMin = -60f,
            AngularVelocityMax = 60f,
            ScaleAmountMin = 0.05f,
            ScaleAmountMax = 0.14f,
            ColorRamp = gradient,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        });
    }

    private static Texture2D? LoadTexture(string path)
    {
        var texture = ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
        if (texture == null)
        {
            MainFile.Logger.Warn("如晚星光翼特效：缺少贴图 " + path);
        }

        return texture;
    }

    private static CanvasItemMaterial AdditiveMaterial()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }
}
