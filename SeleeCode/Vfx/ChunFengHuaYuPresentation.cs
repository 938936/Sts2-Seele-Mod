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
/// Director for 「春风化雨」: a luminous spring-wind ribbon sweeps around the caster, cyan rain
/// falls from above and leaves drift upward. After <see cref="ImpactSeconds"/> the staff's blessing
/// lands — a halo ring and rain ripples spread, fresh sprouts grow at her feet and the chime plays.
/// The card grants its Block and Ring Energy on that same frame and waits for the full
/// <see cref="TotalSeconds"/> run to finish.
///
/// The director lives on the combat room's VFX containers, so an interrupted play (combat ends,
/// the room is replaced) takes the wind, the rain and the sound with it. <see cref="Abort"/> is the
/// explicit path used by the card's <c>finally</c> block.
/// </summary>
public partial class ChunFengHuaYuPresentation : Node2D
{
    /// <summary>How long the breeze builds before the blessing lands (Block / Ring Energy frame).</summary>
    public const float ImpactSeconds = 0.55f;

    /// <summary>Whole performance length in seconds.</summary>
    public const float TotalSeconds = 1.6f;

    /// <summary>Extra time the director stays alive so the last particles fade naturally.</summary>
    private const float TailSeconds = 0.35f;

    /// <summary>Safety net: never keep the node (and its audio) alive for longer than this.</summary>
    private const double MaxLifetimeSeconds = 20d;

    /// <summary>Fixed effect sizes: the wind does not grow or shrink with anything on the field.</summary>
    private const float BackRibbonHeight = 620f;
    private const float FrontRibbonHeight = 430f;
    private const float BackGlowWidth = 820f;

    /// <summary>Rain starts this far above the caster's centre.</summary>
    private const float RainTopAboveCenter = 310f;

    private const string WindPath = MainFile.ResPath + "/images/scenes/vfx/chun_feng_wind.png";
    private const string WindBloomPath = MainFile.ResPath + "/images/scenes/vfx/chun_feng_wind_bloom.png";
    private const string GlowPath = MainFile.ResPath + "/images/scenes/vfx/soft_glow.png";
    private const string DropPath = MainFile.ResPath + "/images/scenes/vfx/chun_feng_drop.png";
    private const string LeafPath = MainFile.ResPath + "/images/scenes/vfx/chun_feng_leaf.png";

    private Vector2 _center;
    private Vector2 _feet;

    private Node2D? _backRoot;
    private AudioStreamPlayer? _windSfx;

    private readonly TaskCompletionSource _finished = new();
    private float _elapsed;
    private bool _impacted;
    private bool _completed;
    private bool _freed;

    public static ChunFengHuaYuPresentation? Create(Creature caster)
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var casterNode = caster.GetCreatureNode();
        if (casterNode == null) return null;

        var center = casterNode.VfxSpawnPosition;
        float height = Mathf.Max(casterNode.Hitbox.Size.Y, 120f);

