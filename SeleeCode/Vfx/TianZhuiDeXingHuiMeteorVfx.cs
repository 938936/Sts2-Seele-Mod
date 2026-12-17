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
/// One red meteor of 「天坠的星辉」: spawns to the upper-left of the target, falls onto it over
/// <see cref="FallSeconds"/> (0.33s) and plays the card's sound once on spawn. The card calls
/// <see cref="Impact"/> on the damage frame (after <c>Cmd.Wait(FallSeconds)</c>), so the flash and
/// the damage land together.
/// </summary>
public partial class TianZhuiDeXingHuiMeteorVfx : Node2D
{
    private const string MeteorPath = MainFile.ResPath + "/images/scenes/vfx/tian_zhui_de_xing_hui_meteor.png";

    /// <summary>Fall time from spawn to impact.</summary>
    public const float FallSeconds = 0.33f;

    /// <summary>Fixed on-screen width of the meteor (independent of the target's size).</summary>
    private const float MeteorWidth = 360f;

    /// <summary>Fixed upper-left to target travel distance (independent of the target's size).</summary>
    private const float FallDistance = 420f;

    /// <summary>Reference size passed to the impact VFX so flashes/sparks stay identical for all targets.</summary>
    private const float ImpactReferenceSize = 260f;

    /// <summary>How long the meteor fades after it lands.</summary>
    private const float FadeSeconds = 0.16f;

    private const float MaxLifetimeSeconds = 20f;

    private Creature? _target;
    private Vector2 _hitPoint;

    private Sprite2D? _meteor;
    private Tween? _fallTween;
    private bool _impacted;
    private bool _aborted;
    private double _life;

    public static TianZhuiDeXingHuiMeteorVfx? Create(Creature target)
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var targetNode = target.GetCreatureNode();
        if (targetNode == null) return null;

        var meteor = new TianZhuiDeXingHuiMeteorVfx
        {
            _target = target,
            _hitPoint = targetNode.VfxSpawnPosition,
        };
        room.CombatVfxContainer.AddChildSafely(meteor);
        SeleeAudio.PlayTianZhuiDeXingHui();
        return meteor;
    }

    public override void _Ready()
    {
        if (_impacted || _aborted)
        {
            this.QueueFreeSafely();
            return;
        }

        var texture = ResourceLoader.Load<Texture2D>(MeteorPath, null, ResourceLoader.CacheMode.Reuse);
        if (texture == null)
        {
            MainFile.Logger.Warn("Missing meteor VFX texture: " + MeteorPath);
        }
        else
        {
            _meteor = new Sprite2D
            {
                Texture = texture,
                Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
                Modulate = new Color(1f, 1f, 1f, 0f),
            };
            AddChild(_meteor);
        }

        // Fall direction is down-right; the spawn point is to the target's upper-left.
        Vector2 travel = new Vector2(1f, 1f).Normalized();
        Vector2 startGlobal = _hitPoint - travel * FallDistance;
        GlobalPosition = startGlobal;

        if (_meteor == null)
        {
            // No texture (missing import): still let the card's timing work, then disappear.
            return;
        }

        float targetScale = MeteorWidth / texture!.GetWidth();
        _meteor.Scale = Vector2.One * targetScale * 0.78f;

        _fallTween = CreateTween();
        _fallTween.SetParallel(true);
        // Tween the global position directly: CombatVfxContainer is a Control, so mixing parent
        // local space with the creature's global VfxSpawnPosition would skew the path.
        _fallTween.TweenProperty(this, "global_position", _hitPoint, FallSeconds)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        _fallTween.TweenProperty(_meteor, "scale", Vector2.One * targetScale, FallSeconds)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        _fallTween.TweenProperty(_meteor, "modulate:a", 1f, 0.07f);
    }

    public override void _Process(double delta)
    {
        _life += delta;
        if (_life > MaxLifetimeSeconds)
        {
            this.QueueFreeSafely();
        }
    }

    /// <summary>Lands on the target: spawns the red impact flash and fades the meteor out.</summary>
    public void Impact()
    {
        if (!GodotObject.IsInstanceValid(this) || _impacted || _aborted) return;
        _impacted = true;

        var targetNode = _target?.GetCreatureNode();
        Vector2 point = targetNode != null ? targetNode.VfxSpawnPosition : _hitPoint;
        GlobalPosition = point;

        var parent = GetParent();
        if (parent != null)
        {
            parent.AddChildSafely(TianZhuiDeXingHuiImpactVfx.Create(point, ImpactReferenceSize));
        }

        _fallTween?.Kill();
        _fallTween = null;

        if (_meteor != null && GodotObject.IsInstanceValid(_meteor))
        {
            _meteor.Position = Vector2.Zero;
            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(_meteor, "modulate:a", 0f, FadeSeconds);
            tween.TweenProperty(_meteor, "scale", _meteor.Scale * 1.3f, FadeSeconds)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.Chain().TweenCallback(Callable.From(() => this.QueueFreeSafely()));
        }
        else
        {
            var tween = CreateTween();
            tween.TweenInterval(FadeSeconds);
            tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
        }
    }

    /// <summary>Interrupted before landing (card play aborted): remove the meteor with no flash.</summary>
    public void Abort()
    {
        if (!GodotObject.IsInstanceValid(this) || _impacted || _aborted) return;
        _aborted = true;
        _fallTween?.Kill();
        _fallTween = null;
        this.QueueFreeSafely();
    }
}
