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
/// Director for 「初醒新芽」: the blooming sound and <see cref="ChuXingXinYaVfx"/> start the moment
/// the card is played; for <see cref="BloomSeconds"/> a night-garden lotus opens at the caster's
/// feet while a blue-violet ribbon column with a golden core rises behind her. On the bloom frame
/// the blessing chime plays, the golden pulse and four boon motes burst from the flower, and the
/// card grants Quantum Superposition, Energy, Heal, Ring Energy and its own power. The whole run
/// lasts <see cref="TotalSeconds"/> (2.35s); a short tail lets the fading sound and particles end
/// before the director frees itself.
///
/// The director lives on the combat room's VFX container. An interrupted play (instant fast
/// mode, ended combat, replaced room) takes the lotus, back ribbon, motes and both sounds down
/// with it through <see cref="Abort"/>.
/// </summary>
public partial class ChuXingXinYaPresentation : Node2D
{
    /// <summary>How long the lotus takes to open before the boons are granted.</summary>
    public const float BloomSeconds = ChuXingXinYaVfx.BloomSeconds;

    /// <summary>Whole performance length in seconds.</summary>
    public const float TotalSeconds = ChuXingXinYaVfx.TotalSeconds;

    /// <summary>Extra time the director stays alive so the tail of the blessing chime can finish.</summary>
    private const float TailSeconds = 0.55f;

    /// <summary>Safety net: never keep the node (and its audio) alive for longer than this.</summary>
    private const double MaxLifetimeSeconds = 20d;

    private Vector2 _center;
    private Vector2 _feet;

    private ChuXingXinYaVfx? _vfx;
    private AudioStreamPlayer? _castSfx;
    private AudioStreamPlayer? _blessSfx;

    private readonly TaskCompletionSource _finished = new();
    private float _elapsed;
    private bool _impacted;
    private bool _completed;
    private bool _freed;

    public static ChuXingXinYaPresentation? Create(Creature caster)
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var casterNode = caster.GetCreatureNode();
        if (casterNode == null) return null;

        var center = casterNode.VfxSpawnPosition;
        float height = Mathf.Max(casterNode.Hitbox.Size.Y, 120f);

        var presentation = new ChuXingXinYaPresentation
        {
            _center = center,
            // Same feet anchor the other self-cast effects use; the lotus base sits a little above
            // it so the health bar below the feet stays readable.
            _feet = center + new Vector2(0f, height * 0.5f - 6f),
            // Played here, not in _Ready: the bloom belongs to the card play, whatever the fast mode.
            _castSfx = SeleeAudio.PlayChuXingXinYaCast(),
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

        _vfx = ChuXingXinYaVfx.Create(_center, _feet);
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

    /// <summary>Blocks until the lotus is fully open, using the game's own <c>Cmd.Wait</c>.</summary>
    public async Task WaitBloomAsync()
    {
        await Cmd.Wait(BloomSeconds);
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
    /// The lotus opens: the blessing chime, golden pulse ring, ray surge, burst sparkles and the
    /// four boon motes start on this frame, together with the card granting its boons. Idempotent.
    /// </summary>
    public void Impact()
    {
        if (_impacted || _freed) return;
        _impacted = true;

        _blessSfx = SeleeAudio.PlayChuXingXinYaBless();
        if (_vfx != null && GodotObject.IsInstanceValid(_vfx))
        {
            _vfx.Impact();
        }
    }

    /// <summary>
    /// Called from the card's <c>finally</c>: an interrupted play leaves no lotus, ribbon, mote or
    /// sound behind. After a completed run this is a no-op, because the last chime tail and light
    /// motes are still fading.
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

        SeleeAudio.StopSfx(_castSfx);
        _castSfx = null;
        SeleeAudio.StopSfx(_blessSfx);
        _blessSfx = null;

        // The VFX node (and its back-layer ribbon / halo, which it frees in _ExitTree) is a child
        // of this director and goes down with it.
        _vfx = null;

        this.QueueFreeSafely();
    }
}
