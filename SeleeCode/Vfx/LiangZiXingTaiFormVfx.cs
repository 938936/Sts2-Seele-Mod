using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx.Forms;
using MegaCrit.Sts2.Core.TestSupport;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Persistent "量子形态" battle VFX: a holographic afterimage of Selee stands behind her
/// (blurred blue copy of the idle pose) inside a diffuse radial quantum halo, with rising
/// shard motes and a pulsing glow. Fires a brighter burst whenever the power triggers.
///
/// Built entirely in code and attached through <see cref="NCreatureVisuals.AddFormVfx"/>,
/// which BaseLib generates a <c>%FormVfx</c> holder for (behind the character sprites).
/// </summary>
public partial class LiangZiXingTaiFormVfx : NFormVfx
{
    private const string GhostPath = MainFile.ResPath + "/images/scenes/vfx/liang_zi_xing_tai_ghost.png";
    private const string GhostRimPath = MainFile.ResPath + "/images/scenes/vfx/liang_zi_xing_tai_ghost_rim.png";
    private const string GhostBloomPath = MainFile.ResPath + "/images/scenes/vfx/liang_zi_xing_tai_ghost_bloom.png";
    private const string AuraPath = MainFile.ResPath + "/images/scenes/vfx/liang_zi_aura.png";
    private const string MotePath = MainFile.ResPath + "/images/scenes/vfx/liang_zi_mote.png";
    private const string GlowPath = MainFile.ResPath + "/images/scenes/anim/fx/glow.png";

    // The battle sprite draws its 960x1024 pose with offset (-480,-1024) at scale 0.33;
    // the ghost reuses that layout, just slightly larger so it peeks out from behind her.
    private const float BodyScale = 0.33f;
    private const float GhostScaleMul = 1.30f;
    private const float RimScaleMul = 1.34f;

    private Sprite2D? _ghost;
    private Sprite2D? _ghostGlow;
    private Sprite2D? _rim;
    private Sprite2D? _bloom;
    private Sprite2D? _aura;
    private Sprite2D? _glow;
    private CpuParticles2D? _motes;
    private CpuParticles2D? _burst;

    private float _time;
    private float _fade;
    private float _pulse;
    private bool _leaving;

    public static LiangZiXingTaiFormVfx? Create(Creature target)
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var creatureNode = target.GetCreatureNode();
        if (creatureNode == null) return null;

        var visuals = creatureNode.Visuals;
        if (visuals.FormVfxHolder == null)
        {
            MainFile.Logger.Warn("量子形态特效：该角色视觉缺少 %FormVfx 容器，跳过持续特效");
            return null;
        }

