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
/// Director for 「飞漾涤痕」: a small cyan ripple gathers at the caster's hand, then each of the
/// card's three hits materialises a luminous water-crescent slash directly on the target (no
/// projectile and no flight trail). The three hits use different slash angles: down-right,
/// up-right, then a wider horizontal purifying slash. Each slash sweeps into place over
/// <see cref="StrikeSeconds"/>; the impact flash, wave echo, ripples, droplets, hit sound and
/// damage all land on that same hit frame. The third hit is the finisher, with a larger burst and
/// an extra finishing crash.
///
/// The director lives on the combat room's VFX container, so an interrupted play (combat ends, the
/// room is replaced) takes the slashes, the impact bursts and the sound down with it.
/// <see cref="Complete"/> and <see cref="Abort"/> are the explicit paths used by the card's
/// <c>finally</c> block.
/// </summary>
public partial class FeiYangDiHenPresentation : Node
{
    private const string GlowPath = MainFile.ResPath + "/images/scenes/vfx/soft_glow.png";

    /// <summary>Brief gather at the caster's hand before the first slash is struck.</summary>
    public const float CastSeconds = 0.14f;

    /// <summary>Time a direct slash takes to sweep into place before its hit frame.</summary>
    public const float StrikeSeconds = FeiYangDiHenSlashVfx.StrikeSeconds;

    /// <summary>How long the last hit's burst keeps playing after the damage lands.</summary>
    public const float AfterglowSeconds = 0.34f;

    /// <summary>Safety net: never keep the node (and its audio) alive for longer than this.</summary>
    private const double MaxLifetimeSeconds = 20d;

    private const int RingSegments = 44;

    private Creature? _target;
    private Vector2 _origin;
    private Vector2 _targetPoint;

    private FeiYangDiHenSlashVfx? _slash;
    private AudioStreamPlayer? _castSfx;

    private bool _strikeActive;
    private bool _hitLanded;
    private bool _finished;
    private int _strikeIndex;
    private int _activeIndex;
    private bool _activeFinisher;
    private double _life;

    /// <summary>
    /// Starts the presentation at the caster's right hand. Returns null outside a live combat
    /// (test mode, solver simulation, missing room or caster node).
    /// </summary>
    public static FeiYangDiHenPresentation? Create(Creature caster, Creature target)
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var casterNode = caster.GetCreatureNode();
        var targetNode = target.GetCreatureNode();
        if (casterNode == null || targetNode == null) return null;

        // Right-hand side, slightly above the middle of the caster's own model bounds.
        var bounds = casterNode.Hitbox;
        Vector2 origin = bounds.Size.X > 1f && bounds.Size.Y > 1f
            ? new Vector2(
                bounds.GlobalPosition.X + bounds.Size.X * 0.78f,
                bounds.GlobalPosition.Y + bounds.Size.Y * 0.44f)
            : casterNode.VfxSpawnPosition;

