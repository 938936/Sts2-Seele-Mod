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
/// Director for 「永恒=一瞬」: the moment the card is played, time starts to freeze — a giant
/// white-blue supernova grows above the caster inside a spinning astrolabe clock while a rising
/// swell and accelerating clock ticks play. After <see cref="WindupSeconds"/> the clock hand snaps
/// to twelve and a razor-thin starlight line flashes straight through the target; the damage lands
/// together with a huge starlight burst, shattered clock arcs/crystal shards and the impact sound.
/// Then two short feedback beats follow the card's powers: the inward glints of Quantum
/// Superposition on the caster, and the contracting indigo seal of Quantum Collapse on the target.
/// A short tail lets the frozen shards fade before the director frees itself.
///
/// The director lives on the combat room's VFX container; its sky is a separate node on the back
/// VFX container so the caster is never washed out. <see cref="Abort"/> is the explicit path used
/// by the card's <c>finally</c> block, and the room itself owns everything if combat ends.
/// </summary>
public partial class YongHengYiShunPresentation : Node
{
    /// <summary>Delay between playing the card and the starlight cut hitting the target.</summary>
    public const float WindupSeconds = 0.52f;

    /// <summary>Time from starting the superposition feedback to the power being applied.</summary>
    public const float BlessLeadSeconds = 0.20f;

    /// <summary>Time from starting the collapse seal to the debuff being applied.</summary>
    public const float CollapseLeadSeconds = YongHengYiShunCollapseVfx.SealSeconds;

    /// <summary>How long the frozen shards and seals fade after the last power is applied.</summary>
    public const float TailSeconds = 0.42f;

    /// <summary>Extra time the director stays alive after the tail for the last particles.</summary>
    private const double FinishTailSeconds = 0.10d;

    /// <summary>Safety net: never keep the node (and its audio) alive for longer than this.</summary>
    private const double MaxLifetimeSeconds = 20d;

    private Creature _caster = null!;
    private Creature _target = null!;
    private Vector2 _casterPoint;
    private Vector2 _targetPoint;

    private YongHengYiShunSkyVfx? _sky;
    private AudioStreamPlayer? _castSfx;
    private AudioStreamPlayer? _blessSfx;
    private AudioStreamPlayer? _collapseSfx;

    private bool _impacted;
    private bool _blessingStarted;
    private bool _collapseStarted;
    private bool _finished;
    private double _life;
    private double _blessEndsAt;
    private double _collapseEndsAt;
    private double _tailEndsAt;
    private double _finishAt;

    private readonly TaskCompletionSource _blessDone = new();
    private readonly TaskCompletionSource _collapseDone = new();
    private readonly TaskCompletionSource _tailDone = new();

    public static YongHengYiShunPresentation? Create(Creature caster, Creature target)
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var casterNode = caster.GetCreatureNode();
        var targetNode = target.GetCreatureNode();
        if (casterNode == null || targetNode == null) return null;

        var presentation = new YongHengYiShunPresentation
        {
            _caster = caster,
            _target = target,
            _casterPoint = casterNode.VfxSpawnPosition,
            _targetPoint = targetNode.VfxSpawnPosition,
        };

        // Start the cast sound with the card play, before the deferred _Ready can run.
        presentation._castSfx = SeleeAudio.PlayYongHengCast();

