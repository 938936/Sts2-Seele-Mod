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
/// Director for 「白花领域」: the flower-field bloom sound and <see cref="BaiHuaLingYuVfx"/> start
/// the moment the card is played; for <see cref="BloomSeconds"/> white flowers spread around the
/// caster inside a cyan domain ring while a violet-cyan quantum orb rises from her hand and fans
/// out blue-white rays. On the bloom frame the blessing chime plays, the orb flashes, the domain
/// and golden energy rings burst outward, energy motes rise from the flowers, and the card applies
/// 白花领域. The whole run lasts <see cref="TotalSeconds"/> (2.30s); a short tail lets the fading
/// chime and petals end before the director frees itself.
///
/// The director lives on the combat room's VFX container. An interrupted play (instant fast mode,
/// ended combat, replaced room) takes the flowers, orb, rays, motes and both sounds down with it
/// through <see cref="Abort"/>.
/// </summary>
public partial class BaiHuaLingYuPresentation : Node2D
{
    /// <summary>How long the flower field blooms before 白花领域 is applied.</summary>
    public const float BloomSeconds = BaiHuaLingYuVfx.BloomSeconds;

    /// <summary>Whole performance length in seconds.</summary>
    public const float TotalSeconds = BaiHuaLingYuVfx.TotalSeconds;

    /// <summary>Extra time the director stays alive so the tail of the blessing chime can finish.</summary>
    private const float TailSeconds = 0.38f;

    /// <summary>Safety net: never keep the node (and its audio) alive for longer than this.</summary>
    private const double MaxLifetimeSeconds = 20d;

    private Vector2 _center;
    private Vector2 _feet;

    private BaiHuaLingYuVfx? _vfx;
    private AudioStreamPlayer? _castSfx;
    private AudioStreamPlayer? _blessSfx;

    private readonly TaskCompletionSource _finished = new();
    private float _elapsed;
    private bool _impacted;
    private bool _completed;
    private bool _freed;

    public static BaiHuaLingYuPresentation? Create(Creature caster)
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var casterNode = caster.GetCreatureNode();
        if (casterNode == null) return null;

        var center = casterNode.VfxSpawnPosition;
        float height = Mathf.Max(casterNode.Hitbox.Size.Y, 120f);

        var presentation = new BaiHuaLingYuPresentation
        {
            _center = center,
            // Same feet anchor the other self-cast effects use; the flower bases sit a little above
            // it so the health bar below the feet stays readable.
            _feet = center + new Vector2(0f, height * 0.5f - 6f),
            // Played here, not in _Ready: the bloom belongs to the card play, whatever the fast mode.
            _castSfx = SeleeAudio.PlayBaiHuaLingYuCast(),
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

        _vfx = BaiHuaLingYuVfx.Create(_center, _feet);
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

    /// <summary>Blocks until the flower field is fully bloomed, using the game's own <c>Cmd.Wait</c>.</summary>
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
    /// The field is in full bloom: the blessing chime, orb flash, ray surge, domain and golden
    /// energy rings, burst sparkles and rising energy motes start on this frame, together with
    /// the card applying 白花领域. Idempotent.
    /// </summary>
    public void Impact()
    {
        if (_impacted || _freed) return;
        _impacted = true;

        _blessSfx = SeleeAudio.PlayBaiHuaLingYuBless();
        if (_vfx != null && GodotObject.IsInstanceValid(_vfx))
        {
            _vfx.Impact();
        }
    }

    /// <summary>
    /// Called from the card's <c>finally</c>: an interrupted play leaves no flower, orb, ray, mote
    /// or sound behind. After a completed run this is a no-op, because the last chime tail and
    /// drifting petals are still fading.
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

        // The VFX node (and its back-layer halo, flowers and rays, which it frees in _ExitTree) is
        // a child of this director and goes down with it.
        _vfx = null;

        this.QueueFreeSafely();
    }
}
