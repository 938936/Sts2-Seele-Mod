using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// One wave of the 「暗影洪流」 double torrent. The first wave is crimson and sweeps left to right
/// (texture flipped so the white-hot tip leads); the second is the violet-tinted variant sweeping
/// right to left. The wave slides into place over <see cref="SweepSeconds"/>; on <see cref="Impact"/>
/// it punches, flashes, draws a wide four-layer cut streak across the enemy row and throws crimson
/// sparks and small hearts, then dissolves over <see cref="ImpactLifetimeSeconds"/>.
///
/// The width spans the enemy group (never the caster or a single enemy's hitbox), while the flash
/// and hearts keep fixed sizes. The node is a child of the presentation director, so an interrupted
/// play frees it together with the director.
/// </summary>
public partial class AnYingHongLiuWaveVfx : Node2D
{
    /// <summary>Time the wave takes to slide from its entry offset to the enemy row before impact.</summary>
    public const float SweepSeconds = 0.18f;

    private const float HoldSeconds = 0.07f;
    private const float FadeSeconds = 0.42f;
    public const float ImpactLifetimeSeconds = HoldSeconds + FadeSeconds + 0.10f;

    private const float EntryOffset = 300f;
    private const float FlashWidth = 520f;

    private sealed class ImpactHeart
    {
        public Sprite2D Sprite = null!;
        public Vector2 Start;
        public Vector2 Velocity;
        public float Size;
        public float Delay;
        public float Phase;
        public Color Tint;
    }

    private Vector2 _center;
    private Vector2 _basePos;
    private float _targetWidth;
    private bool _rightward;
    private bool _violet;
    private float _startOffset;
    private float _baseScale = 1f;
    private bool _flip;

    private Sprite2D? _bloom;
    private Sprite2D? _body;
    private Sprite2D? _flash;
    private readonly List<Line2D> _cutLines = [];
    private readonly List<ImpactHeart> _hearts = [];

    private float _elapsed;
    private float _impactElapsed;
    private bool _impacted;
    private bool _freed;

    private Color BodyTint => _violet ? new Color(0.97f, 0.86f, 1f) : new Color(1f, 0.92f, 0.94f);
    private Color BloomTint => _violet ? new Color(0.68f, 0.40f, 1f) : new Color(1f, 0.34f, 0.40f);
    private Color FlashTint => _violet ? new Color(0.88f, 0.76f, 1f) : new Color(1f, 0.90f, 0.92f);
    private Color LineTint => _violet ? new Color(0.80f, 0.62f, 1f) : new Color(1f, 0.42f, 0.46f);

    public static AnYingHongLiuWaveVfx Create(Vector2 center, float width, bool rightward, bool violet)
    {
        return new AnYingHongLiuWaveVfx
        {
            _center = center,
            _targetWidth = width,
            _rightward = rightward,
            _violet = violet,
            _startOffset = rightward ? -EntryOffset : EntryOffset,
        };
    }