        room.CombatVfxContainer.AddChildSafely(presentation);
        return presentation;
    }

    public override void _Ready()
    {
        // Aborted / settled before the node entered the tree (deferred add + instant fast mode).
        if (_finished)
        {
            this.QueueFreeSafely();
            return;
        }

        var room = NCombatRoom.Instance;
        if (room == null) return;

        var sky = YongHengYiShunSkyVfx.Create(CasterPoint());
        room.BackCombatVfxContainer.AddChildSafely(sky);
        _sky = sky;
    }

    public override void _ExitTree()
    {
        // The room went away mid-run: never leave the card waiting, and take the sky with us.
        _blessDone.TrySetResult();
        _collapseDone.TrySetResult();
        _tailDone.TrySetResult();
        FreeSky(animate: false);
    }

    private Vector2 CasterPoint()
    {
        var node = _caster.GetCreatureNode();
        return node != null ? node.VfxSpawnPosition : _casterPoint;
    }

    private Vector2 TargetPoint()
    {
        var node = _target.GetCreatureNode();
        return node != null ? node.VfxSpawnPosition : _targetPoint;
    }

    /// <summary>
    /// Blocks until the starlight cut lands. Uses the game's own <c>Cmd.Wait</c> so the player's
    /// fast-mode setting (including the solver's instant deployment) keeps working.
    /// </summary>
    public async Task WaitWindupAsync()
    {
        await Cmd.Wait(WindupSeconds);
    }

    /// <summary>Blocks until the superposition feedback peaks; the card applies the power right after.</summary>
    public async Task WaitBlessingAsync()
    {
        await WaitUntilAsync(_blessEndsAt, _blessDone.Task);
    }

    /// <summary>Blocks until the collapse seal snaps shut; the card applies the debuff right after.</summary>
    public async Task WaitCollapseAsync()
    {
        await WaitUntilAsync(_collapseEndsAt, _collapseDone.Task);
    }

    /// <summary>Blocks for the fading tail so the play ends together with the frozen shards.</summary>
    public async Task WaitTailAsync()
    {
        await WaitUntilAsync(_tailEndsAt, _tailDone.Task);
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

        if (_blessEndsAt > 0d && _life >= _blessEndsAt)
        {
            _blessDone.TrySetResult();
        }

        if (_collapseEndsAt > 0d && _life >= _collapseEndsAt)
        {
            _collapseDone.TrySetResult();
        }

        if (_tailEndsAt > 0d && _life >= _tailEndsAt)
        {
            _tailDone.TrySetResult();
        }

        if (_life > MaxLifetimeSeconds || (_finishAt > 0d && _life >= _finishAt))
        {
            Finish();
        }
    }

    /// <summary>
    /// The freeze-frame cut: stop the cast swell, freeze and burst the sky clock, flash the
    /// supernova and the instant starlight line through the target, shatter the frozen clock, and
    /// play the crystalline impact sound. Runs on the damage frame. Idempotent.
    /// </summary>
    public void Impact()
    {
        if (_impacted || _finished) return;
        _impacted = true;

        SeleeAudio.StopSfx(_castSfx);
        _castSfx = null;

        // Instant fast mode settled the card before the node entered the tree: skip the show.
        if (!IsInsideTree())
        {
            Finish();
            return;
        }

        Vector2 casterPoint = CasterPoint();
        Vector2 targetPoint = TargetPoint();
        Vector2 starPoint = casterPoint + new Vector2(0f, YongHengYiShunSkyVfx.StarOffsetY);

        if (_sky != null && GodotObject.IsInstanceValid(_sky))
        {
            _sky.Burst();
        }

        this.AddChildSafely(YongHengYiShunInstantVfx.Create(starPoint, targetPoint));
        SeleeAudio.PlayYongHengImpact();
    }

    /// <summary>
    /// 量子叠加 is about to be gained: glints spiral into the caster and the blessing chimes play.
    /// Only runs after a live impact. Idempotent.
    /// </summary>
    public void StartBlessing()
    {
        if (_finished || !_impacted || _blessingStarted) return;
        _blessingStarted = true;

        if (!IsInsideTree())
        {
            _blessEndsAt = 0d;
            return;
        }

        this.AddChildSafely(YongHengYiShunBlessVfx.Create(CasterPoint()));
        _blessSfx = SeleeAudio.PlayYongHengBless();
        _blessEndsAt = _life + BlessLeadSeconds;
    }

    /// <summary>
    /// 量子坍缩 is about to be applied: the indigo rings and streaks collapse onto the target and
    /// the seal sound plays. Also schedules the fading tail. Only runs after a live impact.
    /// Idempotent.
    /// </summary>
    public void StartCollapse()
    {
        if (_finished || !_impacted || _collapseStarted) return;
        _collapseStarted = true;

        if (!IsInsideTree())
        {
            _collapseEndsAt = 0d;
            _tailEndsAt = 0d;
            _tailDone.TrySetResult();
            return;
        }

        this.AddChildSafely(YongHengYiShunCollapseVfx.Create(TargetPoint()));
        _collapseSfx = SeleeAudio.PlayYongHengCollapse();
        _collapseEndsAt = _life + CollapseLeadSeconds;
        _tailEndsAt = _collapseEndsAt + TailSeconds;
        _finishAt = _tailEndsAt + FinishTailSeconds;
    }

    /// <summary>
    /// Called from the card's <c>finally</c>: an interrupted play cuts every sound and drops the
    /// sky, the instant burst and the feedback nodes so nothing lingers. After the tail has
    /// completed this is a no-op, because the director is already finishing on its own clock.
    /// </summary>
    public void Abort()
    {
        if (!GodotObject.IsInstanceValid(this) || _finished) return;
        if (_tailDone.Task.IsCompleted) return;
        Finish();
    }

    private void Finish()
    {
        if (_finished) return;
        _finished = true;
        SetProcess(false);

        _blessDone.TrySetResult();
        _collapseDone.TrySetResult();
        _tailDone.TrySetResult();

        SeleeAudio.StopSfx(_castSfx);
        _castSfx = null;
        SeleeAudio.StopSfx(_blessSfx);
        _blessSfx = null;
        SeleeAudio.StopSfx(_collapseSfx);
        _collapseSfx = null;

        FreeSky(animate: false);
        this.QueueFreeSafely();
    }

    private void FreeSky(bool animate)
    {
        if (_sky != null && GodotObject.IsInstanceValid(_sky))
        {
            if (animate)
            {
                _sky.Dissolve();
            }
            else
            {
                _sky.QueueFreeSafely();
            }
        }
        _sky = null;
    }
}
