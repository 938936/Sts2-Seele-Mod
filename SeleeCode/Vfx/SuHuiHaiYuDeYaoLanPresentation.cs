using Godot;
using System.Linq;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;
using Selee.SeleeCode.Audio;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Director for the "溯回海语的摇篮" cinematic.
///
/// The theme line starts, the battlefield *background* fades to black and the caster's model fades
/// out; a single pale-blue tear condenses above the middle of the enemy row and drifts down for
/// <see cref="FallSeconds"/>. The moment it lands, it is replaced by one pale-blue water shockwave
/// wide enough to blanket the whole row (with the impact SFX) and the damage lands in the same
/// frame. Everything then dissolves within one second while the background brightens and the
/// caster fades back in.
///
/// Only the background is dimmed (<c>%BgContainer</c> modulate), matching "如朝露，消散于晨曦";
/// the creatures' health bars and the UI stay readable. The director is a room child, so it is
/// freed with the room, and <see cref="Abort"/> is the explicit path used by the card's
/// <c>finally</c>: an interrupted play leaves no tear, no burst and instantly restores the caster.
/// </summary>
public partial class SuHuiHaiYuDeYaoLanPresentation : Node
{
    /// <summary>Delay between the theme line starting and the tear hitting the enemies.</summary>
    public const float FallSeconds = 2.8f;

    /// <summary>How dark the background gets (1 = unchanged, 0 = pitch black).</summary>
    private const float DarkenAmount = 0.72f;

    /// <summary>Time to dim the background and fade the caster out.</summary>
    private const float IntroSeconds = 0.9f;

    /// <summary>Time to restore background and caster once the burst starts dissolving.</summary>
    private const float RestoreSeconds = 1.0f;

    /// <summary>How long the card waits after the impact before the play ends.</summary>
    public const float DissolveSeconds = SuHuiHaiYuBurstVfx.LifetimeSeconds;

    private const double SelfTimeoutSeconds = 20d;

    private Control? _background;
    private Color _backgroundBase = Colors.White;

    private Node2D? _casterVisuals;
    private Color _casterVisualsBase = Colors.White;

    private List<Creature> _targets = new();
    private SuHuiHaiYuTearVfx? _tear;

    private AudioStreamPlayer? _themeSfx;
    private float _level;
    private float _target;
    private bool _restoring;
    private bool _impacted;
    private bool _finished;
    private double _age;

    /// <summary>
    /// The director that is currently on screen. Reused by <see cref="Create"/> so a replay can
    /// never stack a second director (and a stale one can never touch a fresh play).
    /// </summary>
    private static SuHuiHaiYuDeYaoLanPresentation? _active;

    public static SuHuiHaiYuDeYaoLanPresentation? Create(Creature caster, ICombatState combatState)
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var background = room.GetNodeOrNull<Control>("%BgContainer");
        if (background == null || !GodotObject.IsInstanceValid(background)) return null;

        var targets = combatState.HittableEnemies
            .Where(enemy => enemy.GetCreatureNode() != null)
            .ToList();
        if (targets.Count == 0) return null;

        var casterNode = caster.GetCreatureNode();

        // A still-living director is reused instead of stacking a second one. A second node would
        // capture the already-dimmed background (and the invisible caster) as its baseline, so it
        // could never restore them; reusing also resets the 20s watchdog, which means an old
        // watchdog can never snap a fresh play's fade back to normal.
        if (_active != null
            && GodotObject.IsInstanceValid(_active)
            && _active.IsInsideTree()
            && !_active._finished)
        {
            _active.Restart(casterNode?.Visuals, background, targets);
            return _active;
        }

        var presentation = new SuHuiHaiYuDeYaoLanPresentation
        {
            _background = background,
            _backgroundBase = background.Modulate,
            _casterVisuals = casterNode?.Visuals,
            _targets = targets,
        };
        if (presentation._casterVisuals != null)
        {
            presentation._casterVisualsBase = presentation._casterVisuals.Modulate;
        }

