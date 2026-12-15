using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// One layer of the white flower of "凋零，只为盛开": a fan of petals that grows out of a closed bud
/// and unfolds around the caster. The back layer sits behind the creature (it is what the caster is
/// silhouetted against); the front layer covers the caster's legs, so the flower visibly wraps
/// around the body.
///
/// The layer is a pure renderer: the director feeds it a 0..1 progress through
/// <see cref="SetProgress"/> every frame, so the bloom ends exactly when the card's run does.
/// Petal textures are Updream renders derived locally (see tools/vfx/make_diao_ling.py).
/// </summary>
public partial class DiaoLingFlowerVfx : Node2D
{
    private const string WidePetalPath = MainFile.ResPath + "/images/scenes/vfx/diao_ling_petal_a.png";
    private const string WideGlowPath = MainFile.ResPath + "/images/scenes/vfx/diao_ling_petal_a_glow.png";
    private const string SlenderPetalPath = MainFile.ResPath + "/images/scenes/vfx/diao_ling_petal_c.png";
    private const string SlenderGlowPath = MainFile.ResPath + "/images/scenes/vfx/diao_ling_petal_c_glow.png";
    private const string GlowPath = MainFile.ResPath + "/images/scenes/vfx/soft_glow.png";
    private const string SparklePath = MainFile.ResPath + "/images/scenes/vfx/diao_ling_sparkle.png";

    /// <summary>Transparent border tools/vfx/make_diao_ling.py leaves around a petal / its glow.</summary>
    private const float PetalPad = 6f;
    private const float GlowPad = 72f;

    // Timeline, as fractions of the bloom (0 = the blood drop lands, 1 = the card gains its power).
    private const float AppearSpan = 0.08f;
    private const float OpenStart = 0.05f;
    private const float OpenSpan = 0.40f;
    private const float FadeStart = 0.82f;

    /// <summary>Inner petals start opening this much later than the outermost ones.</summary>
    private const float OpenStagger = 0.24f;
    private const float StaggerReference = 90f;

    /// <summary>In the bud every petal stands (almost) upright and is this much shorter.</summary>
    private const float ClosedRatio = 0.14f;
    private const float BudScale = 0.30f;

    /// <summary>Petals drift a little further out and grow a little while they fade.</summary>
    private const float FadeDrift = 0.06f;
    private const float FadeGrow = 0.05f;

    private const float PetalGlowAlpha = 0.35f;
    private const float FrontAlpha = 0.92f;

    private sealed class Petal
    {
        public Sprite2D Body = null!;
        public Sprite2D? Glow;
        public float AngleDeg;
        public float BaseScale;
        public float Start;
    }

    private readonly List<Petal> _petals = new();

    private Vector2 _basePoint;
    private float _casterHeight = 352f;
    private bool _front;

    private Sprite2D? _heart;
    private float _heartPeakAlpha;
    private CpuParticles2D? _motes;
    private CpuParticles2D? _driftingPetals;

    /// <param name="basePoint">Where the petals meet (just below the caster's feet).</param>
    /// <param name="casterHeight">Height of the caster, the flower is sized relative to it.</param>
    /// <param name="front">True for the layer drawn over the caster, false for the one behind.</param>
    public static DiaoLingFlowerVfx Create(Vector2 basePoint, float casterHeight, bool front)
    {
        return new DiaoLingFlowerVfx
        {
            _basePoint = basePoint,
            _casterHeight = Mathf.Max(casterHeight, 120f),
            _front = front,
        };
    }

    public override void _Ready()
    {
        GlobalPosition = _basePoint;

        // The light sits behind the petals in the back layer and on top of them in the front one.
        if (!_front)
        {
            BuildHeartGlow();
        }

        BuildPetals();

        if (_front)
        {
            BuildHeartGlow();
            BuildMotes();
            BuildDriftingPetals();
        }

        SetProgress(0f);
    }