        Vector2 targetPoint = targetNode.VfxSpawnPosition;
        var presentation = new FeiYangDiHenPresentation
        {
            _target = target,
            _origin = origin,
            _targetPoint = targetPoint,
        };
        room.CombatVfxContainer.AddChildSafely(presentation);
        return presentation;
    }

    public override void _Ready()
    {
        // Aborted / settled before the node entered the tree (deferred add + instant fast mode).
        if (_finished)
        {
            this.QueueFreeSafely();
            return;
        }

        BuildCastGlow();
        _castSfx = SeleeAudio.PlayFeiYangCast();

        if (_strikeActive && _slash == null)
        {
            StartActiveStrike();
        }
    }

    public override void _ExitTree()
    {
        SeleeAudio.StopSfx(_castSfx);
        _castSfx = null;
    }

    /// <summary>
    /// Blocks until the opening hand-ripple gather is over. Uses the game's own <c>Cmd.Wait</c> so
    /// the player's fast-mode setting (including the "instant" mode used for quick testing) keeps
    /// working exactly as it does for vanilla cards.
    /// </summary>
    public async Task WaitCastAsync()
    {
        await Cmd.Wait(CastSeconds);
    }

    /// <summary>
    /// Blocks until the current direct slash reaches its hit frame. Called once per hit from the
    /// attack's <c>BeforeDamage</c>; <see cref="Impact"/> runs right after so the hit lands with the
    /// damage. Total per-hit pace is the 0.12s attack animation plus this 0.09s = 0.21s, which is
    /// 75% of the previous 0.12s + 0.16s flying-wave pace.
    /// </summary>
    public async Task WaitStrikeAsync()
    {
        await Cmd.Wait(StrikeSeconds);
    }

    /// <summary>Blocks for the final burst's afterglow so the card play ends with the show.</summary>
    public async Task WaitAfterglowAsync()
    {
        await Cmd.Wait(AfterglowSeconds);
    }

    /// <summary>
    /// Configures and materialises the next slash directly on <paramref name="target"/>. Called
    /// once per hit from the attack's <c>WithHitVfxNode</c> callback, before that hit's
    /// <c>BeforeDamage</c>.
    /// </summary>
    public void BeginStrike(Creature target)
    {
        if (_finished) return;

        var targetNode = target.GetCreatureNode();
        Vector2 point = targetNode != null ? targetNode.VfxSpawnPosition : _targetPoint;

        int index = _strikeIndex++;
        _target = target;
        _targetPoint = point;
        _activeIndex = index;
        _activeFinisher = index >= 2;
        _strikeActive = true;

        if (IsInsideTree())
        {
            StartActiveStrike();
        }
    }

    private void StartActiveStrike()
    {
        if (!IsInsideTree() || _finished || !_strikeActive) return;

        if (_slash != null && GodotObject.IsInstanceValid(_slash))
        {
            _slash.QueueFreeSafely();
        }

        _slash = FeiYangDiHenSlashVfx.Create(_targetPoint, _activeIndex, _activeFinisher);
        AddChild(_slash);
    }

    public override void _Process(double delta)
    {
        _life += delta;
        if (_life > MaxLifetimeSeconds)
        {
            Finish();
        }
    }

    /// <summary>
    /// The current slash reached its hit frame: hand the crescent over to the impact burst at the
    /// target's current centre and play the hit sound (plus the finishing crash on hit 3) on the
    /// damage frame. Idempotent per hit.
    /// </summary>
    public void Impact()
    {
        if (_finished || !_strikeActive) return;
        _strikeActive = false;
        _hitLanded = true;

        // Instant fast mode settled the card before the node entered the tree: skip the show.
        if (!IsInsideTree())
        {
            Finish();
            return;
        }

        var targetNode = _target?.GetCreatureNode();
        Vector2 point = targetNode != null ? targetNode.VfxSpawnPosition : _targetPoint;
        _targetPoint = point;

        if (_slash != null && GodotObject.IsInstanceValid(_slash))
        {
            _slash.Arrive(point);
        }
        _slash = null;

        this.AddChildSafely(FeiYangDiHenImpactVfx.Create(point, _activeIndex, _activeFinisher));
        SeleeAudio.PlayFeiYangHit(_activeIndex, _activeFinisher);
    }

    /// <summary>
    /// Called from the card's <c>finally</c>: after the last hit landed, let the bursts dissolve;
    /// if the play was interrupted before a slash landed, abort instead so nothing is left behind.
    /// </summary>
    public void Complete()
    {
        if (!GodotObject.IsInstanceValid(this) || _finished) return;

        if (_strikeActive || !_hitLanded)
        {
            Abort();
            return;
        }

        _finished = true;
        SetProcess(false);
        SeleeAudio.StopSfx(_castSfx);
        _castSfx = null;

        FreeAfter(AfterglowSeconds + 0.55f);
    }

    /// <summary>Interrupted before a slash landed: cut the cast sound and drop the slash quickly.</summary>
    public void Abort()
    {
        if (!GodotObject.IsInstanceValid(this) || _finished) return;
        _finished = true;
        _strikeActive = false;
        SetProcess(false);

        SeleeAudio.StopSfx(_castSfx);
        _castSfx = null;

        if (_slash != null && GodotObject.IsInstanceValid(_slash))
        {
            _slash.Dissolve(0.10f);
        }
        _slash = null;

        FreeAfter(0.14f);
    }

    private void Finish()
    {
        if (_finished) return;
        _finished = true;
        _strikeActive = false;
        SetProcess(false);

        SeleeAudio.StopSfx(_castSfx);
        _castSfx = null;

        if (_slash != null && GodotObject.IsInstanceValid(_slash))
        {
            _slash.QueueFreeSafely();
        }
        _slash = null;

        this.QueueFreeSafely();
    }

    private void FreeAfter(float seconds)
    {
        if (!GodotObject.IsInstanceValid(this)) return;
        if (!IsInsideTree())
        {
            // Deferred add + instant mode can finish the whole card before the node enters the tree.
            this.QueueFreeSafely();
            return;
        }

        var tween = CreateTween();
        tween.TweenInterval(seconds);
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    /// <summary>
    /// Small opening gather at the caster's hand: a cyan glow and two ripple rings expanding from
    /// the palm, echoing the ripples that will wash over the target.
    /// </summary>
    private void BuildCastGlow()
    {
        var root = new Node2D();
        AddChild(root);
        root.GlobalPosition = _origin;

        var texture = LoadTexture(GlowPath);
        if (texture != null)
        {
            float scale = 540f / texture.GetWidth();
            var glow = new Sprite2D
            {
                Texture = texture,
                Material = Additive(),
                Modulate = new Color(0.34f, 0.76f, 1f, 0f),
                Scale = Vector2.One * scale * 0.32f,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            root.AddChild(glow);

            var tween = root.CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(glow, "scale", Vector2.One * scale, 0.36f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(glow, "modulate:a", 0.30f, 0.06f);
            tween.TweenProperty(glow, "modulate:a", 0f, 0.28f).SetDelay(0.08f);
        }

        AddCastRing(root, 76f, 28f, 3.6f, new Color(0.76f, 0.94f, 1f, 1f), 0.24f, 1.72f, 0f, 0.36f, 0.72f);
        AddCastRing(root, 76f, 28f, 2.8f, new Color(0.44f, 0.80f, 1f, 1f), 0.22f, 1.44f, 0.04f, 0.32f, 0.56f);

        var cleanup = root.CreateTween();
        cleanup.TweenInterval(0.46f);
        cleanup.TweenCallback(Callable.From(() => root.QueueFreeSafely()));
    }

    private static void AddCastRing(Node2D root, float radiusX, float radiusY, float width, Color color, float fromScale, float toScale, float delay, float duration, float peakAlpha)
    {
        var points = new Vector2[RingSegments];
        for (int i = 0; i < RingSegments; i++)
        {
            float angle = Mathf.Tau * i / RingSegments;
            points[i] = new Vector2(Mathf.Cos(angle) * radiusX, Mathf.Sin(angle) * radiusY);
        }

        var ring = new Line2D
        {
            Points = points,
            Closed = true,
            Width = width,
            DefaultColor = color,
            Material = Additive(),
            Scale = Vector2.One * fromScale,
            Modulate = new Color(1f, 1f, 1f, 0f),
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
        };
        root.AddChild(ring);

        var tween = root.CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(ring, "scale", Vector2.One * toScale, duration)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(ring, "modulate:a", peakAlpha, 0.05f).SetDelay(delay);
        tween.TweenProperty(ring, "modulate:a", 0f, duration - 0.06f).SetDelay(delay + 0.06f);
    }

    private static CanvasItemMaterial Additive()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    private static Texture2D? LoadTexture(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("Missing FeiYangDiHen cast VFX texture: " + path);
            return null;
        }

        return ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
    }
}
