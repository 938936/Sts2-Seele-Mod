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
/// Director for 「羽落映花」: cyan feathers swirl up around the caster, then a single fast beam of
/// light (with a feather as its plunging head) falls from above onto the middle of the enemy row in
/// <see cref="FallSeconds"/>. On the damage frame the beam is replaced by ONE shared pale-blue
/// splash burst wide enough to blanket the whole row (never one burst per enemy), and the bloom
/// chime plays. When the card also grants 简并动能, a vertical cyan pillar rises behind the caster
/// with ground rings and small ground flowers, peaking at <see cref="BlessSeconds"/> when the
/// power is applied.
///
/// The director lives on the combat room's VFX container, so an interrupted play (combat ends, the
/// room is replaced) takes the beam, the burst and the sound down with it.
/// <see cref="Abort"/> is the explicit path used by the card's <c>finally</c> block.
/// </summary>
public partial class YuLuoYingHuaPresentation : Node
{
    /// <summary>Delay between the card being played and the sky beam landing on the enemies.</summary>
    public const float FallSeconds = 0.36f;

    /// <summary>How long the burst keeps playing after the hit when no blessing follows.</summary>
    public const float AftermathSeconds = 0.40f;

    /// <summary>Delay between the hit and the blessing pillar peaking (when 简并动能 is gained).</summary>
    public const float BlessSeconds = 0.42f;

    /// <summary>Short tail waited after the power is applied so the pillar is seen finishing.</summary>
    public const float BlessTailSeconds = 0.28f;

    /// <summary>How long the director keeps fading after the card's waits are over.</summary>
    private const double FinishTailSeconds = 0.38d;

    /// <summary>Safety net: never keep the node (and its audio) alive for longer than this.</summary>
    private const double MaxLifetimeSeconds = 20d;

    private Vector2 _casterPoint;
    private readonly List<Creature> _targets = new();

    private YuLuoYingHuaCastVfx? _castVfx;
    private YuLuoYingHuaBeamVfx? _beam;
    private AudioStreamPlayer? _castSfx;
    private AudioStreamPlayer? _blessSfx;

    private bool _impacted;
    private bool _blessing;
    private bool _finished;
    private double _life;
    private double _aftermathEndsAt;
    private double _blessEndsAt;
    private double _blessTailEndsAt;
    private double _finishAt;

    private readonly TaskCompletionSource _aftermathDone = new();
    private readonly TaskCompletionSource _blessDone = new();
    private readonly TaskCompletionSource _blessTailDone = new();

    public static YuLuoYingHuaPresentation? Create(Creature caster, ICombatState combatState)
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var casterNode = caster.GetCreatureNode();
        if (casterNode == null) return null;

        var presentation = new YuLuoYingHuaPresentation
        {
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

        _castVfx = YuLuoYingHuaCastVfx.Create(_casterPoint, FallSeconds);
        AddChild(_castVfx);

        // One single beam aimed at the middle of the enemy row; the impact bursts sideways wide
        // enough to cover every enemy.
        if (TryMeasureGroup(out var center, out _))
        {
            _beam = YuLuoYingHuaBeamVfx.Create(center, FallSeconds);
            this.AddChildSafely(_beam);
        }

        _castSfx = SeleeAudio.PlayYuLuoCast();
    }

    public override void _ExitTree()
    {
        // The room went away mid-run: never leave the card waiting.
        _aftermathDone.TrySetResult();
        _blessDone.TrySetResult();
        _blessTailDone.TrySetResult();
    }

    /// <summary>
    /// Middle of the enemy row plus its horizontal span, recomputed at impact so the burst still
    /// covers the group even if something moved during the fall.
    /// </summary>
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

    /// <summary>
    /// Blocks until the sky beam lands. Uses the game's own <c>Cmd.Wait</c> so the player's
    /// fast-mode setting (including the "instant" mode used for quick testing) keeps working
    /// exactly as it does for vanilla cards.
    /// </summary>
    public async Task WaitFallAsync()
    {
        await Cmd.Wait(FallSeconds);
    }

    /// <summary>Blocks until the burst aftermath is over (no blessing follows).</summary>
    public async Task WaitAftermathAsync()
    {
        await WaitUntilAsync(_aftermathEndsAt, _aftermathDone.Task);
    }