    /// <summary>Positions every petal for a bloom progress of <paramref name="progress"/> (0..1).</summary>
    public void SetProgress(float progress)
    {
        float p = Mathf.Clamp(progress, 0f, 1f);
        float appear = SmoothStep(p / AppearSpan);
        float fade = SmoothStep((p - FadeStart) / (1f - FadeStart));
        float layerAlpha = _front ? FrontAlpha : 1f;

        foreach (var petal in _petals)
        {
            // Soft ease-out: the petals keep unfolding until late in their span instead of snapping open.
            float open = EaseOutQuad((p - petal.Start) / OpenSpan);
            float rotation = Mathf.DegToRad(petal.AngleDeg * (ClosedRatio + (1f - ClosedRatio) * open + FadeDrift * fade));
            float scale = petal.BaseScale * Mathf.Lerp(BudScale, 1f, SmoothStep(open)) * (1f + FadeGrow * fade);
            float alpha = appear * (1f - fade);

            petal.Body.Rotation = rotation;
            petal.Body.Scale = Vector2.One * scale;
            petal.Body.Modulate = new Color(1f, 1f, 1f, alpha * layerAlpha);

            if (petal.Glow != null)
            {
                petal.Glow.Rotation = rotation;
                petal.Glow.Scale = Vector2.One * scale;
                petal.Glow.Modulate = new Color(0.86f, 0.93f, 1f, alpha * PetalGlowAlpha);
            }
        }

        if (_heart != null)
        {
            // Swells with the bloom, brightest when the flower is fully open.
            float swell = SmoothStep((p - 0.15f) / 0.5f);
            _heart.Modulate = new Color(0.86f, 0.93f, 1f, _heartPeakAlpha * swell * (1f - fade));
        }

        // Particles have their own clock: stop early enough for the last ones to fade with the flower.
        bool emitting = p > 0.12f && p < FadeStart;
        if (_motes != null)
        {
            _motes.Emitting = emitting;
        }

        if (_driftingPetals != null)
        {
            _driftingPetals.Emitting = emitting;
        }
    }

    private void BuildPetals()
    {
        var wide = LoadTexture(WidePetalPath);
        if (wide == null)
        {
            return;
        }

        var layout = new List<(Texture2D body, Texture2D? glow, float angle, float length)>();
        float height = _casterHeight;

        if (_front)
        {
            // The outer cup: short petals that cover the caster's legs.
            foreach (float angle in new[] { 14f, -14f, 42f, -42f, 68f, -68f })
            {
                layout.Add((wide, null, angle, height * (0.56f - 0.12f * Mathf.Abs(angle) / 68f)));
            }
        }
        else
        {
            var wideGlow = LoadTexture(WideGlowPath);
            foreach (float angle in new[] { 0f, 30f, -30f, 60f, -60f, 88f, -88f })
            {
                float length = height * (1.28f - 0.30f * Mathf.Pow(Mathf.Abs(angle) / 88f, 1.2f));
                layout.Add((wide, wideGlow, angle, length));
            }

            // Slender petals peek out between the broad ones and rise a little higher.
            var slender = LoadTexture(SlenderPetalPath);
            if (slender != null)
            {
                var slenderGlow = LoadTexture(SlenderGlowPath);
                foreach (float angle in new[] { 15f, -15f, 45f, -45f, 74f, -74f })
                {
                    float length = height * (1.38f - 0.34f * Mathf.Pow(Mathf.Abs(angle) / 74f, 1.2f));
                    layout.Add((slender, slenderGlow, angle, length));
                }
            }
        }

        // Upright petals first, the outer ones on top: that is how the layers overlap in a real bloom.
        layout.Sort((a, b) => Mathf.Abs(a.angle).CompareTo(Mathf.Abs(b.angle)));

        foreach (var (body, glow, angle, length) in layout)
        {
            AddPetal(body, glow, angle, length);
        }
    }

