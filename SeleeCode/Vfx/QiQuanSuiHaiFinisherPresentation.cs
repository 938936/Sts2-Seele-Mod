using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;
using Selee.SeleeCode.Audio;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Runs the seventh-attack cinematic before the attack's own OnPlay. The background alone falls
/// almost to black, then the shatter begins; control returns to the attack after a short beat so
/// its damage lands while the opaque slabs are still flying. The director then restores the
/// background and frees itself. A weak per-CardPlay table deduplicates multiple Instanced powers.
/// </summary>
public partial class QiQuanSuiHaiFinisherPresentation : Node2D
{
    public const float BreakSeconds = 0.32f;
    public const float AttackReleaseSeconds = 0.18f;

    private const float RestoreAfterBreakSeconds = 0.58f;
    private const float RestoreSeconds = 0.50f;
    private const float TotalAfterBreakSeconds = 1.42f;
    private const double MaxLifetimeSeconds = 8d;
    private const float DarkenAmount = 0.975f;

    private static readonly ConditionalWeakTable<CardPlay, Task> Runs = new();

    private Control? _background;
    private Color _backgroundBase = Colors.White;
    private Vector2 _center;
    private Vector2 _viewport;
    private QiQuanSuiHaiShatterVfx? _vfx;
    private AudioStreamPlayer? _shatterSfx;

    private float _level;
    private float _elapsed;
    private float _brokenAt;
    private bool _broken;
    private bool _released;
    private bool _finished;

    public static Task PlayOnce(CardPlay cardPlay)
    {
        return Runs.GetValue(cardPlay, static play => Run(play));
    }

    private static async Task Run(CardPlay cardPlay)
    {
        var presentation = Create(cardPlay);
        if (presentation == null) return;
        try
        {
            await presentation.WaitBreakAsync();
            presentation.Break();
            await presentation.WaitReleaseAsync();
            presentation.Release();
        }
        finally
        {
            presentation.Abort();
        }
    }

    private static QiQuanSuiHaiFinisherPresentation? Create(CardPlay cardPlay)
    {
        if (TestMode.IsOn) return null;
        var room = NCombatRoom.Instance;
        ICombatState? combatState = cardPlay.Card.CombatState;
        if (room == null || combatState == null) return null;

        var background = room.GetNodeOrNull<Control>("%BgContainer");
        if (background == null || !GodotObject.IsInstanceValid(background)) return null;

        Vector2 viewport = room.GetViewportRect().Size;
        Vector2 center = viewport * 0.5f;
        var targetNode = cardPlay.Target?.GetCreatureNode();
        if (targetNode != null)
        {
            center = targetNode.VfxSpawnPosition;
        }
        else
        {
            float minX = float.MaxValue;
            float maxX = float.MinValue;
            float sumY = 0f;
            int count = 0;
            foreach (var enemy in combatState.HittableEnemies)
            {
                var node = enemy.GetCreatureNode();
                if (node == null) continue;
                Vector2 point = node.VfxSpawnPosition;
                minX = Mathf.Min(minX, point.X);
                maxX = Mathf.Max(maxX, point.X);
                sumY += point.Y;
                count++;
            }
            if (count > 0) center = new Vector2((minX + maxX) * 0.5f, sumY / count);
        }

        // Keep the full-screen break readable even when the initial target stands at an edge.
        center = new Vector2(
            Mathf.Clamp(center.X, viewport.X * 0.35f, viewport.X * 0.68f),
            Mathf.Clamp(center.Y, viewport.Y * 0.30f, viewport.Y * 0.62f));

        var presentation = new QiQuanSuiHaiFinisherPresentation
        {
            _background = background,
            _backgroundBase = background.Modulate,
            _center = center,
            _viewport = viewport,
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
        _vfx = QiQuanSuiHaiShatterVfx.Create(_center, _viewport);
        this.AddChildSafely(_vfx);
        if (_broken) _vfx.Break();
        ApplyBackground();
    }

    public override void _Process(double delta)
    {
        if (_finished) return;
        float dt = (float)delta;
        _elapsed += dt;

        float sinceBreak = _broken ? Mathf.Max(_elapsed - _brokenAt, 0f) : -1f;
        bool restoring = sinceBreak >= RestoreAfterBreakSeconds;
        float target = restoring ? 0f : 1f;
        float seconds = target > _level ? BreakSeconds : RestoreSeconds;
        _level = Mathf.MoveToward(_level, target, dt / seconds);
        ApplyBackground();

        if ((_released && sinceBreak >= TotalAfterBreakSeconds) || _elapsed > MaxLifetimeSeconds)
        {
            Finish();
        }
    }

    public override void _ExitTree()
    {
        _finished = true;
        RestoreBackgroundImmediately();
        SeleeAudio.StopSfx(_shatterSfx);
        _shatterSfx = null;
    }

    public async Task WaitBreakAsync()
    {
        await Cmd.Wait(BreakSeconds);
    }

    public async Task WaitReleaseAsync()
    {
        await Cmd.Wait(AttackReleaseSeconds);
    }

    public void Break()
    {
        if (_broken || _finished) return;
        _broken = true;
        _brokenAt = _elapsed;
        if (!IsInsideTree())
        {
            Finish();
            return;
        }
        _vfx?.Break();
        _shatterSfx = SeleeAudio.PlayQiQuanSuiHaiShatter();
    }

    /// <summary>Lets the actual seventh attack resolve while the shatter tail continues.</summary>
    public void Release()
    {
        if (_finished) return;
        _released = true;
    }

    /// <summary>Before release, an interrupted play dismantles everything; after release it is autonomous.</summary>
    public void Abort()
    {
        if (!GodotObject.IsInstanceValid(this) || _finished || _released) return;
        Finish();
    }

    private void ApplyBackground()
    {
        if (_background == null || !GodotObject.IsInstanceValid(_background)) return;
        float factor = 1f - DarkenAmount * _level;
        _background.Modulate = new Color(
            _backgroundBase.R * factor,
            _backgroundBase.G * factor,
            _backgroundBase.B * factor,
            _backgroundBase.A);
    }

    private void RestoreBackgroundImmediately()
    {
        if (_background == null || !GodotObject.IsInstanceValid(_background)) return;
        _background.Modulate = _backgroundBase;
        _level = 0f;
    }

    private void Finish()
    {
        if (_finished) return;
        _finished = true;
        SetProcess(false);
        RestoreBackgroundImmediately();
        SeleeAudio.StopSfx(_shatterSfx);
        _shatterSfx = null;
        _vfx = null;
        this.QueueFreeSafely();
    }
}
