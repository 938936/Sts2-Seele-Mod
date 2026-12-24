using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;
using Selee.SeleeCode.Audio;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Director for 「暗影洪流」: the card art's crimson scythe ring spins up around the caster with a
/// shadow-vortex cast sound, then each of the card's two hits sends a torrent wave across the whole
/// enemy row. The first wave is crimson and sweeps left to right; the second is the violet variant
/// sweeping right to left. On each damage frame the wave punches, flashes, draws a shared cut streak
/// across all enemies and plays a slash + heavy impact layered hit. When the card is in 共鸣, the
/// caster's ring snaps inward and bursts with violet diamonds, a pulse ring, hearts and sparks while
/// the resonance chime plays; the card applies 简并动能 on that frame.
///
/// The director lives on the combat room's VFX container and owns the caster VFX and both waves, so
/// an interrupted play (instant fast mode, ended combat, replaced room) takes every layer and sound
/// down through <see cref="Abort"/>.
/// </summary>
public partial class AnYingHongLiuPresentation : Node2D
{
    /// <summary>Gather time before the first torrent wave is unleashed.</summary>
    public const float GatherSeconds = AnYingHongLiuVfx.GatherSeconds;

    /// <summary>Time a wave slides across the enemy row before its damage frame.</summary>
    public const float WaveSweepSeconds = AnYingHongLiuWaveVfx.SweepSeconds;

    /// <summary>Time from the ring snapping inward to 简并动能 being applied.</summary>
    public const float ResonanceSeconds = 0.34f;

    /// <summary>Whole run length without 共鸣 (from card play to the end of the fade).</summary>
    public const float NoResonanceTotalSeconds = AnYingHongLiuVfx.NoResonanceTotalSeconds;

    /// <summary>Whole run length with 共鸣 (from card play to the end of the fade).</summary>
    public const float ResonanceTotalSeconds = AnYingHongLiuVfx.ResonanceTotalSeconds;

    /// <summary>Extra time the director stays alive so the resonance chime tail can finish.</summary>
    private const float TailSeconds = 0.36f;

    /// <summary>Safety net: never keep the node (and its audio) alive for longer than this.</summary>
    private const double MaxLifetimeSeconds = 20d;

    private Creature? _caster;
    private readonly List<Creature> _targets = [];
    private Vector2 _casterPoint;

    private AnYingHongLiuVfx? _vfx;
    private AnYingHongLiuWaveVfx? _activeWave;
    private AudioStreamPlayer? _castSfx;
    private AudioStreamPlayer? _resonanceSfx;

    private readonly TaskCompletionSource _finished = new();
    private float _elapsed;
    private int _waveCount;
    private bool _waveArmed;
    private bool _resonanceStarted;
    private bool _completed;
    private bool _freed;

    public static AnYingHongLiuPresentation? Create(Creature caster, ICombatState combatState)
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var casterNode = caster.GetCreatureNode();
        if (casterNode == null) return null;

        var presentation = new AnYingHongLiuPresentation
        {
            _caster = caster,
            _casterPoint = casterNode.VfxSpawnPosition,
        };

        foreach (var enemy in combatState.HittableEnemies)
        {
            if (enemy.GetCreatureNode() != null)
            {
                presentation._targets.Add(enemy);
            }
        }
        if (presentation._targets.Count == 0) return null;