    public override void _Ready()
    {
        if (_freed)
        {
            this.QueueFreeSafely();
            return;
        }

        GlobalPosition = _center;
        _basePos = _center;
        _flip = _rightward;

        var bodyPath = _violet ? AnYingHongLiuArt.WaveVioletPath : AnYingHongLiuArt.WavePath;
        var bloomPath = _violet ? AnYingHongLiuArt.WaveVioletBloomPath : AnYingHongLiuArt.WaveBloomPath;
        var bodyTexture = AnYingHongLiuArt.Load(bodyPath);
        var bloomTexture = AnYingHongLiuArt.Load(bloomPath);
        var reference = bodyTexture ?? bloomTexture;
        if (reference != null)
        {
            _baseScale = _targetWidth / reference.GetWidth();
        }

        if (bloomTexture != null)
        {
            _bloom = new Sprite2D
            {
                Texture = bloomTexture,
                Material = AnYingHongLiuArt.Additive(),
                FlipH = _flip,
                Scale = Vector2.One * (_baseScale * 1.06f),
                Modulate = new Color(BloomTint.R, BloomTint.G, BloomTint.B, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            AddChild(_bloom);
        }

        if (bodyTexture != null)
        {
            _body = new Sprite2D
            {
                Texture = bodyTexture,
                Material = AnYingHongLiuArt.Additive(),
                FlipH = _flip,
                Scale = Vector2.One * (_baseScale * 0.9f),
                Modulate = new Color(BodyTint.R, BodyTint.G, BodyTint.B, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            AddChild(_body);
        }

        var flashTexture = AnYingHongLiuArt.Load(AnYingHongLiuArt.FlashPath);
        if (flashTexture != null)
        {
            _flash = new Sprite2D
            {
                Texture = flashTexture,
                Material = AnYingHongLiuArt.Additive(),
                Visible = false,
                Rotation = _flip ? -0.24f : 0.24f,
                Modulate = new Color(FlashTint.R, FlashTint.G, FlashTint.B, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(_flash);
        }

        BuildCutLines();
        BuildHearts();
        ApplySweep();
    }

    public override void _ExitTree()
    {
        _freed = true;
    }

    private void BuildCutLines()
    {
        float halfLength = Mathf.Max(_targetWidth * 0.5f - 80f, 360f);
        (float width, float alpha, Color tint)[] specs =
        [
            (26f, 0.16f, LineTint),
            (14f, 0.38f, new Color(1f, 0.34f, 0.42f)),
            (6.5f, 0.80f, _violet ? new Color(0.88f, 0.72f, 1f) : new Color(1f, 0.68f, 0.70f)),
            (2.6f, 1.00f, new Color(1f, 0.96f, 0.96f)),
        ];

        foreach (var spec in specs)
        {
            var line = new Line2D
            {
                Points = [new Vector2(-halfLength, 0f), new Vector2(halfLength, 0f)],
                Width = spec.width,
                DefaultColor = spec.tint,
                Material = AnYingHongLiuArt.Additive(),
                JointMode = Line2D.LineJointMode.Round,
                BeginCapMode = Line2D.LineCapMode.Round,
                EndCapMode = Line2D.LineCapMode.Round,
                Antialiased = true,
                Visible = false,
                Modulate = new Color(1f, 1f, 1f, 0f),
            };
            AddChild(line);
            _cutLines.Add(line);
        }
    }

    private void BuildHearts()
    {
        var texture = AnYingHongLiuArt.Load(AnYingHongLiuArt.HeartPath);
        if (texture == null) return;

        float halfSpan = Mathf.Max(_targetWidth * 0.5f - 190f, 150f);
        (float x, float y, float vx, float vy, float size, float delay, float phase, Color tint)[] specs =
        [
            (-0.70f, 18f, -86f, -96f, 34f, 0.00f, 0.2f, new Color(1f, 0.52f, 0.70f)),
            (-0.36f, -34f, -56f, -122f, 28f, 0.04f, 1.4f, new Color(1f, 0.34f, 0.52f)),
            (0.00f, 30f, 26f, -142f, 40f, 0.02f, 2.6f, new Color(1f, 0.60f, 0.76f)),
            (0.36f, -26f, 62f, -118f, 30f, 0.06f, 3.7f, new Color(1f, 0.36f, 0.54f)),
            (0.70f, 22f, 92f, -92f, 36f, 0.01f, 4.8f, new Color(1f, 0.50f, 0.68f)),
        ];

        foreach (var spec in specs)
        {
            var sprite = new Sprite2D
            {
                Texture = texture,
                Material = AnYingHongLiuArt.Additive(),
                Visible = false,
                Modulate = new Color(spec.tint.R, spec.tint.G, spec.tint.B, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(sprite);
            _hearts.Add(new ImpactHeart
            {
                Sprite = sprite,
                Start = new Vector2(spec.x * halfSpan, spec.y),
                Velocity = new Vector2(spec.vx, spec.vy),
                Size = spec.size,
                Delay = spec.delay,
                Phase = spec.phase,
                Tint = spec.tint,
            });
        }
    }

    /// <summary>The wave reaches the enemy row: punch, flash, cut streak, sparks and hearts. Idempotent.</summary>
    public void Impact()
    {
        if (_freed || _impacted) return;
        _impacted = true;
        _impactElapsed = 0f;
        GlobalPosition = _basePos;

        if (_flash != null) _flash.Visible = true;
        foreach (var line in _cutLines) line.Visible = true;

        AddImpactSparks();
        ApplyImpact();
    }

    public override void _Process(double delta)
    {
        if (_freed) return;

        _elapsed += (float)delta;
        if (!_impacted)
        {
            if (_elapsed > SweepSeconds + 1.5f)
            {
                this.QueueFreeSafely();
                return;
            }
            ApplySweep();
            return;
        }

        _impactElapsed += (float)delta;
        if (_impactElapsed >= ImpactLifetimeSeconds)
        {
            this.QueueFreeSafely();
            return;
        }
        ApplyImpact();
    }

    private void ApplySweep()
    {
        float u = AnYingHongLiuArt.Clamp01(_elapsed / SweepSeconds);
        float eased = AnYingHongLiuArt.EaseOutCubic(u);
        float offset = Mathf.Lerp(_startOffset, 0f, eased);
        GlobalPosition = _basePos + new Vector2(offset, 0f);

        float appear = AnYingHongLiuArt.SmoothStep(u / 0.55f);
        float scale = _baseScale * Mathf.Lerp(0.90f, 1.04f, eased);
        float tilt = Mathf.Lerp(-0.045f, 0.015f, eased) * (_flip ? 1f : -1f);
        ApplyBody(scale, appear, tilt);
    }

    private void ApplyBody(float scale, float alpha, float tilt)
    {
        if (_bloom != null)
        {
            _bloom.Scale = Vector2.One * (scale * 1.06f);
            _bloom.Rotation = tilt;
            _bloom.Modulate = new Color(BloomTint.R, BloomTint.G, BloomTint.B, Mathf.Clamp(alpha * 0.62f, 0f, 1f));
        }

        if (_body != null)
        {
            _body.Scale = Vector2.One * scale;
            _body.Rotation = tilt;
            _body.Modulate = new Color(BodyTint.R, BodyTint.G, BodyTint.B, Mathf.Clamp(alpha, 0f, 1f));
        }
    }

    private void ApplyImpact()
    {
        float ie = _impactElapsed;
        float punch = AnYingHongLiuArt.EaseOutCubic(AnYingHongLiuArt.Clamp01(ie / 0.14f));
        float fade = AnYingHongLiuArt.SmoothStep((ie - HoldSeconds) / FadeSeconds);
        float bodyAlpha = (1f - fade) * (0.90f + 0.10f * Mathf.Exp(-ie * 7f));
        float scale = _baseScale * (1.04f + 0.07f * punch);
        ApplyBody(scale, bodyAlpha, 0.015f * (_flip ? 1f : -1f));

        if (_flash != null)
        {
            float fu = AnYingHongLiuArt.Clamp01(ie / 0.34f);
            float fa = AnYingHongLiuArt.SmoothStep(fu / 0.10f) * (1f - AnYingHongLiuArt.SmoothStep((fu - 0.22f) / 0.78f));
            _flash.Visible = fa > 0.001f;
            float baseFlash = FlashWidth / _flash.Texture!.GetWidth();
            _flash.Scale = Vector2.One * (baseFlash * Mathf.Lerp(0.55f, 1.05f, AnYingHongLiuArt.EaseOutCubic(fu)));
            _flash.Modulate = new Color(FlashTint.R, FlashTint.G, FlashTint.B, Mathf.Clamp(fa * 0.90f, 0f, 1f));
        }

        float lu = AnYingHongLiuArt.Clamp01(ie / 0.34f);
        float lineAlpha = AnYingHongLiuArt.SmoothStep(lu / 0.10f) * (1f - AnYingHongLiuArt.SmoothStep((lu - 0.28f) / 0.72f));
        float lineScale = Mathf.Lerp(0.72f, 1.04f, AnYingHongLiuArt.EaseOutCubic(lu));
        float[] lineAlphas = [0.16f, 0.38f, 0.80f, 1.00f];
        for (int i = 0; i < _cutLines.Count; i++)
        {
            var line = _cutLines[i];
            bool visible = lineAlpha > 0.002f;
            line.Visible = visible;
            if (!visible) continue;
            line.Scale = new Vector2(lineScale, 1f);
            line.Width = (i == 0 ? 26f : i == 1 ? 14f : i == 2 ? 6.5f : 2.6f) * Mathf.Lerp(1f, 0.55f, lu);
            line.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(lineAlpha * lineAlphas[i], 0f, 1f));
        }

        foreach (var heart in _hearts)
        {
            float hu = (ie - heart.Delay) / 0.62f;
            if (hu <= 0f || hu >= 1f)
            {
                heart.Sprite.Visible = false;
                continue;
            }

            float eased = AnYingHongLiuArt.EaseOutCubic(hu);
            float alpha = AnYingHongLiuArt.SmoothStep(hu / 0.12f) * (1f - AnYingHongLiuArt.SmoothStep((hu - 0.48f) / 0.52f));
            float size = heart.Size * (0.60f + 0.40f * AnYingHongLiuArt.SmoothStep(hu / 0.20f));
            heart.Sprite.Visible = alpha > 0.002f;
            heart.Sprite.Position = heart.Start + heart.Velocity * eased + new Vector2(0f, -10f * hu);
            heart.Sprite.Rotation = Mathf.Sin(hu * 5.2f + heart.Phase) * 0.20f;
            heart.Sprite.Scale = Vector2.One * (size / heart.Sprite.Texture!.GetWidth());
            heart.Sprite.Modulate = new Color(heart.Tint.R, heart.Tint.G, heart.Tint.B, Mathf.Clamp(alpha, 0f, 1f));
        }
    }

    private void AddImpactSparks()
    {
        var texture = AnYingHongLiuArt.Load(AnYingHongLiuArt.SparkPath);
        if (texture == null) return;

        var gradient = new Gradient();
        gradient.SetColor(0, new Color(1f, 0.94f, 0.96f, 0f));
        gradient.AddPoint(0.10f, new Color(1f, 0.96f, 0.98f, 0.95f));
        gradient.AddPoint(0.50f, _violet ? new Color(0.80f, 0.62f, 1f, 0.86f) : new Color(1f, 0.46f, 0.52f, 0.86f));
        gradient.SetColor(1, _violet ? new Color(0.62f, 0.36f, 1f, 0f) : new Color(1f, 0.22f, 0.30f, 0f));

        AddChild(new CpuParticles2D
        {
            Texture = texture,
            Material = AnYingHongLiuArt.Additive(),
            Emitting = true,
            OneShot = true,
            Explosiveness = 0.94f,
            Amount = 28,
            Lifetime = 0.52f,
            LocalCoords = true,
            Position = new Vector2(_rightward ? -60f : 60f, 0f),
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle,
            EmissionRectExtents = new Vector2(_targetWidth * 0.28f, 46f),
            Direction = new Vector2(_rightward ? 1f : -1f, -0.05f),
            Spread = 46f,
            Gravity = new Vector2(0f, 46f),
            InitialVelocityMin = 150f,
            InitialVelocityMax = 480f,
            DampingMin = 60f,
            DampingMax = 130f,
            AngularVelocityMin = -120f,
            AngularVelocityMax = 120f,
            ScaleAmountMin = 0.07f,
            ScaleAmountMax = 0.20f,
            ColorRamp = gradient,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        });
    }
}