        room.CombatVfxContainer.AddChildSafely(presentation);
        _active = presentation;
        return presentation;
    }

    public override void _Ready()
    {
        SetProcess(false);
        StartPlay();
    }

    /// <summary>Second (or later) play while this director is still alive: restart from the top.</summary>
    private void Restart(Node2D? casterVisuals, Control background, List<Creature> targets)
    {
        _background = background;
        _casterVisuals = casterVisuals ?? _casterVisuals;
        _targets = targets;
        StartPlay();
    }

    /// <summary>Drops the previous tear/sound and starts the fall again, keeping the current fade level.</summary>
    private void StartPlay()
    {
        if (_tear != null && GodotObject.IsInstanceValid(_tear))
        {
            _tear.QueueFreeSafely();
        }
        _tear = null;

        // One single tear that falls onto the middle of the enemy row; the impact then bursts
        // sideways far enough to blanket every enemy.
        if (TryMeasureGroup(out var center, out _, out float rowHeight))
        {
            float tearHeight = Mathf.Clamp(rowHeight * 0.55f, 110f, 200f);
            var start = center + new Vector2(0f, -(rowHeight * 0.5f + 320f));
            _tear = SuHuiHaiYuTearVfx.Create(start, center, FallSeconds * 0.96f, tearHeight);
            this.AddChildSafely(_tear);
        }

        _impacted = false;
        _finished = false;
        _restoring = false;
        _target = 1f;
        _age = 0;
        SetProcess(true);

        SeleeAudio.StopSfx(_themeSfx);
        _themeSfx = SeleeAudio.PlaySuHuiHaiYuDeYaoLan();
    }

    /// <summary>
    /// Middle of the enemy row plus its horizontal span. Recomputed at impact so the burst still
    /// covers the group if something moved the enemies during the long fall.
    /// </summary>
    private bool TryMeasureGroup(out Vector2 center, out float spanX, out float rowHeight)
    {
        float minX = float.MaxValue;
        float maxX = float.MinValue;
        float sumY = 0f;
        float height = 0f;
        int count = 0;

        foreach (var target in _targets)
        {
            var node = target.GetCreatureNode();
            if (node == null) continue;

            var point = node.VfxSpawnPosition;
            minX = Mathf.Min(minX, point.X);
            maxX = Mathf.Max(maxX, point.X);
            sumY += point.Y;
            height = Mathf.Max(height, node.Hitbox.Size.Y);
            count++;
        }

        if (count == 0)
        {
            center = default;
            spanX = 0f;
            rowHeight = 160f;
            return false;
        }

        center = new Vector2((minX + maxX) * 0.5f, sumY / count);
        spanX = maxX - minX;
        rowHeight = Mathf.Max(height, 120f);
        return true;
    }

    /// <summary>
    /// Blocks until the tears land. Uses the game's own <c>Cmd.Wait</c>, so the player's fast-mode
    /// setting (including the "instant" mode that skips animations for testing) keeps working.
    /// </summary>
    public async Task WaitFallAsync()
    {
        await Cmd.Wait(FallSeconds);
    }

    /// <summary>Blocks for the shockwave dissolve, which runs together with the restore.</summary>
    public async Task WaitDissolveAsync()
    {
        await Cmd.Wait(DissolveSeconds);
    }

    /// <summary>
    /// The tear hits: it becomes a single sideways water shockwave wide enough to blanket the
    /// whole enemy row, the impact sound plays, and the background/caster start restoring.
    /// Idempotent.
    /// </summary>
    public void Impact()
    {
        if (_impacted || _finished) return;
        _impacted = true;

        Vector2 point;
        float spanX;
        if (TryMeasureGroup(out var center, out spanX, out _))
        {
            point = center;
        }
        else
        {
            point = _tear != null && GodotObject.IsInstanceValid(_tear)
                ? _tear.GlobalPosition
                : Vector2.Zero;
            spanX = 0f;
        }

        if (_tear != null && GodotObject.IsInstanceValid(_tear))
        {
            _tear.Land();
        }
        _tear = null;

        // The band spans the enemy row (plus generous side margins) so it visibly covers everyone.
        float width = Mathf.Max(1100f, spanX + 760f);
        this.AddChildSafely(SuHuiHaiYuBurstVfx.Create(point, width));

        SeleeAudio.PlaySuHuiHaiYuBurst();
        StartRestore();
    }

    /// <summary>
    /// Called from the card's <c>finally</c>: hard reset. Nothing may linger, and an interrupted
    /// play must bring the caster back immediately instead of finishing the fade.
    /// </summary>
    public void Abort()
    {
        if (!GodotObject.IsInstanceValid(this) || _finished) return;

        // An interrupted card never reached the impact: cut the theme line with it. After the
        // impact the line is the card's voice and is allowed to finish on its own.
        if (!_impacted)
        {
            SeleeAudio.StopSfx(_themeSfx);
        }
        _themeSfx = null;

        ForceReset();
        _finished = true;
        ReleaseIfActive();
        SetProcess(false);
        this.QueueFreeSafely();
    }

    public override void _Process(double delta)
    {
        if (_finished) return;

        float dt = (float)delta;
        _age += dt;

        if (!Mathf.IsEqualApprox(_level, _target))
        {
            float seconds = _target > _level ? IntroSeconds : RestoreSeconds;
            _level = Mathf.MoveToward(_level, _target, dt / seconds);
            ApplyLevel();
        }

        if (_restoring && _level <= 0f)
        {
            _finished = true;
            ReleaseIfActive();
            SetProcess(false);
            this.QueueFreeSafely();
            return;
        }

        if (_age > SelfTimeoutSeconds)
        {
            // The card flow never ended (interrupted play): restore instantly instead of leaving
            // the background dark and the caster invisible. Being a room child is the second line
            // of defence.
            ForceReset();
            _finished = true;
            ReleaseIfActive();
            SetProcess(false);
            this.QueueFreeSafely();
        }
    }

    /// <summary>Clears the shared slot so the next play creates a fresh director.</summary>
    private void ReleaseIfActive()
    {
        if (ReferenceEquals(_active, this))
        {
            _active = null;
        }
    }

    private void StartRestore()
    {
        _restoring = true;
        _target = 0f;
        SetProcess(true);
    }

    /// <summary>Drops every transparent effect and snaps background / caster to their base state.</summary>
    private void ForceReset()
    {
        _level = 0f;
        _target = 0f;
        ApplyLevel();

        if (_tear != null && GodotObject.IsInstanceValid(_tear))
        {
            _tear.QueueFreeSafely();
        }
        _tear = null;
    }

    private void ApplyLevel()
    {
        if (_background != null && GodotObject.IsInstanceValid(_background))
        {
            float factor = 1f - DarkenAmount * _level;
            _background.Modulate = new Color(
                _backgroundBase.R * factor,
                _backgroundBase.G * factor,
                _backgroundBase.B * factor,
                _backgroundBase.A);
        }

        if (_casterVisuals != null && GodotObject.IsInstanceValid(_casterVisuals))
        {
            _casterVisuals.Modulate = new Color(
                _casterVisualsBase.R,
                _casterVisualsBase.G,
                _casterVisualsBase.B,
                _casterVisualsBase.A * (1f - _level));
        }
    }
}
