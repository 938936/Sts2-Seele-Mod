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
/// Presentation for "化虚为实": fires the laser from the caster's right hand, then on impact stops
/// the firing sound, plays the hit sound and spawns the spherical burst.
///
/// The director lives on the combat room's VFX container, so an interrupted card play (combat ends,
/// the room is replaced) takes the beam and the burst down with it. <see cref="Abort"/> is the
/// explicit path used by the card's <c>finally</c> block.
/// </summary>
public partial class HuaXuWeiShiPresentation : Node
{
    /// <summary>How long the laser takes to reach the target center.</summary>
    public const float TravelSeconds = 0.6f;

    /// <summary>Safety net: never keep the node (and its audio) alive for longer than this.</summary>
    private const double MaxLifetimeSeconds = 20d;

    private Creature? _target;
    private Vector2 _origin;
    private Vector2 _impactPoint;
    private HuaXuWeiShiBeamVfx? _beam;
    private AudioStreamPlayer? _firingSfx;
    private bool _impacted;
    private double _life;

    public static HuaXuWeiShiPresentation? Create(Creature caster, Creature target)
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var casterNode = caster.GetCreatureNode();
        var targetNode = target.GetCreatureNode();
        if (casterNode == null || targetNode == null) return null;

        // Right-hand side, middle height of the caster's own model bounds.
        var bounds = casterNode.Hitbox;
        var origin = new Vector2(
            bounds.GlobalPosition.X + bounds.Size.X * 0.9f,
            bounds.GlobalPosition.Y + bounds.Size.Y * 0.5f);

        var presentation = new HuaXuWeiShiPresentation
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
        // Aborted before the node entered the tree (deferred add + instant fast mode): never start.
        if (_impacted)
        {
            this.QueueFreeSafely();
            return;
        }

        _beam = HuaXuWeiShiBeamVfx.Create(_origin, _impactPoint, TravelSeconds);
        AddChild(_beam);

        _firingSfx = SeleeAudio.PlayHuaXuWeiShiFiring();
    }

    /// <summary>
    /// Blocks until the beam reaches the target. Uses the game's own <c>Cmd.Wait</c> so the
    /// player's fast-mode setting (including the "instant" mode that skips animations for quick
    /// testing) keeps working exactly as it does for vanilla cards.
    /// </summary>
    public async Task WaitTravelAsync()
    {
        await Cmd.Wait(TravelSeconds);
    }

    /// <summary>Blocks for the burst's dissolve so the card play ends together with it.</summary>
    public async Task WaitDissolveAsync()
    {
        await Cmd.Wait(HuaXuWeiShiBurstVfx.LifetimeSeconds);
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
    /// Laser reached the target: cut the firing sound, play the hit sound and spawn the burst at
    /// the target's current center. Idempotent.
    /// </summary>
    public void Impact()
    {
        if (_impacted) return;
        _impacted = true;

        SeleeAudio.StopSfx(_firingSfx);
        _firingSfx = null;

        _beam?.Burst();
        _beam = null;

        var node = _target?.GetCreatureNode();
        var point = node != null ? node.VfxSpawnPosition : _impactPoint;
        this.AddChildSafely(HuaXuWeiShiBurstVfx.Create(point));

        SeleeAudio.PlayHuaXuWeiShiImpact();

        // The burst dissolves itself in 0.6s; outlive it, then disappear.
        var tween = CreateTween();
        tween.TweenInterval(HuaXuWeiShiBurstVfx.LifetimeSeconds + 0.4f);
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    /// <summary>
    /// Called from the card's <c>finally</c>: if the hit never landed (interrupted play), drop the
    /// beam and its sound so nothing is left behind. After an impact this is a no-op, because the
    /// burst still needs its 0.6s dissolve.
    /// </summary>
    public void Abort()
    {
        if (_impacted) return;
        _impacted = true;

        SeleeAudio.StopSfx(_firingSfx);
        _firingSfx = null;

        _beam?.Dissolve();
        _beam = null;

        // Give the beam its short dissolve, then take the director down.
        var tween = CreateTween();
        tween.TweenInterval(0.12f);
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }
}
