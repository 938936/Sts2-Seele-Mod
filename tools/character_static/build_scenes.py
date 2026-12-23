"""Generate the rest-site and merchant Selee scenes.

Both scenes are plain Node2D roots that BaseLib auto-converts:
  - rest site: NRestSiteCharacterFactory (needs ControlRoot / %Hitbox / %SelectionReticle /
    %ThoughtBubbleLeft / %ThoughtBubbleRight; visuals under ControlRoot so FlipX mirrors them)
  - merchant: NMerchantCharacterFactory (root is wrapped; AnimationPlayer 'idle' loop is found
    by BaseLib CustomAnimation, which also intercepts PlayAnimation('relaxed_loop'))

Run after process_sprites.py:
    python tools/character_static/build_scenes.py
"""

from __future__ import annotations

import sys
from pathlib import Path

sys.stdout.reconfigure(encoding="utf-8")

ROOT = Path(__file__).resolve().parents[2]
SCENES = ROOT / "Selee" / "images" / "scenes"
FX = "res://Selee/images/scenes/anim/fx"


def vec(x: float, y: float) -> str:
    def f(v: float) -> str:
        s = f"{v:.4f}".rstrip("0").rstrip(".")
        return s if s not in ("-0", "") else "0"
    return f"Vector2({f(x)}, {f(y)})"


def col(r: float, g: float, b: float, a: float = 1.0) -> str:
    def f(v: float) -> str:
        s = f"{v:.4f}".rstrip("0").rstrip(".")
        return s if s not in ("-0", "") else "0"
    return f"Color({f(r)}, {f(g)}, {f(b)}, {f(a)})"


def carr(r: float, g: float, b: float, a: float) -> str:
    return col(r, g, b, a)[6:-1]


def floats(values: list[float]) -> str:
    return "PackedFloat32Array(" + ", ".join(f"{v:g}" for v in values) + ")"


class Anim:
    def __init__(self, name: str, length: float, loop: bool = False):
        self.name = name
        self.length = length
        self.loop = loop
        self.tracks: list[str] = []

    def value(self, path: str, keys: list[tuple[float, str]], interp: int = 1, update: int = 1) -> None:
        times = [k[0] for k in keys]
        vals = [k[1] for k in keys]
        idx = len(self.tracks)
        self.tracks.append(
            f'tracks/{idx}/type = "value"\n'
            f"tracks/{idx}/imported = false\n"
            f"tracks/{idx}/enabled = true\n"
            f'tracks/{idx}/path = NodePath("{path}")\n'
            f"tracks/{idx}/interp = {interp}\n"
            f"tracks/{idx}/loop_wrap = true\n"
            f"tracks/{idx}/keys = {{\n"
            f'"times": {floats(times)},\n'
            f'"transitions": {floats([1.0] * len(times))},\n'
            f'"update": {update},\n'
            f'"values": [{", ".join(vals)}]\n'
            f"}}"
        )

    def emit(self, rid: str) -> None:
        head = f'[sub_resource type="Animation" id="{rid}"]\n'
        if self.name != "RESET":
            head += f'resource_name = "{self.name}"\n'
        head += f"length = {self.length:g}\n"
        if self.loop:
            head += "loop_mode = 1\n"
        return head + "\n".join(self.tracks)


def build_common_fx(subresources: list[str]) -> None:
    subresources.append(
        '[sub_resource type="Gradient" id="Gradient_ambient"]\n'
        "offsets = PackedFloat32Array(0, 0.2, 0.75, 1)\n"
        f"colors = PackedColorArray({carr(0.55, 0.92, 1, 0)}, {carr(0.6, 0.95, 1, 0.95)}, "
        f"{carr(0.75, 0.75, 1, 0.8)}, {carr(0.5, 0.6, 1, 0)})"
    )
    subresources.append('[sub_resource type="CanvasItemMaterial" id="Mat_add"]\nblend_mode = 1')


