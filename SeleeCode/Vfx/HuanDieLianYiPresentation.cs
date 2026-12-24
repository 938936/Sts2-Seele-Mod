using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;
using Selee.SeleeCode.Audio;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Director for 「幻蝶涟漪」: a small ice-blue phantom butterfly and a golden-white energy slash fly
/// from the caster's hand to the target while a giant translucent wing unfurls behind the target
/// (on the room's back VFX container, mirroring the card art). The golden slash lands at
/// <see cref="ImpactSeconds"/>; the flash, the ripple rings, the impact sound and the damage all
/// land on that same frame. When the card's 叠加 draw triggers, <see cref="RippleDraw"/> sends a
/// second ripple wave and two small glowing butterflies back to the caster's hand.
///
/// The director lives on the combat room's VFX container, so an interrupted play (combat ends, the
/// room is replaced) takes the cast, the wing and the sound down with it. <see cref="Abort"/> is the
/// explicit path used by the card's <c>finally</c> block.
/// </summary>
public partial class HuanDieLianYiPresentation : Node
{
    private const string WingPath = MainFile.ResPath + "/images/scenes/vfx/huan_die_wing.png";
    private const string WingBloomPath = MainFile.ResPath + "/images/scenes/vfx/huan_die_wing_bloom.png";
    private const string GlowPath = MainFile.ResPath + "/images/scenes/vfx/soft_glow.png";

    /// <summary>Delay between the card being played and the golden slash hitting the target.</summary>
    public const float ImpactSeconds = HuanDieLianYiCastVfx.TravelSeconds;

    /// <summary>How long the hit aftermath keeps playing when 叠加 does not trigger.</summary>
    public const float AftermathSeconds = 0.36f;

    /// <summary>How long the 叠加 draw feedback keeps playing after the hit.</summary>
    public const float RippleSeconds = HuanDieLianYiRippleVfx.TravelSeconds;

    /// <summary>Fixed on-screen width of the phantom butterfly behind the target.</summary>
    private const float BackWingWidth = 560f;

    /// <summary>How long the giant wing takes to open; it is fully open right at the hit frame.</summary>
    private const float WingOpenDelay = 0.07f;
    private const float WingOpenSeconds = ImpactSeconds - WingOpenDelay;

    /// <summary>Safety net: never keep the node (and its audio) alive for longer than this.</summary>
    private const double MaxLifetimeSeconds = 20d;

    private Creature? _target;
    private Vector2 _origin;
    private Vector2 _impactPoint;

    private HuanDieLianYiCastVfx? _cast;
    private AudioStreamPlayer? _castSfx;

    private Node2D? _backRoot;
    private Tween? _wingTween;
    private Sprite2D? _wingCore;
    private Sprite2D? _wingBloom;
    private Sprite2D? _wingGlow;
    private bool _backWingFading;

    private bool _impacted;
    private bool _finished;
    private double _life;
    private double _aftermathEndsAt;
    private double _rippleEndsAt;
    private double _finishAt;

    private readonly TaskCompletionSource _aftermathDone = new();
    private readonly TaskCompletionSource _rippleDone = new();

    public static HuanDieLianYiPresentation? Create(Creature caster, Creature target)
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var casterNode = caster.GetCreatureNode();
        var targetNode = target.GetCreatureNode();
        if (casterNode == null || targetNode == null) return null;

        // Right-hand side, slightly above the middle of the caster's own model bounds.
        var bounds = casterNode.Hitbox;
        Vector2 origin = bounds.Size.X > 1f && bounds.Size.Y > 1f
            ? new Vector2(
                bounds.GlobalPosition.X + bounds.Size.X * 0.78f,
                bounds.GlobalPosition.Y + bounds.Size.Y * 0.44f)
            : casterNode.VfxSpawnPosition;

