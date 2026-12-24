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
/// Director for 「暗潮」: one crimson ring orb is launched from the caster and ricochets between the
/// randomly chosen enemies, once per hit. Each bounce is a curved arc with a ribbon trail and
/// afterimages; on arrival the impact flash, the hit sound and the damage all land on the same
/// frame. The orb keeps bouncing from the previous target's centre until the card finishes.
///
/// The director lives on the combat room's VFX container, so an interrupted play (combat ends, the
/// room is replaced) takes the orb and its sound down with it. <see cref="Complete"/> and
/// <see cref="Abort"/> are the explicit paths used by the card's <c>finally</c> block.
/// </summary>
public partial class AnChaoPresentation : Node
{
    /// <summary>Time each launch / ricochet arc takes from the previous point to the target.</summary>
    public const float BounceSeconds = 0.12f;

    /// <summary>How long the orb keeps fading after the final hit.</summary>
    private const float DissolveSeconds = 0.28f;

    /// <summary>Safety net: never keep the node (and its audio) alive for longer than this.</summary>
    private const double MaxLifetimeSeconds = 20d;

    /// <summary>Fixed on-screen width of the orb texture (independent of enemy size).</summary>
    private const float OrbWidth = 196f;

    private const float SameTargetDistance = 40f;
    private const float MinArcOffset = 72f;
    private const float MaxArcOffset = 155f;

    private Creature? _target;
    private Vector2 _from;
    private Vector2 _to;
    private Vector2 _control;
    private float _flightElapsed;
    private bool _flying;
    private bool _hitLanded;
    private bool _finished;
    private int _bounceIndex;
    private int _activeBounceIndex;
    private double _life;

    private AnChaoOrbVfx? _orb;
    private AudioStreamPlayer? _whooshSfx;

    /// <summary>
    /// Starts the presentation at the caster's right hand. Returns null outside a live combat
    /// (test mode, solver simulation, missing room or caster node).
    /// </summary>
    public static AnChaoPresentation? Create(Creature caster)
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var casterNode = caster.GetCreatureNode();
        if (casterNode == null) return null;

        // Right-hand side, slightly above the middle of the caster's own model bounds.
        var bounds = casterNode.Hitbox;
        Vector2 origin = bounds.Size.X > 1f && bounds.Size.Y > 1f
            ? new Vector2(
                bounds.GlobalPosition.X + bounds.Size.X * 0.78f,
                bounds.GlobalPosition.Y + bounds.Size.Y * 0.46f)
            : casterNode.VfxSpawnPosition;