def ambient_particles(parent: str, extents: tuple[float, float], pos: tuple[float, float], amount: int = 4) -> str:
    return "\n".join([
        f'[node name="Ambient" type="CPUParticles2D" parent="{parent}"]',
        'material = SubResource("Mat_add")',
        f"position = {vec(*pos)}",
        f"amount = {amount}",
        "lifetime = 4.2",
        "preprocess = 2.5",
        "local_coords = false",
        f'texture = ExtResource("{tex_butterfly}")',
        "emission_shape = 3",
        f"emission_rect_extents = {vec(*extents)}",
        f"direction = {vec(0, -1)}",
        "spread = 40.0",
        f"gravity = {vec(0, -8)}",
        "initial_velocity_min = 3.0",
        "initial_velocity_max = 14.0",
        "angular_velocity_min = -18.0",
        "angular_velocity_max = 18.0",
        "scale_amount_min = 0.045",
        "scale_amount_max = 0.10",
        "color = " + col(0.72, 0.95, 1, 1),
        'color_ramp = SubResource("Gradient_ambient")',
    ])


def build_rest_site() -> None:
    global tex_butterfly
    ext = [
        ('[ext_resource type="Texture2D" path="res://Selee/images/scenes/rest_site/selee_rest_site.png" id="1_body"]'),
        (f'[ext_resource type="Texture2D" path="{FX}/shadow.png" id="2_shadow"]'),
        (f'[ext_resource type="Texture2D" path="{FX}/glow.png" id="3_glow"]'),
        (f'[ext_resource type="Texture2D" path="{FX}/butterfly.png" id="4_butterfly"]'),
    ]
    tex_butterfly = "4_butterfly"
    subresources: list[str] = []
    build_common_fx(subresources)

    idle = Anim("idle", 4.2, loop=True)
    idle.value("Pivot:scale", [(0.0, vec(1, 1)), (2.1, vec(0.998, 1.009)), (4.2, vec(1, 1))])
    idle.value("Pivot:rotation", [(0.0, "0"), (2.1, "0.004"), (4.2, "0")])
    idle.value("Glow:modulate", [
        (0.0, col(1.0, 0.72, 0.4, 0.12)),
        (2.1, col(1.0, 0.8, 0.48, 0.22)),
        (4.2, col(1.0, 0.72, 0.4, 0.12)),
    ])
    idle.value("Glow:scale", [(0.0, vec(1.0, 0.86)), (2.1, vec(1.06, 0.92)), (4.2, vec(1.0, 0.86))])
    idle.value("Fx/Ambient:emitting", [(0.0, "true")], update=0)
    subresources.append(idle.emit("Animation_0"))
    subresources.append(
        '[sub_resource type="AnimationLibrary" id="AnimationLibrary_main"]\n_data = {\n'
        '&"idle": SubResource("Animation_0")\n}'
    )

    nodes: list[str] = []
    nodes.append('[node name="SeleeRestSite" type="Node2D"]')
    nodes.append("position = Vector2(-2, 42)")
    nodes.append("scale = Vector2(0.760006, 0.760006)")
    nodes.append("")
    nodes.append('[node name="ControlRoot" type="Control" parent="."]')
    nodes.append("layout_mode = 3")
    nodes.append("anchors_preset = 0")
    nodes.append("")
    nodes.append('[node name="Visuals" type="Node2D" parent="ControlRoot"]')
    nodes.append("")
    nodes.append('[node name="Shadow" type="Sprite2D" parent="ControlRoot/Visuals"]')
    nodes.append("modulate = " + col(1, 1, 1, 0.5))
    nodes.append(f"position = {vec(0, 255)}")
    nodes.append(f"scale = {vec(0.62, 0.46)}")
    nodes.append('texture = ExtResource("2_shadow")')
    nodes.append("")
    nodes.append('[node name="Glow" type="Sprite2D" parent="ControlRoot/Visuals"]')
    nodes.append('material = SubResource("Mat_add")')
    nodes.append("modulate = " + col(1.0, 0.72, 0.4, 0.12))
    nodes.append(f"position = {vec(140, -220)}")
    nodes.append(f"scale = {vec(1.0, 0.86)}")
    nodes.append('texture = ExtResource("3_glow")')
    nodes.append("")
    nodes.append('[node name="Pivot" type="Node2D" parent="ControlRoot/Visuals"]')
    nodes.append(f"position = {vec(0, 270)}")
    nodes.append("")
    nodes.append('[node name="Body" type="Sprite2D" parent="ControlRoot/Visuals/Pivot"]')
    nodes.append("centered = false")
    nodes.append(f"offset = {vec(-450, -870)}")
    nodes.append('texture = ExtResource("1_body")')
    nodes.append("")
    nodes.append('[node name="Fx" type="Node2D" parent="ControlRoot/Visuals"]')
    nodes.append("")
    nodes.append(ambient_particles("ControlRoot/Visuals/Fx", (150, 110), (20, -150), amount=5))
    nodes.append("")
    nodes.append('[node name="Anim" type="AnimationPlayer" parent="ControlRoot/Visuals"]')
    nodes.append('libraries = {\n&"": SubResource("AnimationLibrary_main")\n}')
    nodes.append('autoplay = "idle"')
    nodes.append("")
    nodes.append('[node name="Hitbox" type="Control" parent="ControlRoot"]')
    nodes.append("unique_name_in_owner = true")
    nodes.append("layout_mode = 3")
    nodes.append("anchors_preset = 0")
    nodes.append("offset_left = -205.0")
    nodes.append("offset_top = -415.0")
    nodes.append("offset_right = 210.0")
    nodes.append("offset_bottom = 275.0")
    nodes.append("")
    nodes.append('[node name="SelectionReticle" type="Control" parent="ControlRoot"]')
    nodes.append("unique_name_in_owner = true")
    nodes.append("layout_mode = 3")
    nodes.append("anchors_preset = 0")
    nodes.append("offset_left = -228.0")
    nodes.append("offset_top = -438.0")
    nodes.append("offset_right = 233.0")
    nodes.append("offset_bottom = 298.0")
    nodes.append("mouse_filter = 2")
    nodes.append("")
    for name, (x, y) in (("ThoughtBubbleLeft", (-150, -385)), ("ThoughtBubbleRight", (135, -395))):
        nodes.append(f'[node name="{name}" type="Control" parent="ControlRoot"]')
        nodes.append("unique_name_in_owner = true")
        nodes.append("layout_mode = 3")
        nodes.append("anchors_preset = 0")
        nodes.append(f"offset_left = {x}.0")
        nodes.append(f"offset_top = {y}.0")
        nodes.append(f"offset_right = {x}.0")
        nodes.append(f"offset_bottom = {y}.0")
        nodes.append("")

    out = SCENES / "rest_site" / "selee_rest_site.tscn"
    out.parent.mkdir(parents=True, exist_ok=True)
    header = f"[gd_scene load_steps={len(ext) + len(subresources) + 1} format=3]\n\n"
    out.write_text(header + "\n".join(ext) + "\n\n" + "\n\n".join(subresources) + "\n\n" + "\n".join(nodes) + "\n",
                   encoding="utf-8")
    print(f"wrote {out.relative_to(ROOT)}")


