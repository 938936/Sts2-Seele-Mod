using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// One direct slash of 「飞漾涤痕」, materialised right on the target (no projectile, no flight
/// trail). Three hits use three different slash angles: a downward diagonal cut, an upward
/// diagonal cut and a wider horizontal purifying slash. The slash sweeps into place over
/// <see cref="StrikeSeconds"/>; <see cref="Arrive"/> then hands the hit point over to the impact
/// burst while the crescent fades out.
/// </summary>
public partial class FeiYangDiHenSlashVfx : Node2D
{
    private const string WavePath = MainFile.ResPath + "/images/scenes/vfx/fei_yang_wave.png";
    private const string WaveBloomPath = MainFile.ResPath + "/images/scenes/vfx/fei_yang_wave_bloom.png";

    /// <summary>
    /// Hold between the attacker's swing and the hit frame. The old flying wave added 0.16s after
    /// the 0.12s attack animation (0.28s per hit); 75% of that is 0.21s, so the direct slash keeps
    /// 0.09s after the same 0.12s attack animation.
    /// </summary>
    public const float StrikeSeconds = 0.09f;

    /// <summary>Fixed on-screen widths; never derived from the target's hitbox.</summary>
    private const float SlashWidth = 600f;
    private const float FinisherSlashWidth = 820f;

    /// <summary>Final rotation per hit: down-right, up-right and a flat finishing sweep.</summary>
    private const float FirstSlashRotation = 0.42f;
    private const float SecondSlashRotation = -0.42f;
    private const float FinisherSlashRotation = 0.02f;

    private Vector2 _point;
    private int _index;
    private bool _finisher;
    private float _age;
    private float _styleRotation;
    private float _sweepStart;
    private float _baseScale;

    private Node2D? _slashRoot;
    private Sprite2D? _slashCore;
    private Sprite2D? _slashBloom;

    private bool _arrived;
    private bool _dissolving;
    private bool _autoFading;

    public static FeiYangDiHenSlashVfx Create(Vector2 point, int index, bool finisher)
    {
        return new FeiYangDiHenSlashVfx
        {
            _point = point,
            _index = index,
            _finisher = finisher,
        };
    }

    public override void _Ready()
    {
        GlobalPosition = _point;

        var texture = LoadTexture(WavePath);
        var bloomTexture = LoadTexture(WaveBloomPath);
        if (texture == null)
        {
            this.QueueFreeSafely();
            return;
        }

        _styleRotation = _finisher
            ? FinisherSlashRotation
            : _index % 2 == 0 ? FirstSlashRotation : SecondSlashRotation;
        // The slash sweeps toward its final angle instead of appearing frozen.
        _sweepStart = _styleRotation + (_finisher ? 0.14f : _index % 2 == 0 ? -0.26f : 0.26f);

        float targetWidth = _finisher ? FinisherSlashWidth : SlashWidth;
        _baseScale = targetWidth / texture.GetWidth();

        _slashRoot = new Node2D();
        AddChild(_slashRoot);

        if (bloomTexture != null)
        {
            _slashBloom = new Sprite2D
            {
                Texture = bloomTexture,
                Material = Additive(),
                Modulate = new Color(0.26f, 0.68f, 1f, 0f),
                Scale = Vector2.One * _baseScale * 1.04f,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            _slashRoot.AddChild(_slashBloom);
        }

        _slashCore = new Sprite2D
        {
            Texture = texture,
            Material = Additive(),
            Modulate = new Color(0.82f, 0.96f, 1f, 0f),
            Scale = Vector2.One * _baseScale,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        _slashRoot.AddChild(_slashCore);

        UpdatePose(0f);
    }

    public override void _Process(double delta)
    {
        if (_arrived || _dissolving) return;

        _age += (float)delta;
        UpdatePose(_age);

        if (_age > StrikeSeconds + 0.16f && !_autoFading)
        {
            // Safety net: the card always calls Arrive on the hit frame, but never leave a stray slash.
            _autoFading = true;
            var tween = CreateTween();
            tween.TweenProperty(this, "modulate:a", 0f, 0.10f);
            tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
        }
    }

    private void UpdatePose(float age)
    {
        float t = Mathf.Clamp(age / StrikeSeconds, 0f, 1f);
        // Fast sweep that settles at the hit frame.
        float eased = 1f - (1f - t) * (1f - t);
        float alpha = Mathf.Clamp(age / 0.035f, 0f, 1f);

        if (_slashRoot != null)
        {
            _slashRoot.Rotation = Mathf.Lerp(_sweepStart, _styleRotation, eased);
            float grow = Mathf.Lerp(0.72f, 1.06f, eased);
            _slashRoot.Scale = new Vector2(grow, grow * Mathf.Lerp(0.90f, 1.0f, eased));
        }

        if (_slashCore != null)
        {
            _slashCore.Modulate = new Color(0.82f, 0.96f, 1f, alpha * 0.96f);
        }

        if (_slashBloom != null)
        {
            _slashBloom.Modulate = new Color(0.26f, 0.68f, 1f, alpha * 0.52f);
        }
    }

    /// <summary>
    /// The hit frame arrived: snap the slash to the target and fade it into the impact burst's own
    /// wave echo. Idempotent.
    /// </summary>
    public void Arrive(Vector2 point)
    {
        if (_arrived || _dissolving) return;
        _arrived = true;
        SetProcess(false);

        _point = point;
        GlobalPosition = point;
        if (_slashRoot != null)
        {
            _slashRoot.Rotation = _styleRotation;
            _slashRoot.Scale = Vector2.One;
        }
        if (_slashCore != null)
        {
            _slashCore.Modulate = new Color(0.82f, 0.96f, 1f, 0.96f);
        }
        if (_slashBloom != null)
        {
            _slashBloom.Modulate = new Color(0.26f, 0.68f, 1f, 0.52f);
        }

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(this, "modulate:a", 0f, 0.12f);
        tween.TweenProperty(this, "scale", new Vector2(1.10f, 0.88f), 0.12f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.Chain().TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    /// <summary>Interrupted play: drop the slash quickly without waiting for the hit.</summary>
    public void Dissolve(float seconds)
    {
        if (_dissolving) return;
        _dissolving = true;
        SetProcess(false);

        if (!IsInsideTree())
        {
            this.QueueFreeSafely();
            return;
        }

        var tween = CreateTween();
        tween.TweenProperty(this, "modulate:a", 0f, Mathf.Max(seconds, 0.02f));
        tween.TweenCallback(Callable.From(() => this.QueueFreeSafely()));
    }

    private static CanvasItemMaterial Additive()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    private static Texture2D? LoadTexture(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("Missing FeiYangDiHen slash VFX texture: " + path);
            return null;
        }

        return ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
    }
}
