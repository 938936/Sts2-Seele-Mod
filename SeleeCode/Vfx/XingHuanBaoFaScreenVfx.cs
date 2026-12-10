using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Persistent "星环爆发" battle screen effect: an additive blue halo hugging the screen edges,
/// breathing slowly while the power is held and flashing once when the state is entered.
///
/// Built entirely in code as a full-rect <see cref="ColorRect"/> with a procedural canvas shader.
/// It is appended to the combat room root so it draws above the battlefield *and* the combat UI
/// (both live earlier in the room's child order), while the run's global UI (top bar, card
/// previews, modals) still renders on top of it. Being a room child also guarantees the halo is
/// freed with the room, so it can never leak into the rewards/map screens.
/// No texture assets are required, so the halo stays crisp at any resolution.
/// </summary>
public partial class XingHuanBaoFaScreenVfx : ColorRect
{
    private const string ShaderCode = """
        shader_type canvas_item;
        render_mode blend_add, unshaded;

        uniform vec3 glow_color : source_color = vec3(0.20, 0.56, 1.0);
        uniform vec3 rim_color : source_color = vec3(0.62, 0.90, 1.0);
        uniform float energy : hint_range(0.0, 2.0) = 0.0;
        uniform float flash : hint_range(0.0, 2.0) = 0.0;
        uniform float edge_start : hint_range(0.0, 1.0) = 0.58;
        uniform float edge_softness : hint_range(0.01, 1.0) = 0.46;
        uniform float corner_round : hint_range(0.0, 1.0) = 0.45;

        void fragment() {
            // 0 at the screen center, 1 at the border. Mixing a box and a round-box distance gives
            // a halo that follows the screen edges with slightly softened corners.
            vec2 q = abs(UV - vec2(0.5)) * 2.0;
            float box_d = max(q.x, q.y);
            float round_d = length(q) * 0.70710678;
            float d = mix(round_d, box_d, corner_round);

            // Small angular wobble so the border reads as living energy instead of a rectangle.
            float ang = atan(q.y, q.x);
            d += 0.018 * sin(ang * 5.0 + TIME * 1.3) + 0.012 * sin(ang * 9.0 - TIME * 0.8);

            float edge = smoothstep(edge_start, edge_start + edge_softness, d);
            float breathe = 0.5 + 0.5 * sin(TIME * 1.5);
            float ripple = 0.5 + 0.5 * sin(TIME * 2.4 - d * 5.0);

            float glow = edge * (0.70 + 0.18 * breathe + 0.12 * ripple) * energy;
            float rim = smoothstep(0.85, 1.0, d) * (0.38 + 0.16 * breathe) * energy;

            vec3 col = glow_color * glow + rim_color * rim;

            // Entry burst: a quick wide wash, biased toward the border.
            col += rim_color * flash * (0.22 + 0.78 * edge);

            COLOR = vec4(col, 1.0);
        }
        """;

    private ShaderMaterial? _material;
    private float _energy;
    private float _flash;
    private bool _leaving;

    public static XingHuanBaoFaScreenVfx? Create()
    {
        if (TestMode.IsOn) return null;

        var room = NCombatRoom.Instance;
        if (room == null) return null;

        var vfx = new XingHuanBaoFaScreenVfx
        {
            MouseFilter = MouseFilterEnum.Ignore,
            AnchorRight = 1f,
            AnchorBottom = 1f,
            OffsetRight = 0f,
            OffsetBottom = 0f,
        };

        room.AddChild(vfx);
        return vfx;
    }

    public override void _Ready()
    {
        _material = new ShaderMaterial { Shader = new Shader { Code = ShaderCode } };
        Material = _material;

        // Entering the burst state starts with a one-off flash that decays into the steady halo.
        _flash = 1f;
        _energy = 0f;
        ApplyUniforms();
    }

    /// <summary>
    /// Fade the halo in (<paramref name="isActive"/> true) or out (false). The node frees itself
    /// once a fade-out has fully completed, so re-entering revives it in place while it is still alive.
    /// </summary>
    public void SetActive(bool isActive)
    {
        _leaving = !isActive;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        _flash = Mathf.Max(0f, _flash - dt * 2.2f);
        _energy = Mathf.MoveToward(_energy, _leaving ? 0f : 1f, dt * 1.7f);
        ApplyUniforms();

        if (_leaving && _energy <= 0f)
        {
            SetProcess(false);
            this.QueueFreeSafely();
        }
    }

    private void ApplyUniforms()
    {
        if (_material == null) return;
        _material.SetShaderParameter("energy", _energy);
        _material.SetShaderParameter("flash", _flash);
    }
}
