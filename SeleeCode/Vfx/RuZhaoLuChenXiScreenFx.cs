using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;
using Selee.SeleeCode.Audio;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Director for the "如朝露，消散于晨曦" cinematic: the battlefield *background* fades to black
/// (70%) while the card's theme line plays, a pale-blue glass butterfly shatters outward from the
/// middle of the enemy group the moment the line ends, and the background brightens back up after
/// the damage lands.
///
/// Only the background is dimmed (<c>%BgContainer</c> modulate), never the creatures or the UI.
/// The director is a plain room child, so it is freed together with the room and can never leak
/// into the rewards/map screens; a self-timeout also restores the background if the card flow is
/// interrupted and never reaches <see cref="FadeOut"/>.
/// </summary>
public partial class RuZhaoLuChenXiScreenFx : Node
{
    private const float DarkenAmount = 0.7f;
    private const float DarkenSeconds = 0.75f;
    private const float RestoreSeconds = 0.5f;

    /// <summary>
    /// The theme line has ~1.2s of trailing silence; the glass breaks this much before its end so
    /// the shatter lands on the audible tail instead of after it.
    /// </summary>
    public const float BreakLeadSeconds = 1.2f;

    /// <summary>Upper bound for the break-time wait if the stream length is unknown.</summary>
    private const float FallbackWaitSeconds = 2.6f;

    private const double SelfTimeoutSeconds = 20.0;

    private Control? _background;
    private Color _backgroundBase = Colors.White;
    private bool _baseCaptured;
    private AudioStreamPlayer? _intro;
    private float _level;
    private float _target;
    private bool _restoring;
    private double _age;

    public static RuZhaoLuChenXiScreenFx? Create()
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var background = room.GetNodeOrNull<Control>("%BgContainer");
        if (background == null || !GodotObject.IsInstanceValid(background)) return null;

        var fx = new RuZhaoLuChenXiScreenFx
        {
            Name = "RuZhaoLuChenXi",
            _background = background,
            _backgroundBase = background.Modulate,
            _baseCaptured = true,
        };

        room.AddChild(fx);
        return fx;
    }

    public override void _Ready()
    {
        SetProcess(false);
    }

    /// <summary>Starts (or restarts) the intro: dim the background and play the theme line.</summary>
    public void BeginIntro()
    {
        _restoring = false;
        _age = 0;
        _target = 1f;
        SetProcess(true);

        // Only capture the base tint once: a replay while the previous fade-out is still running
        // must not treat the already-dimmed colour as the new baseline (it would darken further
        // with every replay).
        if (!_baseCaptured && _background != null && GodotObject.IsInstanceValid(_background))
        {
            _backgroundBase = _background.Modulate;
            _baseCaptured = true;
        }

        _intro = SeleeAudio.PlayRuZhaoLuChenXi();
    }

    /// <summary>
    /// Completes when the glass should break: the stream length minus <see cref="BreakLeadSeconds"/>.
    /// <see cref="Cmd.Wait"/> keeps it safe in instant fast mode and when combat is ending, and the
    /// player's Finished signal is still honoured in case the line stops early.
    /// </summary>
    public async Task WaitBreakAsync()
    {
        var player = _intro;
        _intro = null;

        float streamLength = 0f;
        if (player != null && GodotObject.IsInstanceValid(player))
        {
            streamLength = (float)(player.Stream?.GetLength() ?? 0f);
        }

        float wait = streamLength > BreakLeadSeconds + 0.3f
            ? streamLength - BreakLeadSeconds
            : FallbackWaitSeconds;

        if (player == null || !GodotObject.IsInstanceValid(player))
        {
            await Cmd.Wait(wait);
            return;
        }

        var tcs = new TaskCompletionSource<bool>();
        void OnFinished() => tcs.TrySetResult(true);

        player.Finished += OnFinished;
        try
        {
            await Task.WhenAny(tcs.Task, Cmd.Wait(wait));
        }
        finally
        {
            if (GodotObject.IsInstanceValid(player))
            {
                player.Finished -= OnFinished;
            }
        }
    }

    /// <summary>Shatters the glass: the shatter SFX plus the butterfly fracture spreading outward.</summary>
    public void Break(ICombatState combatState)
    {
        if (_restoring) return;

        SeleeAudio.PlayRuZhaoLuGlassBreak();

        var glass = RuZhaoLuCrystalBurstVfx.Create(combatState);
        var room = NCombatRoom.Instance;
        if (glass != null && room != null)
        {
            room.CombatVfxContainer.AddChildSafely(glass);
        }
    }

    /// <summary>Brightens the background back up and frees this director when done.</summary>
    public void FadeOut()
    {
        if (_restoring) return;

        _restoring = true;
        _target = 0f;
        _age = 0;
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _age += dt;

        float seconds = _target > _level ? DarkenSeconds : RestoreSeconds;
        _level = Mathf.MoveToward(_level, _target, dt / seconds);
        ApplyLevel();

        if (_restoring && _level <= 0f)
        {
            SetProcess(false);
            this.QueueFreeSafely();
        }
        else if (_age > SelfTimeoutSeconds)
        {
            // The card flow never reached FadeOut (interrupted play): restore instead of leaving
            // the background dark. Being a room child is the second line of defence.
            FadeOut();
        }
    }

    private void ApplyLevel()
    {
        if (_background == null || !GodotObject.IsInstanceValid(_background)) return;

        float factor = 1f - DarkenAmount * _level;
        _background.Modulate = new Color(
            _backgroundBase.R * factor,
            _backgroundBase.G * factor,
            _backgroundBase.B * factor,
            _backgroundBase.A);
    }
}