    private void AddPetal(Texture2D body, Texture2D? glow, float angleDeg, float length)
    {
        var petal = new Petal
        {
            AngleDeg = angleDeg,
            BaseScale = length / (body.GetHeight() - 2f * PetalPad),
            Start = OpenStart + OpenStagger * (1f - Mathf.Min(Mathf.Abs(angleDeg) / StaggerReference, 1f)),
        };

        // The petal pivots on the middle of its base, which the derivation script put on the
        // horizontal centre of the texture. Slender petals are mirrored on the left side so their
        // curved tips always bend away from the middle of the flower.
        bool flip = angleDeg < 0f;

        if (glow != null)
        {
            petal.Glow = new Sprite2D
            {
                Texture = glow,
                Material = Additive(),
                Centered = false,
                Offset = new Vector2(-glow.GetWidth() * 0.5f, -(glow.GetHeight() - PetalPad - GlowPad)),
                FlipH = flip,
                Modulate = new Color(1f, 1f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };
            AddChild(petal.Glow);
        }

        petal.Body = new Sprite2D
        {
            Texture = body,
            Centered = false,
            Offset = new Vector2(-body.GetWidth() * 0.5f, -(body.GetHeight() - PetalPad)),
            FlipH = flip,
            Modulate = new Color(1f, 1f, 1f, 0f),
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        };
        AddChild(petal.Body);

        _petals.Add(petal);
    }

    /// <summary>
    /// Soft light of the flower: behind the caster a wide glow the silhouette reads against, in
    /// front a smaller one above the feet that hides where the petals meet. Both stop short of the
    /// health bar below the caster.
    /// </summary>
    private void BuildHeartGlow()
    {
        var texture = LoadTexture(GlowPath);
        if (texture == null)
        {
            return;
        }

        float size = _front ? _casterHeight * 0.7f : _casterHeight * 1.6f;
        _heartPeakAlpha = _front ? 0.6f : 0.5f;

        _heart = new Sprite2D
        {
            Texture = texture,
            Material = Additive(),
            Position = new Vector2(0f, -_casterHeight * (_front ? 0.12f : 0.70f)),
            Scale = Vector2.One * size / texture.GetWidth(),
            Modulate = new Color(0.86f, 0.93f, 1f, 0f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        AddChild(_heart);
    }

    /// <summary>Sparkles drifting up out of the opening flower.</summary>
    private void BuildMotes()
    {
        var texture = LoadTexture(SparklePath);
        if (texture == null)
        {
            return;
        }

        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0.85f, 0.95f, 1f, 0f));
        gradient.AddPoint(0.2f, new Color(1f, 1f, 1f, 1f));
        gradient.AddPoint(0.7f, new Color(0.82f, 0.92f, 1f, 0.8f));
        gradient.SetColor(1, new Color(0.75f, 0.88f, 1f, 0f));

        _motes = new CpuParticles2D
        {
            Texture = texture,
            Material = Additive(),
            Emitting = false,
            Amount = 22,
            Lifetime = 1.1,
            LocalCoords = true,
            Position = new Vector2(0f, -_casterHeight * 0.5f),
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = _casterHeight * 0.62f,
            Direction = new Vector2(0f, -1f),
            Spread = 50f,
            Gravity = new Vector2(0f, -40f),
            InitialVelocityMin = 30f,
            InitialVelocityMax = 110f,
            AngularVelocityMin = -90f,
            AngularVelocityMax = 90f,
            ScaleAmountMin = 0.22f,
            ScaleAmountMax = 0.6f,
            ColorRamp = gradient,
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        };
        AddChild(_motes);
    }

    /// <summary>A few loose petals that float up and away while the flower opens.</summary>
    private void BuildDriftingPetals()
    {
        var texture = LoadTexture(WidePetalPath);
        if (texture == null)
        {
            return;
        }

        var gradient = new Gradient();
        gradient.SetColor(0, new Color(1f, 1f, 1f, 0f));
        gradient.AddPoint(0.2f, new Color(1f, 1f, 1f, 0.9f));
        gradient.AddPoint(0.7f, new Color(1f, 1f, 1f, 0.7f));
        gradient.SetColor(1, new Color(1f, 1f, 1f, 0f));

        _driftingPetals = new CpuParticles2D
        {
            Texture = texture,
            Emitting = false,
            Amount = 7,
            Lifetime = 1.5,
            LocalCoords = true,
            Position = new Vector2(0f, -_casterHeight * 0.35f),
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = _casterHeight * 0.7f,
            Direction = new Vector2(0f, -1f),
            Spread = 70f,
            Gravity = new Vector2(0f, -55f),
            InitialVelocityMin = 40f,
            InitialVelocityMax = 120f,
            AngularVelocityMin = -70f,
            AngularVelocityMax = 70f,
            ScaleAmountMin = 0.03f,
            ScaleAmountMax = 0.055f,
            ColorRamp = gradient,
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        };
        AddChild(_driftingPetals);
    }

    private static float SmoothStep(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static float EaseOutQuad(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        return 1f - (1f - t) * (1f - t);
    }

    private static CanvasItemMaterial Additive()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    private static Texture2D? LoadTexture(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("凋零，只为盛开：缺少贴图 " + path);
            return null;
        }

        return ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
    }
}