        var presentation = new HuanDieLianYiPresentation
        {
            _target = target,
            _origin = origin,
            _impactPoint = targetNode.VfxSpawnPosition,
        };
        room.CombatVfxContainer.AddChildSafely(presentation);
        return presentation;
    }

    public override void _Ready()
    {
        // Aborted / settled before the node entered the tree (deferred add + instant fast mode).
        if (_finished || _impacted)
        {
            Finish();
            return;
        }

        BuildBackWing();

        _cast = HuanDieLianYiCastVfx.Create(_origin, _impactPoint, ImpactSeconds);
        AddChild(_cast);

        _castSfx = SeleeAudio.PlayHuanDieCast();
    }

    public override void _ExitTree()
    {
        // The room went away mid-run: never leave the card waiting.
        _aftermathDone.TrySetResult();
        _rippleDone.TrySetResult();
        FreeBackWing();
    }

    /// <summary>
    /// Blocks until the golden slash lands. Uses the game's own <c>Cmd.Wait</c> so the player's
    /// fast-mode setting (including the "instant" mode used for quick testing) keeps working.
    /// </summary>
    public async Task WaitCastAsync()
    {
        await Cmd.Wait(ImpactSeconds);
    }

    /// <summary>Blocks until the hit aftermath is over (no 叠加 draw).</summary>
    public async Task WaitAftermathAsync()
    {
        await WaitUntilAsync(_aftermathEndsAt, _aftermathDone.Task);
    }

    /// <summary>Blocks until the two draw butterflies reach the caster's hand.</summary>
    public async Task WaitRippleAsync()
    {
        await WaitUntilAsync(_rippleEndsAt, _rippleDone.Task);
    }

    private async Task WaitUntilAsync(double endsAt, Task done)
    {
        if (endsAt <= 0d) return;
        double remaining = endsAt - _life;
        if (remaining <= 0d) return;

        // The director's own clock ends the wait; Cmd.Wait is the fallback for instant fast mode,
        // an ended combat or a room that was already freed.
        await Task.WhenAny(done, Cmd.Wait((float)remaining + 0.05f));
    }

    public override void _Process(double delta)
    {
        if (_finished) return;

        _life += delta;

        if (_aftermathEndsAt > 0d && _life >= _aftermathEndsAt)
        {
            _aftermathDone.TrySetResult();
        }

        if (_rippleEndsAt > 0d && _life >= _rippleEndsAt)
        {
            _rippleDone.TrySetResult();
        }

        if (_life > MaxLifetimeSeconds || (_finishAt > 0d && _life >= _finishAt))
        {
            Finish();
        }
    }

    /// <summary>
    /// The golden slash reaches the target: cut the cast sound, play the impact burst, the impact
    /// sound and fade the giant wing on the damage frame. Idempotent.
    /// </summary>
    public void Impact()
    {
        if (_impacted || _finished) return;
        _impacted = true;

        // Instant fast mode settled the card before the node entered the tree: skip the show.
        if (!IsInsideTree())
        {
            Finish();
            return;
        }

        SeleeAudio.StopSfx(_castSfx);
        _castSfx = null;

        if (_cast != null && GodotObject.IsInstanceValid(_cast))
        {
            _cast.QueueFreeSafely();
        }
        _cast = null;

        var node = _target?.GetCreatureNode();
        Vector2 point = node != null ? node.VfxSpawnPosition : _impactPoint;
        this.AddChildSafely(HuanDieLianYiImpactVfx.Create(point));

        SeleeAudio.PlayHuanDieImpact();
        FadeBackWing(AftermathSeconds + 0.10f);

        _aftermathEndsAt = _life + AftermathSeconds;
        _finishAt = Math.Max(_finishAt, _aftermathEndsAt + 0.24d);
    }

    /// <summary>
    /// 叠加 triggered: a second ripple wave and two glowing butterflies carry the two drawn cards
    /// back to the caster's hand. Only called on the local player's screen.
    /// </summary>
    public void RippleDraw()
    {
        if (_finished || !_impacted) return;

        if (IsInsideTree())
        {
            var node = _target?.GetCreatureNode();
            Vector2 point = node != null ? node.VfxSpawnPosition : _impactPoint;
            this.AddChildSafely(HuanDieLianYiRippleVfx.Create(point, _origin, RippleSeconds));
            SeleeAudio.PlayHuanDieRipple();
        }

        _rippleEndsAt = _life + RippleSeconds;
        _finishAt = Math.Max(_finishAt, _rippleEndsAt + 0.32d);
    }

    /// <summary>
    /// Called from the card's <c>finally</c>: an interrupted play before the hit cuts the cast
    /// sound and fades the wing out so nothing is left behind. After an impact this is a no-op,
    /// because the hit still needs its dissolve.
    /// </summary>
    public void Abort()
    {
        if (!GodotObject.IsInstanceValid(this) || _finished || _impacted) return;

        _finished = true;
        SetProcess(false);
        _aftermathDone.TrySetResult();
        _rippleDone.TrySetResult();

        SeleeAudio.StopSfx(_castSfx);
        _castSfx = null;

        FadeBackWing(0.10f);

        if (!IsInsideTree())
        {
            this.QueueFreeSafely();
            return;
        }

        var tween = CreateTween();
        tween.TweenInterval(0.12f);
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    private void Finish()
    {
        _finished = true;
        SetProcess(false);
        _aftermathDone.TrySetResult();
        _rippleDone.TrySetResult();

        SeleeAudio.StopSfx(_castSfx);
        _castSfx = null;

        FreeBackWing();
        this.QueueFreeSafely();
    }

    /// <summary>
    /// The giant wing behind the target. It lives on <see cref="NCombatRoom.BackCombatVfxContainer"/>
    /// (behind the characters, in front of the background) so the target stays crisp in front of it.
    /// </summary>
    private void BuildBackWing()
    {
        var room = NCombatRoom.Instance;
        var texture = LoadTexture(WingPath);
        if (room == null || texture == null) return;

        var bloomTexture = LoadTexture(WingBloomPath);
        float scale = BackWingWidth / texture.GetWidth();

        var root = new Node2D();

        var glowTexture = LoadTexture(GlowPath);
        if (glowTexture != null)
        {
            float glowScale = 920f / glowTexture.GetWidth();
            _wingGlow = new Sprite2D
            {
                Texture = glowTexture,
                Material = Additive(),
                Modulate = new Color(0.38f, 0.72f, 1f, 0f),
                Scale = Vector2.One * glowScale * 0.50f,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            root.AddChild(_wingGlow);
        }

        if (bloomTexture != null)
        {
            _wingBloom = new Sprite2D
            {
                Texture = bloomTexture,
                Material = Additive(),
                Modulate = new Color(0.42f, 0.76f, 1f, 0f),
                Scale = new Vector2(scale * 0.16f, scale * 0.86f),
                Rotation = -0.12f,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            root.AddChild(_wingBloom);
        }

        _wingCore = new Sprite2D
        {
            Texture = texture,
            Material = Additive(),
            Modulate = new Color(0.86f, 0.95f, 1f, 0f),
            Scale = new Vector2(scale * 0.12f, scale * 0.82f),
            Rotation = -0.12f,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        root.AddChild(_wingCore);

        room.BackCombatVfxContainer.AddChildSafely(root);
        root.GlobalPosition = _impactPoint + new Vector2(-6f, -4f);
        _backRoot = root;

        var tween = root.CreateTween();
        tween.SetParallel(true);

        // The wing unfurls from the spine outward (scale.x grows, scale.y settles) with a small
        // overshoot, so it reads as a butterfly opening right as the slash arrives.
        tween.TweenProperty(_wingCore, "scale", Vector2.One * scale, WingOpenSeconds)
            .SetDelay(WingOpenDelay)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(_wingCore, "rotation", 0.02f, WingOpenSeconds)
            .SetDelay(WingOpenDelay)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(_wingCore, "modulate:a", 0.82f, 0.10f).SetDelay(WingOpenDelay);

        if (_wingBloom != null)
        {
            tween.TweenProperty(_wingBloom, "scale", Vector2.One * (scale * 1.06f), WingOpenSeconds)
                .SetDelay(WingOpenDelay)
                .SetTrans(Tween.TransitionType.Back)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(_wingBloom, "rotation", 0.02f, WingOpenSeconds)
                .SetDelay(WingOpenDelay)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(_wingBloom, "modulate:a", 0.58f, 0.12f).SetDelay(WingOpenDelay);
        }

        if (_wingGlow != null)
        {
            float glowScale = 920f / _wingGlow.Texture!.GetWidth();
            tween.TweenProperty(_wingGlow, "scale", Vector2.One * glowScale, WingOpenSeconds + 0.06f)
                .SetDelay(WingOpenDelay)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(_wingGlow, "modulate:a", 0.22f, 0.12f).SetDelay(WingOpenDelay);
        }

        _wingTween = tween;
    }

    private void FadeBackWing(float seconds)
    {
        if (_backWingFading) return;
        _backWingFading = true;

        if (_wingTween != null && GodotObject.IsInstanceValid(_wingTween))
        {
            _wingTween.Kill();
        }
        _wingTween = null;

        if (_backRoot == null || !GodotObject.IsInstanceValid(_backRoot))
        {
            _backRoot = null;
            return;
        }

        if (!_backRoot.IsInsideTree())
        {
            FreeBackWing();
            return;
        }

        var tween = _backRoot.CreateTween();
        tween.SetParallel(true);
        if (_wingCore != null)
        {
            tween.TweenProperty(_wingCore, "modulate:a", 0f, seconds)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.In);
        }
        if (_wingBloom != null)
        {
            tween.TweenProperty(_wingBloom, "modulate:a", 0f, seconds)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.In);
        }
        if (_wingGlow != null)
        {
            tween.TweenProperty(_wingGlow, "modulate:a", 0f, seconds)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.In);
        }

        var root = _backRoot;
        _backRoot = null;
        _wingCore = null;
        _wingBloom = null;
        _wingGlow = null;
        tween.Chain().TweenCallback(Callable.From(() =>
        {
            if (GodotObject.IsInstanceValid(root))
            {
                root.QueueFreeSafely();
            }
        }));
    }

    private void FreeBackWing()
    {
        if (_wingTween != null && GodotObject.IsInstanceValid(_wingTween))
        {
            _wingTween.Kill();
        }
        _wingTween = null;

        if (_backRoot != null && GodotObject.IsInstanceValid(_backRoot))
        {
            _backRoot.QueueFreeSafely();
        }
        _backRoot = null;
        _wingCore = null;
        _wingBloom = null;
        _wingGlow = null;
    }

    private static CanvasItemMaterial Additive()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    private static Texture2D? LoadTexture(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("Missing HuanDieLianYi VFX texture: " + path);
            return null;
        }

        return ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
    }
}
