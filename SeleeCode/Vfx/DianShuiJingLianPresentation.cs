using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;
using Selee.SeleeCode.Audio;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Autonomous director for 「点水惊涟」. The card's gameplay resolves immediately; this node only
/// owns the short performance: a droplet falls from the caster's hand, a cyan-violet splash and
/// twin ripples open at <see cref="ImpactSeconds"/>, startled butterflies rise, then two or three
/// water-light motes carry the drawn cards back to the hand at <see cref="DrawSeconds"/>.
///
/// The director lives on the combat room's VFX container, so ending combat or replacing the room
/// also removes every visual and stops both sounds. The card skips creating it in Instant mode.
/// </summary>
public partial class DianShuiJingLianPresentation : Node2D
{
    public const float ImpactSeconds = DianShuiJingLianVfx.ImpactSeconds;
    public const float DrawSeconds = DianShuiJingLianVfx.DrawSeconds;
    public const float TotalSeconds = DianShuiJingLianVfx.TotalSeconds;

    private const float TailSeconds = 0.42f;
    private const double MaxLifetimeSeconds = 20d;

    private Vector2 _center;
    private Vector2 _feet;
    private int _drawCount;

    private DianShuiJingLianVfx? _vfx;
    private AudioStreamPlayer? _castSfx;
    private AudioStreamPlayer? _rippleSfx;

    private float _elapsed;
    private bool _impacted;
    private bool _drawStarted;
    private bool _freed;

    public static DianShuiJingLianPresentation? Create(Creature caster, int drawCount)
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var casterNode = caster.GetCreatureNode();
        if (casterNode == null) return null;

        Vector2 center = casterNode.VfxSpawnPosition;
        float height = Mathf.Max(casterNode.Hitbox.Size.Y, 120f);
        var presentation = new DianShuiJingLianPresentation
        {
            _center = center,
            // Position only: all effect dimensions remain fixed. The pond sits just above the
            // health bar, using the same feet-anchor convention as the other self-cast effects.
            _feet = center + new Vector2(0f, height * 0.5f - 6f),
            _drawCount = Mathf.Clamp(drawCount, 0, 3),
            _castSfx = SeleeAudio.PlayDianShuiJingLianCast(),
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
        _vfx = DianShuiJingLianVfx.Create(_center, _feet, _drawCount);
        this.AddChildSafely(_vfx);
    }

    public override void _Process(double delta)
    {
        if (_freed) return;
        _elapsed += (float)delta;

        if (!_impacted && _elapsed >= ImpactSeconds)
        {
            _impacted = true;
            _rippleSfx = SeleeAudio.PlayDianShuiJingLianRipple();
            if (_vfx != null && GodotObject.IsInstanceValid(_vfx))
            {
                _vfx.Impact();
            }
        }

        if (!_drawStarted && _elapsed >= DrawSeconds)
        {
            _drawStarted = true;
            if (_vfx != null && GodotObject.IsInstanceValid(_vfx))
            {
                _vfx.StartDraw();
            }
        }

        if (_elapsed >= TotalSeconds + TailSeconds || _elapsed > MaxLifetimeSeconds)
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
        SeleeAudio.StopSfx(_castSfx);
        _castSfx = null;
        SeleeAudio.StopSfx(_rippleSfx);
        _rippleSfx = null;
    }
}