        var presentation = new ChunFengHuaYuPresentation
        {
            _center = center,
            // Same feet anchor the other self-cast effects use: centre + half the model height.
            _feet = center + new Vector2(0f, height * 0.5f - 6f),
            // Played here, not in _Ready: the breeze belongs to the card play, whatever the fast mode.
            _windSfx = SeleeAudio.PlayChunFengWind(),
        };
        room.CombatVfxContainer.AddChildSafely(presentation);
        return presentation;
    }

    public override void _Ready()
    {
        // Settled (or aborted) before the node entered the tree: never start the show.
        if (_freed || _impacted)
        {
            this.QueueFreeSafely();
            return;
        }

        GlobalPosition = _center;

        BuildBackRibbon();
        BuildFrontRibbon();
        BuildRain();
        BuildLeaves();
    }

    public override void _Process(double delta)
    {
        if (_freed) return;

        _elapsed += (float)delta;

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

    /// <summary>Blocks until the blessing lands, using the game's own <c>Cmd.Wait</c>.</summary>
    public async Task WaitBreezeAsync()
    {
        await Cmd.Wait(ImpactSeconds);
    }

    /// <summary>
    /// Blocks until the whole run is over. The director's own clock ends the wait; <c>Cmd.Wait</c>
    /// is the fallback for instant fast mode (including the solver's instant deployment), an
    /// ending combat or a room that was already freed.
    /// </summary>
    public async Task WaitFinishAsync()
    {
        float remaining = TotalSeconds - _elapsed;
        if (remaining <= 0f) return;

        await Task.WhenAny(_finished.Task, Cmd.Wait(remaining + 0.08f));
    }

    /// <summary>
    /// The breeze reaches its peak: halo ring, rain ripples, growing sprouts, sparkles and the
    /// blessing chime all start on this frame, together with the card's Block and Ring Energy.
    /// Idempotent.
    /// </summary>
    public void Impact()
    {
        if (_impacted || _freed) return;
        _impacted = true;

        SeleeAudio.PlayChunFengBless();

        if (!IsInsideTree())
        {
            // Instant fast mode settled the card before the node entered the tree.
            this.QueueFreeSafely();
            return;
        }

        this.AddChildSafely(ChunFengHuaYuImpactVfx.Create(_center, _feet));
    }

    /// <summary>
    /// Called from the card's <c>finally</c>: an interrupted play leaves no wind, rain or sound
    /// behind. After a completed run this is a no-op, because the last particles are still fading.
    /// </summary>
    public void Abort()
    {
        if (!GodotObject.IsInstanceValid(this) || _freed) return;
        if (_completed) return;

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

        if (_windSfx != null)
        {
            SeleeAudio.StopSfx(_windSfx);
            _windSfx = null;
        }

        // The back ribbon lives on the room's back container, not under this node.
        if (_backRoot != null && GodotObject.IsInstanceValid(_backRoot))
        {
            _backRoot.QueueFreeSafely();
        }
        _backRoot = null;

        this.QueueFreeSafely();
    }

    /// <summary>
    /// The large ribbon behind the caster, on <see cref="NCombatRoom.BackCombatVfxContainer"/> so
    /// the caster stays crisp in front of the light. It unfurls from the lower left, sweeps across
    /// behind her and dissolves as the run ends.
    /// </summary>
    private void BuildBackRibbon()
    {
        var room = NCombatRoom.Instance;
        var texture = LoadTexture(WindPath);
        var bloomTexture = LoadTexture(WindBloomPath);
        if (room == null || texture == null || bloomTexture == null) return;

        var root = new Node2D();

        var glowTexture = LoadTexture(GlowPath);
        if (glowTexture != null)
        {
            float glowScale = BackGlowWidth / glowTexture.GetWidth();
            var glow = new Sprite2D
            {
                Texture = glowTexture,
                Material = AdditiveMaterial(),
                Modulate = new Color(0.50f, 1.0f, 0.72f, 0f),
                Scale = Vector2.One * glowScale * 0.45f,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            root.AddChild(glow);

            var glowTween = root.CreateTween();
            glowTween.SetParallel(true);
            glowTween.TweenProperty(glow, "scale", Vector2.One * glowScale, 0.60f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            glowTween.TweenProperty(glow, "modulate:a", 0.24f, 0.26f);
            glowTween.TweenProperty(glow, "modulate:a", 0f, 0.70f).SetDelay(0.85f);
        }

        float scale = BackRibbonHeight / texture.GetHeight();

        var bloom = new Sprite2D
        {
            Texture = bloomTexture,
            Material = AdditiveMaterial(),
            Modulate = new Color(0.78f, 1.0f, 0.88f, 0f),
            Scale = Vector2.One * scale * 1.05f * 0.58f,
            Position = new Vector2(-58f, 38f),
            Rotation = -0.55f,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        root.AddChild(bloom);

        var ribbon = new Sprite2D
        {
            Texture = texture,
            Material = AdditiveMaterial(),
            Modulate = new Color(1f, 1f, 1f, 0f),
            Scale = Vector2.One * scale * 0.55f,
            Position = new Vector2(-58f, 38f),
            Rotation = -0.55f,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        root.AddChild(ribbon);

        room.BackCombatVfxContainer.AddChildSafely(root);
        root.GlobalPosition = _center;
        _backRoot = root;

        var bloomTween = root.CreateTween();
        bloomTween.SetParallel(true);
        bloomTween.TweenProperty(bloom, "modulate:a", 0.18f, 0.28f);
        bloomTween.TweenProperty(bloom, "modulate:a", 0f, 0.55f).SetDelay(0.98f);
        bloomTween.TweenProperty(bloom, "scale", Vector2.One * scale * 1.05f, 0.75f)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        bloomTween.TweenProperty(bloom, "rotation", 0.24f, 1.0f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        bloomTween.TweenProperty(bloom, "position", new Vector2(32f, -20f), 1.0f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);

        var tween = root.CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(ribbon, "modulate:a", 0.52f, 0.26f);
        tween.TweenProperty(ribbon, "modulate:a", 0f, 0.55f).SetDelay(1.0f);
        tween.TweenProperty(ribbon, "scale", Vector2.One * scale, 0.72f)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(ribbon, "rotation", 0.24f, 1.0f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(ribbon, "position", new Vector2(32f, -20f), 1.0f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
    }

    /// <summary>
    /// A smaller mirrored ribbon in front of the caster, sweeping the other way across her legs so
    /// the breeze visibly wraps around her instead of only passing behind.
    /// </summary>
    private void BuildFrontRibbon()
    {
        var texture = LoadTexture(WindPath);
        var bloomTexture = LoadTexture(WindBloomPath);
        if (texture == null || bloomTexture == null) return;

        float scale = FrontRibbonHeight / texture.GetHeight();

        var bloom = new Sprite2D
        {
            Texture = bloomTexture,
            Material = AdditiveMaterial(),
            FlipH = true,
            Modulate = new Color(0.78f, 1.0f, 0.88f, 0f),
            Scale = Vector2.One * scale * 1.05f * 0.52f,
            Position = new Vector2(60f, 24f),
            Rotation = 0.58f,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(bloom);

        var ribbon = new Sprite2D
        {
            Texture = texture,
            Material = AdditiveMaterial(),
            FlipH = true,
            Modulate = new Color(1f, 1f, 1f, 0f),
            Scale = Vector2.One * scale * 0.52f,
            Position = new Vector2(60f, 24f),
            Rotation = 0.58f,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(ribbon);

        var bloomTween = CreateTween();
        bloomTween.SetParallel(true);
        bloomTween.TweenProperty(bloom, "modulate:a", 0.10f, 0.30f);
        bloomTween.TweenProperty(bloom, "modulate:a", 0f, 0.50f).SetDelay(1.0f);
        bloomTween.TweenProperty(bloom, "scale", Vector2.One * scale * 1.05f, 0.80f)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        bloomTween.TweenProperty(bloom, "rotation", -0.16f, 1.05f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        bloomTween.TweenProperty(bloom, "position", new Vector2(-34f, -12f), 1.05f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(ribbon, "modulate:a", 0.24f, 0.28f);
        tween.TweenProperty(ribbon, "modulate:a", 0f, 0.50f).SetDelay(1.0f);
        tween.TweenProperty(ribbon, "scale", Vector2.One * scale, 0.80f)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(ribbon, "rotation", -0.16f, 1.05f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(ribbon, "position", new Vector2(-34f, -12f), 1.05f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
    }

    /// <summary>Cyan raindrops falling from above the caster, fading out as the run ends.</summary>
    private void BuildRain()
    {
        var texture = LoadTexture(DropPath);
        if (texture == null) return;

        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0.78f, 0.97f, 1f, 0f));
        gradient.AddPoint(0.12f, new Color(0.92f, 0.99f, 1f, 0.95f));
        gradient.AddPoint(0.75f, new Color(0.72f, 0.95f, 1f, 0.85f));
        gradient.SetColor(1, new Color(0.62f, 0.92f, 1f, 0f));

        AddChild(new CpuParticles2D
        {
            Texture = texture,
            Position = new Vector2(0f, -RainTopAboveCenter),
            Emitting = true,
            OneShot = true,
            Explosiveness = 0.18f,
            Amount = 24,
            Lifetime = 0.85f,
            LocalCoords = true,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle,
            EmissionRectExtents = new Vector2(235f, 10f),
            Direction = new Vector2(0.08f, 1f),
            Spread = 8f,
            Gravity = new Vector2(18f, 220f),
            InitialVelocityMin = 270f,
            InitialVelocityMax = 350f,
            AngularVelocityMin = -10f,
            AngularVelocityMax = 10f,
            ScaleAmountMin = 0.26f,
            ScaleAmountMax = 0.42f,
            ColorRamp = gradient,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        });
    }

    /// <summary>Small green leaves lifted and carried up-right by the spring breeze.</summary>
    private void BuildLeaves()
    {
        var texture = LoadTexture(LeafPath);
        if (texture == null) return;

        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0.85f, 1f, 0.72f, 0f));
        gradient.AddPoint(0.16f, new Color(0.92f, 1f, 0.80f, 0.92f));
        gradient.AddPoint(0.72f, new Color(0.74f, 0.96f, 0.66f, 0.80f));
        gradient.SetColor(1, new Color(0.62f, 0.92f, 0.62f, 0f));

        AddChild(new CpuParticles2D
        {
            Texture = texture,
            Position = new Vector2(0f, 46f),
            Emitting = true,
            OneShot = true,
            Explosiveness = 0.35f,
            Amount = 12,
            Lifetime = 1.25f,
            LocalCoords = true,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 160f,
            Direction = new Vector2(0.35f, -1f),
            Spread = 70f,
            Gravity = new Vector2(-12f, -20f),
            InitialVelocityMin = 50f,
            InitialVelocityMax = 150f,
            DampingMin = 15f,
            DampingMax = 45f,
            AngularVelocityMin = -130f,
            AngularVelocityMax = 130f,
            ScaleAmountMin = 0.24f,
            ScaleAmountMax = 0.42f,
            ColorRamp = gradient,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        });
    }

    private static Texture2D? LoadTexture(string path)
    {
        var texture = ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
        if (texture == null)
        {
            MainFile.Logger.Warn("春风化雨特效缺少贴图 " + path);
        }

        return texture;
    }

    private static CanvasItemMaterial AdditiveMaterial()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }
}
