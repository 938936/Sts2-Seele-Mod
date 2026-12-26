using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;
using Selee.SeleeCode.Audio;

namespace Selee.SeleeCode.Vfx;

/// <summary>Owns 「七拳碎海」's cast-side seven-seal charge and its interruptible audio lifetime.</summary>
public partial class QiQuanSuiHaiCastPresentation : Node2D
{
    private const double MaxLifetimeSeconds = 8d;

    private Vector2 _casterPoint;
    private AudioStreamPlayer? _chargeSfx;
    private readonly TaskCompletionSource _finished = new();
    private float _elapsed;
    private bool _completed;
    private bool _freed;

    public static QiQuanSuiHaiCastPresentation? Create(Creature caster)
    {
        if (TestMode.IsOn) return null;
        var room = NCombatRoom.Instance;
        var casterNode = caster.GetCreatureNode();
        if (room == null || casterNode == null) return null;

        var presentation = new QiQuanSuiHaiCastPresentation
        {
            _casterPoint = casterNode.VfxSpawnPosition + new Vector2(0f, -24f),
            _chargeSfx = SeleeAudio.PlayQiQuanSuiHaiCharge(),
        };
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
        GlobalPosition = _casterPoint;
        this.AddChildSafely(QiQuanSuiHaiChargeVfx.Create(_casterPoint));
    }

    public override void _Process(double delta)
    {
        if (_freed) return;
        _elapsed += (float)delta;
        if (!_completed && _elapsed >= QiQuanSuiHaiChargeVfx.TotalSeconds)
        {
            _completed = true;
            _finished.TrySetResult();
            Finish();
        }
        else if (_elapsed > MaxLifetimeSeconds)
        {
            Abort();
        }
    }

    public override void _ExitTree()
    {
        _finished.TrySetResult();
        SeleeAudio.StopSfx(_chargeSfx);
        _chargeSfx = null;
    }

    public async Task WaitChargeAsync()
    {
        await Cmd.Wait(QiQuanSuiHaiChargeVfx.ChargeSeconds);
    }

    public async Task WaitFinishAsync()
    {
        float remaining = QiQuanSuiHaiChargeVfx.TotalSeconds - _elapsed;
        if (remaining <= 0f) return;
        await Task.WhenAny(_finished.Task, Cmd.Wait(remaining + 0.05f));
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
        SeleeAudio.StopSfx(_chargeSfx);
        _chargeSfx = null;
        this.QueueFreeSafely();
    }
}
