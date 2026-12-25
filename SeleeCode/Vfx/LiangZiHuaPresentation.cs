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
/// Director for 「量子化」: the SFX and <see cref="LiangZiHuaVfx"/> start the moment the card is
/// played, the caster's ribbons and qubit lattice build for <see cref="ImpactSeconds"/>, then the
/// crystalline hex shield snaps shut on the same frame the card gains Block and Quantum
/// Superposition. The whole performance lasts <see cref="TotalSeconds"/> (0.78s); a short tail lets
/// the last particles fade before the node frees itself.
///
/// The director lives on the combat room's VFX container, so an interrupted play (combat ends, the
/// room is replaced, instant mode aborts) takes the ribbons, lattice and sound with it.
/// </summary>
public partial class LiangZiHuaPresentation : Node2D
{
    /// <summary>How long the ribbons, qubit ring and superposed hexes build before the shield snaps.</summary>
    public const float ImpactSeconds = LiangZiHuaVfx.ImpactSeconds;

    /// <summary>Whole performance length in seconds.</summary>
    public const float TotalSeconds = LiangZiHuaVfx.TotalSeconds;

    /// <summary>Extra time the director stays alive so the last particles fade naturally.</summary>
    private const float TailSeconds = 0.108f;

    /// <summary>Safety net: never keep the node (and its audio) alive for longer than this.</summary>
    private const double MaxLifetimeSeconds = 20d;

    private Vector2 _center;
    private Vector2 _feet;

    private LiangZiHuaVfx? _vfx;
    private AudioStreamPlayer? _sfx;

    private readonly TaskCompletionSource _finished = new();
    private float _elapsed;
    private bool _impacted;
    private bool _completed;
    private bool _freed;

    public static LiangZiHuaPresentation? Create(Creature caster)
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var casterNode = caster.GetCreatureNode();
        if (casterNode == null) return null;

        var center = casterNode.VfxSpawnPosition;
        float height = Mathf.Max(casterNode.Hitbox.Size.Y, 120f);

        var presentation = new LiangZiHuaPresentation
        {
            _center = center,
            // Same feet anchor the other self-cast effects use: centre + half the model height.
            _feet = center + new Vector2(0f, height * 0.5f - 6f),
            // Played here, not in _Ready: the sound belongs to the card play, whatever the fast mode.
            _sfx = SeleeAudio.PlayLiangZiHua(),
        };
        room.CombatVfxContainer.AddChildSafely(presentation);
        return presentation;
    }

    public override void _Ready()
    {
        // Settled (or aborted) before the node entered the tree: never start the show.
        if (_freed)
        {
            this.QueueFreeSafely();
            return;
        }

        GlobalPosition = _center;

        _vfx = LiangZiHuaVfx.Create(_center, _feet);
        this.AddChildSafely(_vfx);
        if (_impacted)
        {
            // Instant fast mode settled the card before _Ready ran: skip straight to the end state.
            _vfx.Impact();
        }
    }

    public override void _Process(double delta)
    {
        if (_freed) return;

        _elapsed += (float)delta;

        if (!_completed && _elapsed >= TotalSeconds)
        {
            _completed = true;
            _finished.TrySetResult();
        }

        if (_elapsed >= TotalSeconds + TailSeconds || _elapsed > MaxLifetimeSeconds)
        {
            Finish();
        }
    }

    public override void _ExitTree()
    {
        // The room went away mid-run: never leave the card waiting.
        _finished.TrySetResult();
    }

    /// <summary>Blocks until the lattice snaps shut, using the game's own <c>Cmd.Wait</c>.</summary>
    public async Task WaitBuildAsync()
    {
        await Cmd.Wait(ImpactSeconds);
    }

    /// <summary>
    /// Blocks until the whole run is over. The director's own clock ends the wait; <c>Cmd.Wait</c>
    /// is the fallback for instant fast mode (including the solver's instant deployment), an
    /// ending combat or a room that was already freed.
    /// </summary>
    public async Task WaitFinishAsync()
    {
        float remaining = TotalSeconds - _elapsed;
        if (remaining <= 0f) return;

        await Task.WhenAny(_finished.Task, Cmd.Wait(remaining + 0.08f));
    }

    /// <summary>
    /// The quantized state locks in: hex shield, shock ring, orbit rings and the qubit burst all
    /// start on this frame, together with the card's Block and Quantum Superposition. Idempotent.
    /// </summary>
    public void Impact()
    {
        if (_impacted || _freed) return;
        _impacted = true;
        _vfx?.Impact();
    }

    /// <summary>
    /// Called from the card's <c>finally</c>: an interrupted play leaves no ribbon, lattice or
    /// sound behind. After a completed run this is a no-op, because the last particles are fading.
    /// </summary>
    public void Abort()
    {
        if (!GodotObject.IsInstanceValid(this) || _freed) return;
        if (_completed) return;

        _completed = true;
        _finished.TrySetResult();
        Finish();
    }

    private void Finish()
    {
        if (_freed) return;
        _freed = true;
        SetProcess(false);
        _finished.TrySetResult();

        if (_sfx != null)
        {
            SeleeAudio.StopSfx(_sfx);
            _sfx = null;
        }

        this.QueueFreeSafely();
    }
}