        var presentation = new AnChaoPresentation
        {
            _from = origin,
            _to = origin,
        };
        room.CombatVfxContainer.AddChildSafely(presentation);
        return presentation;
    }

    public override void _Ready()
    {
        // Aborted before the node entered the tree (deferred add + instant fast mode): never start.
        if (_finished)
        {
            this.QueueFreeSafely();
            return;
        }

        _orb = AnChaoOrbVfx.Create(_from, OrbWidth);
        AddChild(_orb);

        if (_flying)
        {
            _orb.BeginBounce(_from, _activeBounceIndex);
        }
    }

    /// <summary>
    /// Configures the next bounce to <paramref name="target"/>. Called once per hit from the
    /// attack's <c>WithHitVfxNode</c> callback, which is exactly where the random target is chosen.
    /// </summary>
    public void NextBounce(Creature target)
    {
        if (_finished) return;

        var targetNode = target.GetCreatureNode();
        if (targetNode == null) return;

        Vector2 from = _from;
        Vector2 to = targetNode.VfxSpawnPosition;
        Vector2 delta = to - from;
        float distance = delta.Length();
        int index = _bounceIndex;
        _bounceIndex++;

        // Alternate the arc side on every bounce. The first arc always bulges upward, which reads
        // as a ricochet instead of a straight shot; hitting the same target again loops out and back.
        int sign = index % 2 == 0 ? 1 : -1;
        Vector2 upPerp;
        float arc;
        if (distance < SameTargetDistance)
        {
            upPerp = new Vector2(0f, -1f);
            arc = 150f;
        }
        else
        {
            upPerp = new Vector2(delta.Y, -delta.X).Normalized();
            if (upPerp.Y > 0f)
            {
                upPerp = -upPerp;
            }
            arc = Mathf.Clamp(distance * 0.24f, MinArcOffset, MaxArcOffset);
        }

        _target = target;
        _to = to;
        _control = (from + to) * 0.5f + upPerp * arc * sign;
        _flightElapsed = 0f;
        _flying = true;
        _hitLanded = false;
        _activeBounceIndex = index;

        _orb?.BeginBounce(from, index);

        SeleeAudio.StopSfx(_whooshSfx);
        _whooshSfx = index == 0 ? SeleeAudio.PlayAnChaoLaunch() : SeleeAudio.PlayAnChaoBounce();
    }

    /// <summary>
    /// Blocks until the orb reaches the current target. Uses the game's own <c>Cmd.Wait</c> so the
    /// player's fast-mode setting (including the "instant" mode used for quick testing) keeps
    /// working exactly as it does for vanilla cards.
    /// </summary>
    public async Task WaitBounceAsync()
    {
        await Cmd.Wait(BounceSeconds);
    }

    public override void _Process(double delta)
    {
        _life += delta;
        if (_life > MaxLifetimeSeconds)
        {
            _finished = true;
            _flying = false;
            SeleeAudio.StopSfx(_whooshSfx);
            _whooshSfx = null;
            this.QueueFreeSafely();
            return;
        }

        if (!_flying || _finished || _orb == null) return;

        _flightElapsed += (float)delta;
        float t = Mathf.Clamp(_flightElapsed / BounceSeconds, 0f, 1f);
        // Slight acceleration into the target so the bounce lands with a snap.
        float eased = Mathf.Lerp(t, t * t, 0.32f);
        _orb.GlobalPosition = QuadraticBezier(_from, _control, _to, eased);
    }

    /// <summary>
    /// The orb reached the current target: snap it to the target's current centre, spawn the
    /// impact flash and play the hit sound on the damage frame. Idempotent per bounce.
    /// </summary>
    public void Impact()
    {
        if (_finished || !_flying || _hitLanded) return;
        _hitLanded = true;
        _flying = false;

        SeleeAudio.StopSfx(_whooshSfx);
        _whooshSfx = null;

        var targetNode = _target?.GetCreatureNode();
        Vector2 point = targetNode != null ? targetNode.VfxSpawnPosition : _to;
        _from = point;
        _to = point;
        _orb?.Arrive(point);

        var parent = GetParent();
        if (parent != null)
        {
            parent.AddChildSafely(AnChaoImpactVfx.Create(point));
        }

        SeleeAudio.PlayAnChaoHit();
    }

    /// <summary>
    /// Called from the card's <c>finally</c>: after the last hit landed, let the orb fade out.
    /// If the play was interrupted before a hit landed, abort instead so nothing is left behind.
    /// </summary>
    public void Complete()
    {
        if (!GodotObject.IsInstanceValid(this) || _finished) return;

        if (_hitLanded && !_flying)
        {
            _finished = true;
            _orb?.Dissolve(DissolveSeconds);
            FreeAfter(DissolveSeconds + 0.06f);
        }
        else
        {
            Abort();
        }
    }

    /// <summary>Interrupted before a hit landed: cut the whoosh and dissolve the orb quickly.</summary>
    public void Abort()
    {
        if (!GodotObject.IsInstanceValid(this) || _finished) return;
        _finished = true;
        _flying = false;

        SeleeAudio.StopSfx(_whooshSfx);
        _whooshSfx = null;

        _orb?.Dissolve(0.12f);
        FreeAfter(0.14f);
    }

    private void FreeAfter(float seconds)
    {
        if (!GodotObject.IsInstanceValid(this)) return;
        if (!IsInsideTree())
        {
            // Deferred add + instant mode can finish the whole card before the node enters the tree.
            this.QueueFreeSafely();
            return;
        }
        var tween = CreateTween();
        tween.TweenInterval(seconds);
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    private static Vector2 QuadraticBezier(Vector2 a, Vector2 b, Vector2 c, float t)
    {
        float u = 1f - t;
        return u * u * a + 2f * u * t * b + t * t * c;
    }
}
