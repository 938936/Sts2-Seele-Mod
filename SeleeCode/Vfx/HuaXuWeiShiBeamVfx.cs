using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// White laser of "化虚为实": a soft-edged beam that shoots out of the caster's right hand and
/// reaches the target center exactly <see cref="TravelSeconds"/> after the card is played.
///
/// The beam is a single gaussian-profile texture (see tools/vfx/make_hua_xu_wei_shi.py) drawn as a
/// <see cref="Sprite2D"/> with a cropped region; growing the region grows the beam from the muzzle
/// towards the enemy while a moving flare marks the leading tip. Mounted on
/// <see cref="NCombatRoom.CombatVfxContainer"/> so it is freed with the room if the card is
/// interrupted, and every tween ends in <see cref="Node.QueueFree"/>.
/// </summary>
public partial class HuaXuWeiShiBeamVfx : Node2D
{
    private const string BeamPath = MainFile.ResPath + "/images/scenes/vfx/hua_xu_wei_shi_beam.png";
    private const string FlarePath = MainFile.ResPath + "/images/scenes/vfx/liang_zi_aura.png";

    /// <summary>Full glare height of the beam in pixels (the hot core inside it is ~1/6 of this).</summary>
    private const float BeamHeight = 172f;

    /// <summary>Self-destruct fallback when nobody calls Burst/Dissolve (interrupted animation).</summary>
    private const float IdleTimeoutSeconds = 6f;

    private Vector2 _origin;
    private Vector2 _target;
    private float _travelSeconds = 0.6f;
    private float _length = 1f;
    private float _elapsed;
    private float _idle;
    private bool _arrived;
    private bool _finished;

    private Sprite2D? _glow;
    private Sprite2D? _core;
    private Sprite2D? _head;
    private Sprite2D? _muzzle;

    public static HuaXuWeiShiBeamVfx Create(Vector2 origin, Vector2 target, float travelSeconds)
    {
        return new HuaXuWeiShiBeamVfx
        {
            _origin = origin,
            _target = target,
            _travelSeconds = Mathf.Max(travelSeconds, 0.01f),
        };
    }

    public override void _Ready()
    {
        GlobalPosition = _origin;

        var direction = _target - _origin;
        _length = Mathf.Max(direction.Length(), 1f);
        Rotation = direction.Angle();

        var beamTexture = LoadTexture(BeamPath);
        if (beamTexture != null)
        {
            // Wide halo + tighter hot band: together they read as a white beam with a soft edge.
            _glow = MakeBeamSprite(beamTexture, BeamHeight, new Color(0.66f, 0.82f, 1f, 0.62f));
            _core = MakeBeamSprite(beamTexture, BeamHeight * 0.34f, new Color(1f, 1f, 1f, 0.95f));
        }

        var flareTexture = LoadTexture(FlarePath);
        if (flareTexture != null)
        {
            _head = MakeFlare(flareTexture, 0.34f, new Color(0.85f, 0.94f, 1f, 0.95f));
            _head.Position = Vector2.Zero;

            _muzzle = MakeFlare(flareTexture, 0.16f, new Color(1f, 1f, 1f, 0.75f));
            _muzzle.Position = Vector2.Zero;

            // Let the muzzle flare bloom for a moment, then settle into a steady glow.
            var tween = CreateTween();
            tween.TweenProperty(_muzzle, "scale", Vector2.One * 0.26f, 0.12f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
        }

        ApplyLength(0f);
    }

    public override void _Process(double delta)
    {
        if (_finished) return;

        if (!_arrived)
        {
            _elapsed += (float)delta;
            float t = Mathf.Min(1f, _elapsed / _travelSeconds);

            // Constant speed: a laser reaches its target in one steady sweep.
            ApplyLength(t);

            if (t >= 1f)
            {
                _arrived = true;
                if (_head != null)
                {
                    _head.Scale *= 1.15f;
                }
            }

            return;
        }

        _idle += (float)delta;
        if (_idle > IdleTimeoutSeconds)
        {
            _finished = true;
            this.QueueFreeSafely();
        }
    }

    /// <summary>Impact: flash the tip and drop the beam almost instantly, then free the node.</summary>
    public void Burst()
    {
        if (_finished) return;

        ApplyLength(1f);
        _arrived = true;

        if (_head != null)
        {
            var flash = CreateTween();
            flash.SetParallel(true);
            flash.TweenProperty(_head, "scale", _head.Scale * 1.9f, 0.10f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            flash.TweenProperty(_head, "modulate:a", 0f, 0.14f);
        }

        FadeAndFree(0.05f, 0.14f);
    }

    /// <summary>Interrupted before it landed: nothing may stay on screen.</summary>
    public void Dissolve()
    {
        if (_finished) return;
        FadeAndFree(0f, 0.08f);
    }

    private void FadeAndFree(float delay, float duration)
    {
        if (_finished) return;
        _finished = true;

        var tween = CreateTween();
        tween.TweenProperty(this, "modulate:a", 0f, duration).SetDelay(delay);
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    private void ApplyLength(float progress)
    {
        if (_glow != null) SetRegionProgress(_glow, progress);
        if (_core != null) SetRegionProgress(_core, progress);

        if (_head != null)
        {
            _head.Position = new Vector2(_length * progress, 0f);
            // The leading flare is the brightest when the beam is still travelling.
            _head.Modulate = new Color(0.85f, 0.94f, 1f, progress >= 1f ? 0.7f : 0.95f);
        }
    }

    private static void SetRegionProgress(Sprite2D sprite, float progress)
    {
        if (sprite.Texture is not { } texture) return;

        float width = texture.GetWidth() * Mathf.Clamp(progress, 0f, 1f);
        sprite.RegionRect = new Rect2(0f, 0f, width, texture.GetHeight());
    }

    private Sprite2D MakeBeamSprite(Texture2D texture, float height, Color color)
    {
        float textureHeight = texture.GetHeight();
        float textureWidth = texture.GetWidth();

        var sprite = new Sprite2D
        {
            Texture = texture,
            // The texture is uniform along X, so cropping the region is the same as growing the
            // beam; the visual length then grows with the kept left edge anchored at the muzzle.
            RegionEnabled = true,
            RegionRect = new Rect2(0f, 0f, 0f, textureHeight),
            Centered = false,
            Offset = new Vector2(0f, -textureHeight * 0.5f),
            Scale = new Vector2(_length / textureWidth, height / textureHeight),
            Modulate = color,
            Material = Additive(),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(sprite);
        return sprite;
    }

    private Sprite2D MakeFlare(Texture2D texture, float scale, Color color)
    {
        var sprite = new Sprite2D
        {
            Texture = texture,
            Scale = Vector2.One * scale,
            Modulate = color,
            Material = Additive(),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(sprite);
        return sprite;
    }

    private static CanvasItemMaterial Additive()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    private static Texture2D? LoadTexture(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("Missing laser texture: " + path);
            return null;
        }

        return ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
    }
}
