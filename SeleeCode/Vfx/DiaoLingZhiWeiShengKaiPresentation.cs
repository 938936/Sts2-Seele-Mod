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
/// Director for the "凋零，只为盛开" cinematic.
///
/// The theme line plays as the card is played and a small blood drop falls from above the caster;
/// after <see cref="DropSeconds"/> it hits the caster in the very frame the card settles the HP
/// loss. A white flower then grows out of a bud behind and around the caster and unfolds until
/// <see cref="TotalSeconds"/> is over, which is when the card grants its powers.
///
/// The director owns the clock: the drop and both flower layers are positioned from its
/// <c>_Process</c> time, so the whole run lasts exactly <see cref="TotalSeconds"/> no matter how
/// long the damage command itself takes. The card waits on that clock through
/// <see cref="WaitDropAsync"/> / <see cref="WaitBloomAsync"/>, which use the game's own
/// <c>Cmd.Wait</c> as the fallback: instant fast mode (including the solver's instant deployment)
/// and an ending combat still resolve the card immediately.
///
/// Everything hangs off the combat room's VFX containers, so a combat that ends mid-run takes the
/// drop and the flower with it. <see cref="Abort"/> is the explicit path used by the card's
/// <c>finally</c>: an interrupted play leaves no drop, no flower and no sound.
/// </summary>
public partial class DiaoLingZhiWeiShengKaiPresentation : Node
{
    /// <summary>整段演出（血滴下落 + 白花盛开）的总时长（秒）。需要调整时只改这里。</summary>
    public const float TotalSeconds = 2.8f;

    /// <summary>血滴从出现到命中角色的时长（秒）；命中帧同时结算失去生命值。</summary>
    public const float DropSeconds = 0.5f;

    /// <summary>白花淡出后节点多保留的时间，让最后一批光点自然消失。</summary>
    private const float TailSeconds = 0.6f;

    /// <summary>Safety net: never keep the node alive longer than this.</summary>
    private const double MaxLifetimeSeconds = 20d;

    /// <summary>How far above the caster's head the drop appears.</summary>
    private const float DropStartAboveHead = 300f;

    /// <summary>
    /// Where the petals meet, relative to the caster's feet. Slightly above them: the health bar sits
    /// just below the feet and the front petals must not cover it while the HP loss is being shown.
    /// </summary>
    private const float BaseBelowFeet = -6f;

    private Creature? _caster;
    private DiaoLingBloodDropVfx? _drop;
    private DiaoLingFlowerVfx? _backFlower;
    private DiaoLingFlowerVfx? _frontFlower;
    private AudioStreamPlayer? _sfx;

    private readonly TaskCompletionSource _finished = new();
    private float _elapsed;
    private bool _impacted;
    private bool _completed;
    private bool _freed;

    public static DiaoLingZhiWeiShengKaiPresentation? Create(Creature caster)
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        if (caster.GetCreatureNode() == null) return null;

        var presentation = new DiaoLingZhiWeiShengKaiPresentation
        {
            _caster = caster,
            // Played here, not in _Ready: the line belongs to the card play, whatever the fast mode.
            _sfx = SeleeAudio.PlayDiaoLingZhiWeiShengKai(),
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

        if (_impacted)
        {
            // The card already settled its hit before the node entered the tree (deferred add +
            // instant fast mode): start the bloom from its beginning instead of waiting for a drop
            // that was never shown.
            _elapsed = DropSeconds;
        }
        else if (TryMeasure(out var center, out float height))
        {
            _drop = DiaoLingBloodDropVfx.Create(
                center + new Vector2(0f, -(height * 0.5f + DropStartAboveHead)),
                center + new Vector2(0f, -height * 0.10f));
            AddChild(_drop);
            _drop.SetFallProgress(0f);
        }

        ApplyBloom();
    }

    public override void _Process(double delta)
    {
        if (_freed) return;

        _elapsed += (float)delta;

        if (!_impacted)
        {
            _drop?.SetFallProgress(_elapsed / DropSeconds);
        }
        else
        {
            ApplyBloom();
        }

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
        // The room went away mid-run: never leave the card waiting.
        _finished.TrySetResult();
    }

