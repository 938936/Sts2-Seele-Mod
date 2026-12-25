using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;
using Selee.SeleeCode.Audio;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Autonomous director for 「急救训练」. The card gains Block (and first-play 愈合) immediately;
/// this node only owns the linen-wrap / protection / healing performance. The wrap sound starts at
/// t=0, the protection pulse lands at <see cref="ProtectSeconds"/>, and only the first play of the
/// turn adds the healing chime, cross and rising leaves at <see cref="HealSeconds"/>.
///
/// The director lives on the combat room's VFX container, so ending combat or replacing the room
/// also removes every visual and stops both sounds. The card skips creating it in Instant mode.
/// </summary>
public partial class JiJiuXunLianPresentation : Node2D
{
    public const float ProtectSeconds = JiJiuXunLianVfx.ProtectSeconds;
    public const float HealSeconds = JiJiuXunLianVfx.HealSeconds;

    private const float TailSeconds = 0.24f;
    private const double MaxLifetimeSeconds = 20d;

    private Vector2 _center;
    private Vector2 _feet;
    private bool _firstPlay;
    private float _totalSeconds;

    private JiJiuXunLianVfx? _vfx;
    private AudioStreamPlayer? _wrapSfx;
    private AudioStreamPlayer? _healSfx;

    private float _elapsed;
    private bool _protected;
    private bool _healed;
    private bool _freed;

    public static JiJiuXunLianPresentation? Create(Creature caster, bool firstPlay)
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var casterNode = caster.GetCreatureNode();
        if (casterNode == null) return null;

        Vector2 center = casterNode.VfxSpawnPosition;
        float height = Mathf.Max(casterNode.Hitbox.Size.Y, 120f);
        var presentation = new JiJiuXunLianPresentation
        {
            _center = center,
            // Position only: all effect dimensions remain fixed. The ground ring sits just above
            // the health bar, using the same feet-anchor convention as other self-cast effects.
            _feet = center + new Vector2(0f, height * 0.5f - 6f),
            _firstPlay = firstPlay,
            _totalSeconds = firstPlay ? JiJiuXunLianVfx.FirstPlayTotalSeconds : JiJiuXunLianVfx.RepeatTotalSeconds,
            _wrapSfx = SeleeAudio.PlayJiJiuXunLianWrap(),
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

        GlobalPosition = _center;
        _vfx = JiJiuXunLianVfx.Create(_center, _feet, _firstPlay);
        this.AddChildSafely(_vfx);
    }

    public override void _Process(double delta)
    {
        if (_freed) return;
        _elapsed += (float)delta;

        if (!_protected && _elapsed >= ProtectSeconds)
        {
            _protected = true;
            if (_vfx != null && GodotObject.IsInstanceValid(_vfx))
            {
                _vfx.Protect();
            }
        }

        if (_firstPlay && !_healed && _elapsed >= HealSeconds)
        {
            _healed = true;
            _healSfx = SeleeAudio.PlayJiJiuXunLianHeal();
            if (_vfx != null && GodotObject.IsInstanceValid(_vfx))
            {
                _vfx.Heal();
            }
        }

        if (_elapsed >= _totalSeconds + TailSeconds || _elapsed > MaxLifetimeSeconds)
        {
            Finish();
        }
    }

    public override void _ExitTree()
    {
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
        SeleeAudio.StopSfx(_wrapSfx);
        _wrapSfx = null;
        SeleeAudio.StopSfx(_healSfx);
        _healSfx = null;
    }
}
