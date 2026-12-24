using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Cast phase of 「幻蝶涟漪」: an ice-blue phantom butterfly flutters out of the caster's hand while a
/// golden-white energy slash shoots ahead of it along a gentle upward arc, reaching the target at
/// <see cref="TravelSeconds"/>. The giant wing behind the target (on the room's back VFX container)
/// is opened by the presentation at the same time, so the slash lands against the butterfly.
/// </summary>
public partial class HuanDieLianYiCastVfx : Node2D
{
    private const string WingPath = MainFile.ResPath + "/images/scenes/vfx/huan_die_wing.png";
    private const string WingBloomPath = MainFile.ResPath + "/images/scenes/vfx/huan_die_wing_bloom.png";
    private const string SlashPath = MainFile.ResPath + "/images/scenes/vfx/huan_die_slash.png";
    private const string SlashBloomPath = MainFile.ResPath + "/images/scenes/vfx/huan_die_slash_bloom.png";
    private const string SparkPath = MainFile.ResPath + "/images/scenes/vfx/huan_die_spark.png";

    /// <summary>Time from the card being played to the golden slash hitting the target.</summary>
    public const float TravelSeconds = 0.30f;

    /// <summary>Fixed on-screen widths; never derived from the target's hitbox.</summary>
    private const float ButterflyWidth = 190f;
    private const float SlashWidthMin = 460f;
    private const float SlashWidthMax = 700f;

    /// <summary>The slash leads the butterfly by this many pixels along the path.</summary>
    private const float SlashLead = 24f;

    private Vector2 _from;
    private Vector2 _to;
    private Vector2 _control;
    private float _duration;
    private float _slashWidth;

    private Node2D? _butterfly;
    private Sprite2D? _butterflyCore;
    private Sprite2D? _butterflyBloom;
    private Node2D? _slashRoot;
    private Sprite2D? _slashCore;
    private Sprite2D? _slashBloom;

    private float _age;

    public static HuanDieLianYiCastVfx Create(Vector2 from, Vector2 to, float duration)
    {
        Vector2 delta = to - from;
        float arc = Mathf.Clamp(delta.Length() * 0.10f, 26f, 64f);
        return new HuanDieLianYiCastVfx
        {
            _from = from,
            _to = to,
            _control = (from + to) * 0.5f + new Vector2(0f, -arc),
            _duration = Mathf.Max(duration, 0.05f),
            _slashWidth = Mathf.Clamp(delta.Length() * 0.82f, SlashWidthMin, SlashWidthMax),
        };
    }

    public override void _Ready()
    {
        var wingTexture = LoadTexture(WingPath);
        var slashTexture = LoadTexture(SlashPath);

        BuildButterfly(wingTexture, LoadTexture(WingBloomPath), LoadTexture(SparkPath));
        BuildSlash(slashTexture, LoadTexture(SlashBloomPath));

        UpdatePose();
    }