        // Started here, not in _Ready: the vortex belongs to the card play, whatever the fast mode.
        presentation._castSfx = SeleeAudio.PlayAnYingHongLiuCast();
        room.CombatVfxContainer.AddChildSafely(presentation);
        return presentation;
    }

    public override void _Ready()
    {
        // Settled or aborted before the node entered the tree (deferred add + instant fast mode).
        if (_freed)
        {
            this.QueueFreeSafely();
            return;
        }

        _vfx = AnYingHongLiuVfx.Create(CasterPoint());
        this.AddChildSafely(_vfx);
        if (_resonanceStarted)
        {
            _vfx.StartResonance();
        }
    }

    public override void _ExitTree()
    {
        // The room went away mid-run: never leave the card waiting.
        _finished.TrySetResult();
    }

    public override void _Process(double delta)
    {
        if (_freed) return;

        _elapsed += (float)delta;
        float end = _resonanceStarted ? ResonanceTotalSeconds : NoResonanceTotalSeconds;

        if (!_completed && _elapsed >= end)
        {
            _completed = true;
            _finished.TrySetResult();
        }

        if (_elapsed >= end + TailSeconds || _elapsed > MaxLifetimeSeconds)
        {
            Finish();
        }
    }

    private Vector2 CasterPoint()
    {
        var node = _caster?.GetCreatureNode();
        return node != null ? node.VfxSpawnPosition : _casterPoint;
    }

    /// <summary>Middle of the enemy row plus its horizontal span, recomputed for each wave.</summary>
    private bool TryMeasureGroup(out Vector2 center, out float spanX)
    {
        float minX = float.MaxValue;
        float maxX = float.MinValue;
        float sumY = 0f;
        int count = 0;

        foreach (var target in _targets)
        {
            var node = target.GetCreatureNode();
            if (node == null) continue;

            var point = node.VfxSpawnPosition;
            minX = Mathf.Min(minX, point.X);
            maxX = Mathf.Max(maxX, point.X);
            sumY += point.Y;
            count++;
        }

        if (count == 0)
        {
            center = default;
            spanX = 0f;
            return false;
        }

        center = new Vector2((minX + maxX) * 0.5f, sumY / count);
        spanX = maxX - minX;
        return true;
    }

    /// <summary>Blocks until the ring has finished gathering. Uses <c>Cmd.Wait</c> for fast mode.</summary>
    public async Task WaitGatherAsync()
    {
        await Cmd.Wait(GatherSeconds);
    }

    /// <summary>
    /// Configures the next torrent wave. Called once per hit from <c>WithHitVfxNode</c>; the
    /// callback fires for every enemy of the row, so only the first call of a hit starts a wave.
    /// </summary>
    public void BeginWave(Creature target)
    {
        if (_freed || _completed || _waveArmed || _waveCount >= 2) return;
        _waveArmed = true;

        int index = _waveCount;
        if (!IsInsideTree()) return;

        if (!TryMeasureGroup(out var center, out float spanX)) return;

        // Wide enough to cover the whole enemy row; the wave itself keeps a fixed texture scale
        // relative to this width and never reads a creature's hitbox.
        float width = Mathf.Max(1100f, spanX + 760f);
        _activeWave = AnYingHongLiuWaveVfx.Create(center, width, rightward: index == 0, violet: index >= 1);
        this.AddChildSafely(_activeWave);
    }

    /// <summary>Blocks until the current wave reaches the enemy row. Uses <c>Cmd.Wait</c>.</summary>
    public async Task WaitWaveAsync()
    {
        await Cmd.Wait(WaveSweepSeconds);
    }

    /// <summary>
    /// The current wave lands: trigger its punch / flash / cut streak / sparks, pulse the caster's
    /// ring and play the layered hit sound on the damage frame. Idempotent per wave.
    /// </summary>
    public void Impact()
    {
        if (_freed || _completed || !_waveArmed) return;
        _waveArmed = false;

        int index = _waveCount;
        _waveCount++;

        // Instant fast mode settled the card before the node entered the tree: skip the show.
        if (!IsInsideTree()) return;

        if (_activeWave != null && GodotObject.IsInstanceValid(_activeWave))
        {
            _activeWave.Impact();
        }
        _activeWave = null;

        if (_vfx != null && GodotObject.IsInstanceValid(_vfx))
        {
            _vfx.NotifyImpact(index);
        }

        SeleeAudio.PlayAnYingHongLiuSlash(index);
    }

    /// <summary>
    /// 共鸣 is active: snap and burst the ring, flash, quantum diamonds, hearts and sparks around
    /// the caster, and play the resonance chime. Only called after both waves have landed.
    /// </summary>
    public void StartResonance()
    {
        if (_freed || _completed || _resonanceStarted) return;
        _resonanceStarted = true;

        _resonanceSfx = SeleeAudio.PlayAnYingHongLiuResonance();
        if (IsInsideTree() && _vfx != null && GodotObject.IsInstanceValid(_vfx))
        {
            _vfx.StartResonance();
        }
    }

    /// <summary>Blocks until the resonance burst peaks; the card applies 简并动能 right after.</summary>
    public async Task WaitResonanceAsync()
    {
        await Cmd.Wait(ResonanceSeconds);
    }

    /// <summary>
    /// Blocks until the whole run is over. The director's own clock ends the wait; <c>Cmd.Wait</c>
    /// is the fallback for instant fast mode, an ended combat or a room that was already freed.
    /// </summary>
    public async Task WaitFinishAsync()
    {
        float end = _resonanceStarted ? ResonanceTotalSeconds : NoResonanceTotalSeconds;
        float remaining = end - _elapsed;
        if (remaining <= 0f) return;

        await Task.WhenAny(_finished.Task, Cmd.Wait(remaining + 0.08f));
    }

    /// <summary>
    /// Called from the card's <c>finally</c>: an interrupted play leaves no ring, wave, heart or
    /// sound behind. After a completed run this is a no-op, because the tail is still fading.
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
        SeleeAudio.StopSfx(_resonanceSfx);
        _resonanceSfx = null;

        // The caster VFX and both waves are children of this director and go down with it; the
        // caster VFX frees its back glow in _ExitTree.
        _vfx = null;
        _activeWave = null;

        this.QueueFreeSafely();
    }
}