    /// <summary>Blocks until the blessing pillar peaks; the card applies 简并动能 right after.</summary>
    public async Task WaitBlessingAsync()
    {
        await WaitUntilAsync(_blessEndsAt, _blessDone.Task);
    }

    /// <summary>Blocks for the short tail after 简并动能 is applied.</summary>
    public async Task WaitAfterBlessingAsync()
    {
        await WaitUntilAsync(_blessTailEndsAt, _blessTailDone.Task);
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

        if (_blessEndsAt > 0d && _life >= _blessEndsAt)
        {
            _blessDone.TrySetResult();
        }

        if (_blessTailEndsAt > 0d && _life >= _blessTailEndsAt)
        {
            _blessTailDone.TrySetResult();
        }

        if (_life > MaxLifetimeSeconds || (_finishAt > 0d && _life >= _finishAt))
        {
            Finish();
        }
    }

    /// <summary>
    /// The beam lands: cut the cast sound, drop the beam, spawn ONE shared splash burst covering
    /// the whole enemy row and play the bloom chime. Runs on the damage frame. Idempotent.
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

        if (_castVfx != null && GodotObject.IsInstanceValid(_castVfx))
        {
            _castVfx.QueueFreeSafely();
        }
        _castVfx = null;

        Vector2 point = _beam != null && GodotObject.IsInstanceValid(_beam)
            ? _beam.GlobalPosition
            : default;
        float spanX = 0f;
        if (TryMeasureGroup(out var center, out float span))
        {
            point = center;
            spanX = span;
        }

        if (_beam != null && GodotObject.IsInstanceValid(_beam))
        {
            _beam.Land();
        }
        _beam = null;

        // The burst spans the enemy row (plus generous side margins) so it visibly covers everyone.
        float width = Mathf.Max(1100f, spanX + 760f);
        this.AddChildSafely(YuLuoYingHuaBurstVfx.Create(point, width));

        SeleeAudio.PlayYuLuoBloom();

        _aftermathEndsAt = _life + AftermathSeconds;
        _finishAt = Math.Max(_finishAt, _life + AftermathSeconds + FinishTailSeconds);
    }

    /// <summary>
    /// 简并动能 is about to be gained: raise the cyan pillar behind the caster with ground rings
    /// and small feather-flowers, and play the blessing sound. Only called after a live impact.
    /// </summary>
    public void StartBlessing()
    {
        if (_finished || !_impacted || _blessing) return;
        _blessing = true;

        if (IsInsideTree())
        {
            this.AddChildSafely(YuLuoYingHuaBlessVfx.Create(_casterPoint, BlessSeconds, BlessSeconds + BlessTailSeconds + (float)FinishTailSeconds));
            _blessSfx = SeleeAudio.PlayYuLuoBless();
        }

        _blessEndsAt = _life + BlessSeconds;
        _blessTailEndsAt = _blessEndsAt + BlessTailSeconds;
        _finishAt = Math.Max(_finishAt, _blessTailEndsAt + FinishTailSeconds);
    }

    /// <summary>
    /// Called from the card's <c>finally</c>: an interrupted play before the hit cuts the cast
    /// sound and drops the cast swirl and the falling beam so nothing is left behind. After an
    /// impact this is a no-op, because the burst / pillar still need their dissolve.
    /// </summary>
    public void Abort()
    {
        if (!GodotObject.IsInstanceValid(this) || _finished || _impacted) return;

        _finished = true;
        SetProcess(false);
        _aftermathDone.TrySetResult();
        _blessDone.TrySetResult();
        _blessTailDone.TrySetResult();

        SeleeAudio.StopSfx(_castSfx);
        _castSfx = null;

        if (_castVfx != null && GodotObject.IsInstanceValid(_castVfx))
        {
            _castVfx.QueueFreeSafely();
        }
        _castVfx = null;

        if (_beam != null && GodotObject.IsInstanceValid(_beam))
        {
            _beam.Dissolve();
        }
        _beam = null;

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
        _blessDone.TrySetResult();
        _blessTailDone.TrySetResult();

        SeleeAudio.StopSfx(_castSfx);
        _castSfx = null;
        SeleeAudio.StopSfx(_blessSfx);
        _blessSfx = null;

        this.QueueFreeSafely();
    }
}
