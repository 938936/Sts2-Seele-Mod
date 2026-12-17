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
/// Director for 「跨过黑夜的晨曦」: a blue phantom scythe appears above the target, swings down and
/// drags a semicircular blade light onto it. The metallic swing sound plays with the swing; the heavy
/// impact sound, the impact flash and the damage all land on the same frame.
///
/// The director lives on the combat room's VFX container, so an interrupted play (combat ends, the
/// room is replaced) takes the weapon, the blade light and the sound down with it.
/// <see cref="Abort"/> is the explicit path used by the card's <c>finally</c> block.
/// </summary>
public partial class KuaGuoHeiYeDeChenXiPresentation : Node
{
    /// <summary>Delay between the card being played and the blade light hitting the target.</summary>
    public const float ImpactSeconds = KuaGuoHeiYeSlashVfx.ImpactSeconds;

    /// <summary>How long the cut keeps fading after the damage lands.</summary>
    public const float DissolveSeconds = KuaGuoHeiYeSlashVfx.FadeSeconds;

    /// <summary>Safety net: never keep the node (and its audio) alive for longer than this.</summary>
    private const double MaxLifetimeSeconds = 20d;

    /// <summary>
    /// Fixed effect size, identical against every enemy. 墨影幻灵 (Vantom) has a 441-unit Bounds node
    /// drawn at 0.25 visual scale (~110); the old per-target rule floored that to 120, so 120 is the
    /// size "the Vantom gets" and is now used for all targets instead of scaling with the target's
    /// own hitbox.
    /// </summary>
    private const float FixedTargetSize = 120f;

    private Creature? _target;
    private Vector2 _hitPoint;
    private float _size;

    private KuaGuoHeiYeSlashVfx? _slash;
    private AudioStreamPlayer? _swingSfx;
    private bool _impacted;
    private double _life;

    public static KuaGuoHeiYeDeChenXiPresentation? Create(Creature target)
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var targetNode = target.GetCreatureNode();
        if (targetNode == null) return null;

        var presentation = new KuaGuoHeiYeDeChenXiPresentation
        {
            _target = target,
            _hitPoint = targetNode.VfxSpawnPosition,
            // Fixed size for every target: the slash must not grow or shrink with the enemy's hitbox.
            _size = FixedTargetSize,
        };
        room.CombatVfxContainer.AddChildSafely(presentation);
        return presentation;
    }

    public override void _Ready()
    {
        // Aborted before the node entered the tree (deferred add + instant fast mode): never start.
        if (_impacted)
        {
            this.QueueFreeSafely();
            return;
        }

        _slash = KuaGuoHeiYeSlashVfx.Create(_hitPoint, _size);
        AddChild(_slash);

        _swingSfx = SeleeAudio.PlayKuaGuoHeiYeSwing();
    }

    /// <summary>
    /// Blocks until the blade light lands. Uses the game's own <c>Cmd.Wait</c> so the player's
    /// fast-mode setting (including the "instant" mode used for quick testing) keeps working.
    /// </summary>
    public async Task WaitSwingAsync()
    {
        await Cmd.Wait(ImpactSeconds);
    }

    /// <summary>Blocks for the cut's dissolve so the card play ends together with it.</summary>
    public async Task WaitDissolveAsync()
    {
        await Cmd.Wait(DissolveSeconds);
    }

    public override void _Process(double delta)
    {
        _life += delta;
        if (_life > MaxLifetimeSeconds)
        {
            this.QueueFreeSafely();
        }
    }

    /// <summary>
    /// The blade light reaches the target: impact flash, heavy impact sound and the damage frame.
    /// Idempotent.
    /// </summary>
    public void Impact()
    {
        if (_impacted) return;
        _impacted = true;

        var node = _target?.GetCreatureNode();
        Vector2 point = node != null ? node.VfxSpawnPosition : _hitPoint;

        this.AddChildSafely(KuaGuoHeiYeImpactVfx.Create(point, _size));
        SeleeAudio.PlayKuaGuoHeiYeImpact();

        // The blade light and the flash dissolve on their own; outlive them, then disappear.
        var tween = CreateTween();
        tween.TweenInterval(DissolveSeconds + 0.2f);
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    /// <summary>
    /// Called from the card's <c>finally</c>: if the hit never landed (interrupted play), cut the
    /// swing sound and fade the weapon out so nothing is left behind. After an impact this is a
    /// no-op, because the cut still needs its dissolve.
    /// </summary>
    public void Abort()
    {
        if (!GodotObject.IsInstanceValid(this) || _impacted) return;
        _impacted = true;

        SeleeAudio.StopSfx(_swingSfx);
        _swingSfx = null;

        if (_slash != null && GodotObject.IsInstanceValid(_slash))
        {
            _slash.Dissolve();
        }
        _slash = null;

        // Give the weapon its short dissolve, then take the director down.
        var tween = CreateTween();
        tween.TweenInterval(0.14f);
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }
}