        var vfx = new LiangZiXingTaiFormVfx();
        visuals.AddFormVfx(vfx);
        return vfx;
    }

    public override void _Ready()
    {
        var ghostTexture = LoadTexture(GhostPath);
        var rimTexture = LoadTexture(GhostRimPath);
        var bloomTexture = LoadTexture(GhostBloomPath);
        var auraTexture = LoadTexture(AuraPath);
        var moteTexture = LoadTexture(MotePath);
        var glowTexture = LoadTexture(GlowPath);

        if (auraTexture != null)
        {
            _aura = new Sprite2D
            {
                Texture = auraTexture,
                Material = AdditiveMaterial(),
                Position = new Vector2(0f, -190f),
                Scale = new Vector2(1.05f, 1.05f),
                Modulate = new Color(1f, 1f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(_aura);
        }

        if (ghostTexture != null && rimTexture != null)
        {
            // Wide additive halo behind the ghost so the whole shape radiates light.
            if (bloomTexture != null)
            {
                _bloom = MakeBodySprite(bloomTexture, 1.42f, new Color(1f, 1f, 1f, 0f));
                _bloom.Material = AdditiveMaterial();
                AddChild(_bloom);
            }

            // Soft blue hologram body (normal blend so the silhouette stays readable).
            _ghost = MakeBodySprite(ghostTexture, GhostScaleMul, new Color(1f, 1f, 1f, 0f));
            AddChild(_ghost);

            // Additive copy: the hologram itself emits light instead of only being a dark shadow.
            _ghostGlow = MakeBodySprite(ghostTexture, GhostScaleMul * 1.02f, new Color(1f, 1f, 1f, 0f));
            _ghostGlow.Material = AdditiveMaterial();
            AddChild(_ghostGlow);

            // Bright rim light on top of it (additive for the "energy" look).
            _rim = MakeBodySprite(rimTexture, RimScaleMul, new Color(1f, 1f, 1f, 0f));
            _rim.Material = AdditiveMaterial();
            AddChild(_rim);
        }

        if (glowTexture != null)
        {
            _glow = new Sprite2D
            {
                Texture = glowTexture,
                Material = AdditiveMaterial(),
                Position = new Vector2(0f, -186f),
                Scale = new Vector2(1.35f, 1.35f),
                Modulate = new Color(0.55f, 0.9f, 1f, 0f),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(_glow);
        }

        if (moteTexture != null)
        {
            _motes = MakeMotes(moteTexture, oneShot: false);
            AddChild(_motes);

            _burst = MakeMotes(moteTexture, oneShot: true);
            AddChild(_burst);
        }

        _fade = 0f;
    }

    public override void OnEffectTriggered()
    {
        base.OnEffectTriggered();
        _pulse = 1f;

        if (_burst == null || !IsInstanceValid(_burst)) return;
        _burst.Emitting = false;
        _burst.Restart();
    }

    public override void SetActive(bool isActive)
    {
        base.SetActive(isActive);
        _leaving = !isActive;

        if (!isActive)
        {
            if (_motes != null && IsInstanceValid(_motes)) _motes.Emitting = false;
            if (_burst != null && IsInstanceValid(_burst)) _burst.Emitting = false;
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _time += dt;
        _pulse = Mathf.Max(0f, _pulse - dt * 2.2f);

        if (_leaving)
        {
            _fade = Mathf.Max(0f, _fade - dt * 3.2f);
            if (_fade <= 0.001f)
            {
                this.QueueFreeSafely();
                SetProcess(false);
                return;
            }
        }
        else
        {
            _fade = Mathf.Min(1f, _fade + dt * 2.6f);
        }

        float ease = _fade * _fade * (3f - 2f * _fade);
        float breathe = 0.5f + 0.5f * Mathf.Sin(_time * 1.7f);
        float shimmer = 0.5f + 0.5f * Mathf.Sin(_time * 8.3f);

        if (_ghost != null && IsInstanceValid(_ghost))
        {
            // Slow hologram flicker: a couple of out-of-phase waves keep it from looking static.
            float flicker = 1f - 0.06f * shimmer * (0.5f + 0.5f * Mathf.Sin(_time * 2.1f));
            _ghost.Modulate = new Color(1f, 1f, 1f, 0.60f * ease * flicker);
        }

        if (_ghostGlow != null && IsInstanceValid(_ghostGlow))
        {
            _ghostGlow.Modulate = new Color(1f, 1f, 1f, (0.22f + 0.08f * breathe + 0.28f * _pulse) * ease);
            float glowScale = BodyScale * GhostScaleMul * 1.02f * (1f + 0.012f * Mathf.Sin(_time * 1.5f));
            _ghostGlow.Scale = new Vector2(glowScale, glowScale);
        }

        if (_rim != null && IsInstanceValid(_rim))
        {
            _rim.Modulate = new Color(1f, 1f, 1f, (0.52f + 0.16f * breathe + 0.5f * _pulse) * ease);
        }

        if (_bloom != null && IsInstanceValid(_bloom))
        {
            _bloom.Modulate = new Color(1f, 1f, 1f, (0.40f + 0.10f * breathe + 0.28f * _pulse) * ease);
            float bloomScale = BodyScale * 1.42f * (1f + 0.015f * Mathf.Sin(_time * 1.1f));
            _bloom.Scale = new Vector2(bloomScale, bloomScale);
        }

        if (_aura != null && IsInstanceValid(_aura))
        {
            float auraAlpha = (0.42f + 0.14f * breathe + 0.30f * _pulse) * ease;
            _aura.Modulate = new Color(1f, 1f, 1f, auraAlpha);
            float auraScale = 1.05f * (1f + 0.020f * Mathf.Sin(_time * 1.3f));
            _aura.Scale = new Vector2(auraScale, auraScale);
            // Slow drift keeps the haze alive without any directional streaks.
            _aura.Rotation = _time * 0.06f;
        }

        if (_glow != null && IsInstanceValid(_glow))
        {
            float glowAlpha = (0.13f + 0.07f * breathe + 0.26f * _pulse) * ease;
            _glow.Modulate = new Color(0.55f, 0.9f, 1f, glowAlpha);
            float glowScale = 1.35f + 0.05f * breathe + 0.12f * _pulse;
            _glow.Scale = new Vector2(glowScale, glowScale);
        }

        if (_motes != null && IsInstanceValid(_motes))
        {
            _motes.Modulate = new Color(1f, 1f, 1f, ease);
            if (!_leaving) _motes.Emitting = true;
        }

        if (_burst != null && IsInstanceValid(_burst))
        {
            _burst.Modulate = new Color(1f, 1f, 1f, ease);
        }
    }

    private static Sprite2D MakeBodySprite(Texture2D texture, float scaleMul, Color tint)
    {
        return new Sprite2D
        {
            Texture = texture,
            Centered = false,
            Offset = new Vector2(-480f, -1024f),
            Position = new Vector2(0f, -18f),
            Scale = new Vector2(BodyScale * scaleMul, BodyScale * scaleMul),
            Modulate = tint,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
    }

    private static CpuParticles2D MakeMotes(Texture2D texture, bool oneShot)
    {
        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0.6f, 0.95f, 1f, 0f));
        gradient.AddPoint(0.15f, new Color(0.75f, 0.98f, 1f, 1f));
        gradient.AddPoint(0.65f, new Color(0.65f, 0.6f, 1f, 0.75f));
        gradient.SetColor(1, new Color(0.5f, 0.4f, 1f, 0f));

        var particles = new CpuParticles2D
        {
            Texture = texture,
            Material = AdditiveMaterial(),
            Emitting = !oneShot,
            Amount = oneShot ? 14 : 10,
            Lifetime = oneShot ? 1.1 : 3.0,
            OneShot = oneShot,
            Explosiveness = oneShot ? 0.9f : 0f,
            Preprocess = oneShot ? 0f : 2.2f,
            LocalCoords = true,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 112f,
            Position = new Vector2(0f, -160f),
            Direction = new Vector2(0f, -1f),
            Spread = 32f,
            Gravity = new Vector2(0f, -14f),
            InitialVelocityMin = oneShot ? 55f : 8f,
            InitialVelocityMax = oneShot ? 145f : 26f,
            DampingMin = oneShot ? 35f : 4f,
            DampingMax = oneShot ? 70f : 10f,
            AngularVelocityMin = -35f,
            AngularVelocityMax = 35f,
            ScaleAmountMin = oneShot ? 0.09f : 0.05f,
            ScaleAmountMax = oneShot ? 0.16f : 0.11f,
            ColorRamp = gradient,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        return particles;
    }

    private static CanvasItemMaterial AdditiveMaterial()
    {
        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    private static Texture2D? LoadTexture(string path)
    {
        var texture = ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
        if (texture == null)
        {
            MainFile.Logger.Warn("量子形态特效：缺少贴图 " + path);
        }

        return texture;
    }
}
