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
/// Director for 「叠加打击」. It owns the target slash and the caster's two-stack quantum lock so
/// interrupted plays, Instant fast mode and room changes cannot leave visuals or sounds behind.
/// Damage lands with <see cref="Impact"/>; 量子叠加 is granted with <see cref="ApplySuperposition"/>.
/// </summary>
public partial class DieJiaDaJiPresentation : Node2D
{
    /// <summary>Time for the cyan crescent to sweep onto the target before damage.</summary>
    public const float StrikeSeconds = 0.18f;

    /// <summary>Time for the two quantum diamonds to converge before the stacks are granted.</summary>
    public const float StackSeconds = 0.20f;

    /// <summary>Final visible hold before the card lets the remaining glow fade on its own.</summary>
    public const float AfterglowSeconds = 0.30f;

    private const double MaxLifetimeSeconds = 20d;

    private Creature? _target;
    private Vector2 _targetPoint;
    private Vector2 _casterPoint;

    private DieJiaDaJiSlashVfx? _slash;
    private DieJiaDaJiStackVfx? _stack;
    private AudioStreamPlayer? _slashSfx;
    private AudioStreamPlayer? _stackSfx;

    private bool _strikeActive;
    private bool _stackActive;
    private bool _hitLanded;
    private bool _stackApplied;
    private bool _finished;
    private double _life;

    public static DieJiaDaJiPresentation? Create(Creature caster, Creature target)
    {
        if (TestMode.IsOn) return null;
        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var casterNode = caster.GetCreatureNode();
        var targetNode = target.GetCreatureNode();
        if (casterNode == null || targetNode == null) return null;

        var presentation = new DieJiaDaJiPresentation
        {
            _target = target,
            _targetPoint = targetNode.VfxSpawnPosition,
            _casterPoint = casterNode.VfxSpawnPosition,
        };
        room.CombatVfxContainer.AddChildSafely(presentation);
        return presentation;
    }

    public override void _Ready()
    {
        if (_finished)
        {
            this.QueueFreeSafely();
            return;
        }

        if (_strikeActive && _slash == null)
        {
            StartActiveSlash();
        }
        if (_stackActive && _stack == null)
        {
            StartActiveStack();
        }
    }

    public override void _ExitTree()
    {
        SeleeAudio.StopSfx(_slashSfx);
        SeleeAudio.StopSfx(_stackSfx);
        _slashSfx = null;
        _stackSfx = null;
    }

    public override void _Process(double delta)
    {
        _life += delta;
        if (_life > MaxLifetimeSeconds)
        {
            Finish();
        }
    }

    /// <summary>Starts the target-side crescent. Called once from WithHitVfxNode.</summary>
    public void BeginStrike(Creature target)
    {
        if (_finished || _strikeActive || _hitLanded) return;
        _target = target;
        var targetNode = target.GetCreatureNode();
        if (targetNode != null)
        {
            _targetPoint = targetNode.VfxSpawnPosition;
        }
        _strikeActive = true;

        if (!IsInsideTree()) return;
        StartActiveSlash();
        _slashSfx = SeleeAudio.PlayDieJiaDaJiSlash();
    }

    private void StartActiveSlash()
    {
        if (!IsInsideTree() || _finished || !_strikeActive) return;
        _slash = DieJiaDaJiSlashVfx.Create(_targetPoint);
        this.AddChildSafely(_slash);
    }

    public async Task WaitStrikeAsync()
    {
        await Cmd.Wait(StrikeSeconds);
    }

    /// <summary>Cross slash, star flash, impact sound and damage all share this frame.</summary>
    public void Impact()
    {
        if (_finished || !_strikeActive) return;
        _strikeActive = false;
        _hitLanded = true;

        if (!IsInsideTree())
        {
            Finish();
            return;
        }

        var targetNode = _target?.GetCreatureNode();
        if (targetNode != null)
        {
            _targetPoint = targetNode.VfxSpawnPosition;
        }
        if (_slash != null && GodotObject.IsInstanceValid(_slash))
        {
            _slash.Impact();
        }
        _slash = null;

        SeleeAudio.PlayDieJiaDaJiImpact();
        // The cropped swing has only a short tail left; let it ring into the impact naturally.
        _slashSfx = null;
    }

    /// <summary>Starts the two converging diamonds after the attack has landed.</summary>
    public void BeginSuperposition()
    {
        if (_finished || !_hitLanded || _stackActive || _stackApplied) return;
        _stackActive = true;
        if (IsInsideTree())
        {
            StartActiveStack();
        }
    }

    private void StartActiveStack()
    {
        if (!IsInsideTree() || _finished || !_stackActive) return;
        _stack = DieJiaDaJiStackVfx.Create(_casterPoint);
        this.AddChildSafely(_stack);
    }

    public async Task WaitSuperpositionAsync()
    {
        await Cmd.Wait(StackSeconds);
    }

    /// <summary>Locks the diamonds and plays two ascending chimes on the power-application frame.</summary>
    public void ApplySuperposition()
    {
        if (_finished || !_stackActive) return;
        _stackActive = false;
        _stackApplied = true;

        if (!IsInsideTree())
        {
            Finish();
            return;
        }

        if (_stack != null && GodotObject.IsInstanceValid(_stack))
        {
            _stack.Lock();
        }
        _stack = null;
        _stackSfx = SeleeAudio.PlayDieJiaDaJiStack();
    }

    public async Task WaitAfterglowAsync()
    {
        if (_finished) return;
        await Cmd.Wait(AfterglowSeconds);
    }

    /// <summary>
    /// Called from the card's finally block. A complete run is allowed to fade; an interrupted
    /// run is immediately dismantled, including any sound that is still playing.
    /// </summary>
    public void Complete()
    {
        if (!GodotObject.IsInstanceValid(this) || _finished) return;
        if (_strikeActive || _stackActive || !_hitLanded || !_stackApplied)
        {
            Abort();
            return;
        }

        _finished = true;
        SetProcess(false);
        FreeAfter(0.72f);
    }

    private void Abort()
    {
        if (!GodotObject.IsInstanceValid(this) || _finished) return;
        Finish();
    }

    private void Finish()
    {
        if (_finished) return;
        _finished = true;
        _strikeActive = false;
        _stackActive = false;
        SetProcess(false);

        SeleeAudio.StopSfx(_slashSfx);
        SeleeAudio.StopSfx(_stackSfx);
        _slashSfx = null;
        _stackSfx = null;
        _slash = null;
        _stack = null;
        this.QueueFreeSafely();
    }

    private void FreeAfter(float seconds)
    {
        if (!GodotObject.IsInstanceValid(this)) return;
        if (!IsInsideTree())
        {
            this.QueueFreeSafely();
            return;
        }

        var tween = CreateTween();
        tween.TweenInterval(seconds);
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }
}