    /// <summary>Blocks until the drop hits the caster (uses the game's own <c>Cmd.Wait</c>).</summary>
    public async Task WaitDropAsync()
    {
        // No margin: the hit lands exactly DropSeconds after the play started.
        await WaitUntilAsync(DropSeconds, 0f);
    }

    /// <summary>Blocks until the whole run is over, so the powers are gained after the bloom.</summary>
    public async Task WaitBloomAsync()
    {
        await WaitUntilAsync(TotalSeconds, 0.05f);
    }

    /// <summary>
    /// The drop hits the caster: splash, and the white flower starts to bloom. The card settles the
    /// HP loss in the same frame. Idempotent.
    /// </summary>
    public void Impact()
    {
        if (_impacted || _freed) return;
        _impacted = true;

        if (_drop != null && GodotObject.IsInstanceValid(_drop))
        {
            _drop.Land();
        }
        _drop = null;

        if (TryMeasure(out var center, out float height))
        {
            var basePoint = center + new Vector2(0f, height * 0.5f + BaseBelowFeet);

            var room = NCombatRoom.Instance;
            if (room != null)
            {
                // Behind the creatures: the caster is silhouetted against the open flower.
                _backFlower = DiaoLingFlowerVfx.Create(basePoint, height, front: false);
                room.BackCombatVfxContainer.AddChildSafely(_backFlower);
            }

            // In front of the caster: the outer petals wrap around the legs.
            _frontFlower = DiaoLingFlowerVfx.Create(basePoint + new Vector2(0f, 8f), height, front: true);
            AddChild(_frontFlower);
        }

        ApplyBloom();
    }

    /// <summary>
    /// Called from the card's <c>finally</c>: an interrupted play must leave nothing behind.
    /// After a completed run this is a no-op, because the last motes are still fading.
    /// </summary>
    public void Abort()
    {
        if (!GodotObject.IsInstanceValid(this) || _freed) return;
        if (_completed) return;

        // An interrupted card never reached the hit: cut the line with it. After the hit the line
        // is the card's voice and is allowed to finish.
        if (!_impacted)
        {
            SeleeAudio.StopSfx(_sfx);
        }
        _sfx = null;

        Finish();
    }

    /// <param name="deadline">Director time to wait for.</param>
    /// <param name="margin">
    /// Extra time for the <c>Cmd.Wait</c> fallback, so the director's own clock normally ends the
    /// wait first. Zero when the card must continue at exactly <paramref name="deadline"/>.
    /// </param>
    private async Task WaitUntilAsync(float deadline, float margin)
    {
        float remaining = deadline - _elapsed;
        if (remaining <= 0f) return;

        // The director's own clock ends the wait (and the bloom with it); Cmd.Wait is the fallback
        // for instant fast mode, an ending combat or a room that was already freed.
        await Task.WhenAny(_finished.Task, Cmd.Wait(remaining + margin));
    }

    private void ApplyBloom()
    {
        if (!_impacted) return;

        float bloomSeconds = Mathf.Max(TotalSeconds - DropSeconds, 0.05f);
        float progress = Mathf.Clamp((_elapsed - DropSeconds) / bloomSeconds, 0f, 1f);

        if (_backFlower != null && GodotObject.IsInstanceValid(_backFlower))
        {
            _backFlower.SetProgress(progress);
        }

        if (_frontFlower != null && GodotObject.IsInstanceValid(_frontFlower))
        {
            _frontFlower.SetProgress(progress);
        }
    }

    /// <summary>Middle and height of the caster's model bounds.</summary>
    private bool TryMeasure(out Vector2 center, out float height)
    {
        var node = _caster?.GetCreatureNode();
        if (node == null || !GodotObject.IsInstanceValid(node))
        {
            center = default;
            height = 0f;
            return false;
        }

        center = node.VfxSpawnPosition;
        height = Mathf.Max(node.Hitbox.Size.Y, 120f);
        return true;
    }

    private void Finish()
    {
        if (_freed) return;
        _freed = true;
        SetProcess(false);
        _finished.TrySetResult();

        // The back layer is not a child of this node, so it has to go explicitly.
        if (_backFlower != null && GodotObject.IsInstanceValid(_backFlower))
        {
            _backFlower.QueueFreeSafely();
        }
        _backFlower = null;
        _frontFlower = null;
        _drop = null;

        this.QueueFreeSafely();
    }
}
