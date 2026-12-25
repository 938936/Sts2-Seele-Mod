using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;
using Selee.SeleeCode.Audio;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Autonomous 1.5s director for 「海涌生息」. The card's gameplay effect resolves immediately when
/// it is played; this node only owns the performance. The rising-tide sound plays at t=0; at
/// <see cref="BloomSeconds"/> (0.58s) the star-ring chimes and bursts while the tide-light comets
/// carry the drawn cards back into the caster's hand (draw sound + <see cref="HaiYongShengXiVfx.StartDraw"/>).
/// The visuals fade out by <see cref="TotalSeconds"/> (1.5s); the director then stays alive for
/// <see cref="TailSeconds"/> more so the chime tail can ring out before freeing itself.
///
/// The director lives on the combat room's VFX container. An interrupted room (or combat ending
/// mid-show) frees it together with its back-layer wave / ground ripples and stops its sounds in
/// <see cref="_ExitTree"/>; the card itself skips creating the director in test / instant fast
/// mode so no performance lingers during the solver's instant deployment.
/// </summary>
public partial class HaiYongShengXiPresentation : Node2D
{
    /// <summary>When the star-ring bursts and the tide-light comets launch (middle of the 1.5s show).</summary>
    public const float BloomSeconds = HaiYongShengXiVfx.BloomSeconds;

    /// <summary>Whole visual performance length in seconds.</summary>
    public const float TotalSeconds = HaiYongShengXiVfx.TotalSeconds;

    /// <summary>Extra silent time the director stays alive so the chime tail can finish.</summary>
    private const float TailSeconds = 0.66f;

    /// <summary>Safety net: never keep the node (and its audio) alive for longer than this.</summary>
    private const double MaxLifetimeSeconds = 20d;

    private Vector2 _center;
    private Vector2 _feet;
    private int _drawCount;

    private HaiYongShengXiVfx? _vfx;
    private AudioStreamPlayer? _castSfx;
    private AudioStreamPlayer? _impactSfx;
    private AudioStreamPlayer? _drawSfx;

    private float _elapsed;
    private bool _triggered;
    private bool _freed;

    /// <summary>
    /// Starts the 1.5s performance for a local card play. <paramref name="drawCount"/> is the number
    /// of cards the card just drew (2, or 3 when upgraded): that many tide-light comets fly back
    /// from the star-ring. Returns null in test mode, outside combat, or when the caster has no
    /// creature node. The card only calls this in normal / fast play (not instant fast mode).
    /// </summary>
    public static HaiYongShengXiPresentation? Create(Creature caster, int drawCount)
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var casterNode = caster.GetCreatureNode();
        if (casterNode == null) return null;

        var center = casterNode.VfxSpawnPosition;
        float height = Mathf.Max(casterNode.Hitbox.Size.Y, 120f);

        var presentation = new HaiYongShengXiPresentation
        {
            _center = center,
            // Same feet anchor the other self-cast effects use; the tide pool sits a little above
            // the feet so the health bar below them stays readable.
            _feet = center + new Vector2(0f, height * 0.5f - 6f),
            _drawCount = Mathf.Clamp(drawCount, 0, 3),
            // Played here, not in _Ready: the tide belongs to the card play, whatever the fast mode.
            _castSfx = SeleeAudio.PlayHaiYongShengXiCast(),
        };
        room.CombatVfxContainer.AddChildSafely(presentation);
        return presentation;
    }

    public override void _Ready()
    {
        // Freed before the node entered the tree: never start the show.
        if (_freed)
        {
            this.QueueFreeSafely();
            return;
        }

        GlobalPosition = _center;

        _vfx = HaiYongShengXiVfx.Create(_center, _feet);
        this.AddChildSafely(_vfx);
    }

    public override void _Process(double delta)
    {
        if (_freed) return;

        _elapsed += (float)delta;

        if (!_triggered && _elapsed >= BloomSeconds)
        {
            _triggered = true;
            TriggerBloom();
        }

        if (_elapsed >= TotalSeconds + TailSeconds || _elapsed > MaxLifetimeSeconds)
        {
            Finish();
        }
    }

    /// <summary>
    /// The star-ring is charged: impact chime + flash / pulse rings / ray surge / splash / star
    /// motes on the VFX, and the draw chime + tide-light comets for the cards that were already drawn.
    /// </summary>
    private void TriggerBloom()
    {
        if (_freed) return;

        _impactSfx = SeleeAudio.PlayHaiYongShengXiImpact();
        if (_drawCount > 0)
        {
            _drawSfx = SeleeAudio.PlayHaiYongShengXiDraw();
        }

        if (_vfx == null || !GodotObject.IsInstanceValid(_vfx)) return;

        _vfx.Impact();
        if (_drawCount > 0)
        {
            _vfx.StartDraw(_drawCount);
        }
    }

    public override void _ExitTree()
    {
        // The room went away mid-run: stop the sounds and drop references; the VFX node (and its
        // back-layer wave / ripples) is freed with us by the scene tree.
        if (_freed) return;
        _freed = true;
        StopAllSfx();
        _vfx = null;
    }

    private void Finish()
    {
        if (_freed) return;
        _freed = true;
        SetProcess(false);
        StopAllSfx();
        _vfx = null;
        this.QueueFreeSafely();
    }

    private void StopAllSfx()
    {
        SeleeAudio.StopSfx(_castSfx);
        _castSfx = null;
        SeleeAudio.StopSfx(_impactSfx);
        _impactSfx = null;
        SeleeAudio.StopSfx(_drawSfx);
        _drawSfx = null;
    }
}
