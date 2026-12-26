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
/// Director for 「开启门扉」. The gate opens for <see cref="OpenSeconds"/>, then the target-lock
/// sound, ink tendrils and coordinate brackets land together with 虚弱 / 易伤. The card waits for
/// the short fade through <see cref="WaitFinishAsync"/>; instant deployment and room changes skip
/// or remove the complete presentation through <see cref="Abort"/> and <see cref="_ExitTree"/>.
/// </summary>
public partial class KaiQiMenFeiPresentation : Node2D
{
    public const float OpenSeconds = KaiQiMenFeiVfx.OpenSeconds;
    public const float TotalSeconds = KaiQiMenFeiVfx.TotalSeconds;

    private const float TailSeconds = 0.20f;
    private const double MaxLifetimeSeconds = 20d;

    private readonly List<Creature> _targets = [];
    private readonly List<Vector2> _targetPoints = [];
    private Vector2 _center;
    private bool _empowered;

    private KaiQiMenFeiVfx? _vfx;
    private AudioStreamPlayer? _openSfx;
    private AudioStreamPlayer? _sealSfx;

    private readonly TaskCompletionSource _finished = new();
    private float _elapsed;
    private bool _impacted;
    private bool _completed;
    private bool _freed;

    public static KaiQiMenFeiPresentation? Create(ICombatState combatState, bool empowered)
    {
        if (TestMode.IsOn) return null;
        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var presentation = new KaiQiMenFeiPresentation { _empowered = empowered };
        float minX = float.MaxValue;
        float maxX = float.MinValue;
        float sumY = 0f;
        foreach (var enemy in combatState.HittableEnemies)
        {
            var node = enemy.GetCreatureNode();
            if (node == null) continue;
            Vector2 point = node.VfxSpawnPosition;
            presentation._targets.Add(enemy);
            presentation._targetPoints.Add(point);
            minX = Mathf.Min(minX, point.X);
            maxX = Mathf.Max(maxX, point.X);
            sumY += point.Y;
        }
        if (presentation._targets.Count == 0) return null;

        presentation._center = new Vector2((minX + maxX) * 0.5f, sumY / presentation._targets.Count - 58f);
        presentation._openSfx = SeleeAudio.PlayKaiQiMenFeiOpen();
        room.CombatVfxContainer.AddChildSafely(presentation);
        return presentation;
    }

    public override void _Ready()
    {
        if (_freed)
        {
            this.QueueFreeSafely();
            return;
        }

        GlobalPosition = _center;
        _vfx = KaiQiMenFeiVfx.Create(_center, _targetPoints, _empowered);
        this.AddChildSafely(_vfx);
        if (_impacted) _vfx.Impact();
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
        _finished.TrySetResult();
    }

    /// <summary>Uses the game's own command timer so Instant mode settles without a show.</summary>
    public async Task WaitOpenAsync()
    {
        await Cmd.Wait(OpenSeconds);
    }

    /// <summary>Starts the target-lock frame. Idempotent and safe before deferred `_Ready`.</summary>
    public void Impact()
    {
        if (_impacted || _freed) return;
        _impacted = true;
        _sealSfx = SeleeAudio.PlayKaiQiMenFeiSeal(_empowered);
        if (_vfx != null && GodotObject.IsInstanceValid(_vfx))
        {
            _vfx.Impact();
        }
    }

    public async Task WaitFinishAsync()
    {
        float remaining = TotalSeconds - _elapsed;
        if (remaining <= 0f) return;
        await Task.WhenAny(_finished.Task, Cmd.Wait(remaining + 0.08f));
    }

    public void Abort()
    {
        if (!GodotObject.IsInstanceValid(this) || _freed || _completed) return;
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
        SeleeAudio.StopSfx(_openSfx);
        _openSfx = null;
        SeleeAudio.StopSfx(_sealSfx);
        _sealSfx = null;
        _vfx = null;
        this.QueueFreeSafely();
    }
}