def build_merchant() -> None:
    global tex_butterfly
    ext = [
        ('[ext_resource type="Texture2D" path="res://Selee/images/scenes/merchant/selee_merchant.png" id="1_body"]'),
        (f'[ext_resource type="Texture2D" path="{FX}/shadow.png" id="2_shadow"]'),
        (f'[ext_resource type="Texture2D" path="{FX}/glow.png" id="3_glow"]'),
        (f'[ext_resource type="Texture2D" path="{FX}/butterfly.png" id="4_butterfly"]'),
    ]
    tex_butterfly = "4_butterfly"
    subresources: list[str] = []
    build_common_fx(subresources)

    idle = Anim("idle", 3.8, loop=True)
    idle.value("Pivot:scale", [(0.0, vec(1, 1)), (1.9, vec(0.997, 1.008)), (3.8, vec(1, 1))])
    idle.value("Pivot:rotation", [(0.0, "0"), (1.9, "0.003"), (3.8, "0")])
    idle.value("Glow:modulate", [
        (0.0, col(0.62, 0.9, 1.0, 0.14)),
        (1.9, col(0.68, 0.93, 1.0, 0.26)),
        (3.8, col(0.62, 0.9, 1.0, 0.14)),
    ])
    idle.value("Glow:scale", [(0.0, vec(0.9, 0.9)), (1.9, vec(0.98, 0.98)), (3.8, vec(0.9, 0.9))])
    idle.value("Fx/Ambient:emitting", [(0.0, "true")], update=0)
    subresources.append(idle.emit("Animation_0"))

    # Game-over screen calls PlayAnimation("die") on merchant characters.
    char_offset = (-55.0, -120.0)
    die = Anim("die", 0.9)
    die.value("Pivot:rotation", [(0.0, "0"), (0.9, "0.16")])
    die.value("Pivot:position", [
        (0.0, vec(*char_offset)),
        (0.9, vec(char_offset[0], char_offset[1] + 16)),
    ])
    die.value("Pivot:scale", [(0.0, vec(1, 1)), (0.9, vec(0.98, 0.94))])
    die.value("Body:modulate", [
        (0.0, col(1, 1, 1, 1)),
        (0.45, col(1, 1, 1, 1)),
        (0.9, col(1, 1, 1, 0)),
    ])
    die.value("Glow:modulate", [(0.0, col(0.62, 0.9, 1.0, 0.16)), (0.9, col(0.62, 0.9, 1.0, 0))])
    subresources.append(die.emit("Animation_1"))
    subresources.append(
        '[sub_resource type="AnimationLibrary" id="AnimationLibrary_main"]\n_data = {\n'
        '&"idle": SubResource("Animation_0"),\n'
        '&"die": SubResource("Animation_1")\n}'
    )

    s = 0.52
    nodes: list[str] = []
    nodes.append('[node name="SeleeMerchant" type="Node2D"]')
    nodes.append("")
    nodes.append('[node name="Visuals" type="Node2D" parent="."]')
    nodes.append("")
    nodes.append('[node name="Shadow" type="Sprite2D" parent="Visuals"]')
    nodes.append("modulate = " + col(1, 1, 1, 0.5))
    nodes.append(f"position = {vec(*char_offset)}")
    nodes.append(f"scale = {vec(0.46, 0.4)}")
    nodes.append('texture = ExtResource("2_shadow")')
    nodes.append("")
    nodes.append('[node name="Glow" type="Sprite2D" parent="Visuals"]')
    nodes.append('material = SubResource("Mat_add")')
    nodes.append("modulate = " + col(0.62, 0.9, 1.0, 0.14))
    nodes.append(f"position = {vec(char_offset[0], char_offset[1] - 250)}")
    nodes.append(f"scale = {vec(0.9, 0.9)}")
    nodes.append('texture = ExtResource("3_glow")')
    nodes.append("")
    nodes.append('[node name="Pivot" type="Node2D" parent="Visuals"]')
    nodes.append(f"position = {vec(*char_offset)}")
    nodes.append("")
    nodes.append('[node name="Body" type="Sprite2D" parent="Visuals/Pivot"]')
    nodes.append("centered = false")
    nodes.append(f"offset = {vec(-400 * s, -970 * s)}")
    nodes.append(f"scale = {vec(s, s)}")
    nodes.append('texture = ExtResource("1_body")')
    nodes.append("")
    nodes.append('[node name="Fx" type="Node2D" parent="Visuals"]')
    nodes.append("")
    nodes.append(ambient_particles("Visuals/Fx", (120, 150), (0, -250), amount=4))
    nodes.append("")
    nodes.append('[node name="Anim" type="AnimationPlayer" parent="Visuals"]')
    nodes.append('libraries = {\n&"": SubResource("AnimationLibrary_main")\n}')
    nodes.append('autoplay = "idle"')
    nodes.append("")

    out = SCENES / "merchant" / "selee_merchant.tscn"
    out.parent.mkdir(parents=True, exist_ok=True)
    header = f"[gd_scene load_steps={len(ext) + len(subresources) + 1} format=3]\n\n"
    out.write_text(header + "\n".join(ext) + "\n\n" + "\n\n".join(subresources) + "\n\n" + "\n".join(nodes) + "\n",
                   encoding="utf-8")
    print(f"wrote {out.relative_to(ROOT)}")


if __name__ == "__main__":
    build_rest_site()
    build_merchant()