    private void BuildButterfly(Texture2D? wingTexture, Texture2D? bloomTexture, Texture2D? sparkTexture)
    {
        _butterfly = new Node2D();
        AddChild(_butterfly);

        if (sparkTexture != null)
        {
            // World-space trail left behind the fluttering butterfly.
            var gradient = new Gradient();
            gradient.SetColor(0, new Color(0.62f, 0.86f, 1f, 0f));
            gradient.AddPoint(0.14f, new Color(0.84f, 0.96f, 1f, 0.90f));
            gradient.AddPoint(0.58f, new Color(0.52f, 0.80f, 1f, 0.58f));
            gradient.SetColor(1, new Color(0.36f, 0.64f, 1f, 0f));

            _butterfly.AddChild(new CpuParticles2D
            {
                Texture = sparkTexture,
                Emitting = true,
                Amount = 18,
                Lifetime = 0.26f,
                LocalCoords = false,
                Explosiveness = 0.15f,
                Randomness = 0.6f,
                EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
                EmissionSphereRadius = 12f,
                Direction = new Vector2(0f, -1f),
                Spread = 180f,
                Gravity = new Vector2(0f, -30f),
                InitialVelocityMin = 15f,
                InitialVelocityMax = 55f,
                DampingMin = 20f,
                DampingMax = 50f,
                ScaleAmountMin = 0.14f,
                ScaleAmountMax = 0.30f,
                ColorRamp = gradient,
                Material = Additive(),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            });
        }

        if (bloomTexture == null || wingTexture == null) return;

        float scale = ButterflyWidth / wingTexture.GetWidth();

        _butterflyBloom = new Sprite2D
        {
            Texture = bloomTexture,
            Material = Additive(),
            Modulate = new Color(0.35f, 0.70f, 1f, 0f),
            Scale = Vector2.One * scale * 1.06f,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        _butterfly.AddChild(_butterflyBloom);

        _butterflyCore = new Sprite2D
        {
            Texture = wingTexture,
            Material = Additive(),
            Modulate = new Color(0.82f, 0.94f, 1f, 0f),
            Scale = Vector2.One * scale,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        _butterfly.AddChild(_butterflyCore);
    }

    private void BuildSlash(Texture2D? slashTexture, Texture2D? bloomTexture)
    {
        // Added after the butterfly so the golden slash draws in front of it.
        _slashRoot = new Node2D();
        AddChild(_slashRoot);

        if (slashTexture == null) return;

        float scale = _slashWidth / slashTexture.GetWidth();

        if (bloomTexture != null)
        {
            _slashBloom = new Sprite2D
            {
                Texture = bloomTexture,
                Material = Additive(),
                Modulate = new Color(1f, 0.78f, 0.40f, 0f),
                Scale = Vector2.One * scale * 1.04f,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            _slashRoot.AddChild(_slashBloom);
        }

        _slashCore = new Sprite2D
        {
            Texture = slashTexture,
            Material = Additive(),
            Modulate = new Color(1f, 0.96f, 0.84f, 0f),
            Scale = Vector2.One * scale,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        _slashRoot.AddChild(_slashCore);
    }

    public override void _Process(double delta)
    {
        _age += (float)delta;
        UpdatePose();
    }

    private void UpdatePose()
    {
        float t = Mathf.Clamp(_age / _duration, 0f, 1f);
        // Slight acceleration into the target so the slash lands with a snap.
        float eased = Mathf.Lerp(t, t * t, 0.28f);
        Vector2 pos = Bezier(_from, _control, _to, eased);
        Vector2 tangent = BezierTangent(_from, _control, _to, eased);
        Vector2 direction = tangent.LengthSquared() > 0.0001f ? tangent.Normalized() : Vector2.Right;
        float pathAngle = Mathf.Clamp(Mathf.Atan2(direction.Y, direction.X), -0.42f, 0.42f);
        float alpha = Mathf.Clamp(_age / 0.05f, 0f, 1f);

        if (_butterfly != null)
        {
            _butterfly.GlobalPosition = pos - direction * 14f + new Vector2(0f, Mathf.Sin(_age * 21f) * 6f);
            float flap = 0.56f + 0.44f * Mathf.Abs(Mathf.Cos(_age * 26f));
            _butterfly.Scale = new Vector2(flap, 1f);
            _butterfly.Rotation = Mathf.Sin(_age * 23f) * 0.09f + pathAngle * 0.22f;
        }

        if (_butterflyCore != null)
        {
            _butterflyCore.Modulate = new Color(0.82f, 0.94f, 1f, alpha * 0.95f);
        }

        if (_butterflyBloom != null)
        {
            _butterflyBloom.Modulate = new Color(0.35f, 0.70f, 1f, alpha * 0.62f);
        }

        if (_slashRoot != null)
        {
            _slashRoot.GlobalPosition = pos + direction * SlashLead;
            _slashRoot.Rotation = pathAngle - 0.04f + Mathf.Sin(_age * 17f) * 0.02f;
            _slashRoot.Scale = new Vector2(1f + 0.05f * Mathf.Sin(_age * 30f), 1f);
        }

        if (_slashCore != null)
        {
            _slashCore.Modulate = new Color(1f, 0.96f, 0.84f, alpha);
        }

        if (_slashBloom != null)
        {
            _slashBloom.Modulate = new Color(1f, 0.78f, 0.40f, alpha * 0.62f);
        }
    }

    private static Vector2 Bezier(Vector2 a, Vector2 b, Vector2 c, float t)
    {
        float u = 1f - t;
        return u * u * a + 2f * u * t * b + t * t * c;
    }

    private static Vector2 BezierTangent(Vector2 a, Vector2 b, Vector2 c, float t)
    {
        return 2f * (1f - t) * (b - a) + 2f * t * (c - b);
    }

    private static CanvasItemMaterial Additive()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    private static Texture2D? LoadTexture(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            MainFile.Logger.Warn("Missing HuanDieLianYi cast VFX texture: " + path);
            return null;
        }

        return ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
    }
}
