"""Generate Selee/images/scenes/selee_creature_anim.tscn.

The scene is a BaseLib-convertible NCreatureVisuals source scene:
it only needs a `Visuals` child plus Bounds/CenterPos/IntentPos. BaseLib's
CustomAnimation patch drives the AnimationPlayer from creature triggers
(Idle / Attack / Cast / Hit / Dead / Revive / PowerUp), so the mod code does
not need any Harmony patches for the animation.

Run after process_sprites.py:
    python tools/character_anim/build_scene.py
"""

from __future__ import annotations

import sys
from pathlib import Path

sys.stdout.reconfigure(encoding="utf-8")

ROOT = Path(__file__).resolve().parents[2]
SCENE = ROOT / "Selee" / "images" / "scenes" / "selee_creature_anim.tscn"
ANIM = "res://Selee/images/scenes/anim"
FX = ANIM + "/fx"

SPRITE_SCALE = 0.33
TEX_W, TEX_H = 960, 1024

resources: list[str] = []
subresources: list[str] = []
ext_ids: dict[str, str] = {}


def ext(path: str, kind: str = "Texture2D") -> str:
    key = f"{kind}:{path}"
    if key in ext_ids:
        return ext_ids[key]
    rid = f"{len(ext_ids) + 1}_{abs(hash(key)) % 100000}"
    ext_ids[key] = rid
    resources.append(f'[ext_resource type="{kind}" path="{path}" id="{rid}"]')
    return rid


def vec(x: float, y: float) -> str:
    def f(v: float) -> str:
        s = f"{v:.6f}".rstrip("0").rstrip(".")
        return s if s not in ("-0", "") else "0"
    return f"Vector2({f(x)}, {f(y)})"


def col(r: float, g: float, b: float, a: float = 1.0) -> str:
    def f(v: float) -> str:
        s = f"{v:.6f}".rstrip("0").rstrip(".")
        return s if s not in ("-0", "") else "0"
    return f"Color({f(r)}, {f(g)}, {f(b)}, {f(a)})"


def carr(r: float, g: float, b: float, a: float) -> str:
    return col(r, g, b, a)[6:-1]


def floats(values: list[float]) -> str:
    return "PackedFloat32Array(" + ", ".join(f"{v:g}" for v in values) + ")"


class Anim:
    """Collects tracks for a single Animation resource."""

    def __init__(self, name: str, length: float, loop: bool = False):
        self.name = name
        self.length = length
        self.loop = loop
        self.tracks: list[str] = []

    def value(self, path: str, keys: list[tuple[float, str]], interp: int = 1,
              update: int = 1) -> None:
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

    def method(self, path: str, time: float, method: str, args: list[str] | None = None) -> None:
        idx = len(self.tracks)
        args_txt = "[" + ", ".join(args or []) + "]"
        self.tracks.append(
            f'tracks/{idx}/type = "method"\n'
            f"tracks/{idx}/imported = false\n"
            f"tracks/{idx}/enabled = true\n"
            f'tracks/{idx}/path = NodePath("{path}")\n'
            f"tracks/{idx}/interp = 1\n"
            f"tracks/{idx}/loop_wrap = true\n"
            f"tracks/{idx}/keys = {{\n"
            f'"times": {floats([time])},\n'
            f'"transitions": {floats([1.0])},\n'
            f'"values": [{{\n'
            f'"args": {args_txt},\n'
            f'"method": &"{method}"\n'
            f"}}]\n"
            f"}}"
        )

    def emit(self, rid: str) -> None:
        head = f'[sub_resource type="Animation" id="{rid}"]\n'
        if self.name != "RESET":
            head += f'resource_name = "{self.name}"\n'
        head += f"length = {self.length:g}\n"
        if self.loop:
            head += "loop_mode = 1\n"
        subresources.append(head + "\n".join(self.tracks))


# ---------------------------------------------------------------- textures
tex = {
    "idle": ext(f"{ANIM}/idle.png"),
    "windup": ext(f"{ANIM}/windup.png"),
    "attack": ext(f"{ANIM}/attack.png"),
    "cast_start": ext(f"{ANIM}/cast_start.png"),
    "cast_raise": ext(f"{ANIM}/cast_raise.png"),
    "cast_lift": ext(f"{ANIM}/cast_lift.png"),
    "cast": ext(f"{ANIM}/cast.png"),
    "hurt": ext(f"{ANIM}/hurt.png"),
    "die": ext(f"{ANIM}/die.png"),
    "butterfly": ext(f"{FX}/butterfly.png"),
    "glow": ext(f"{FX}/glow.png"),
    "flash": ext(f"{FX}/flash.png"),
    "ring": ext(f"{FX}/ring.png"),
    "shadow": ext(f"{FX}/shadow.png"),
}

# pose key -> node name
POSE_NODES = {
    "idle": "Idle",
    "windup": "Windup",
    "attack": "Attack",
    "cast_start": "CastStart",
    "cast_raise": "CastRaise",
    "cast_lift": "CastLift",
    "cast": "Cast",
    "hurt": "Hurt",
    "die": "Die",
}

# ---------------------------------------------------------------- helpers
def alpha_keys(name: str, keys: list[tuple[float, float]]) -> list[tuple[float, str]]:
    return [(t, col(1, 1, 1, a)) for t, a in keys]


def pose_tracks(a: Anim, skip: tuple[str, ...] = (), body_modulate: bool = True) -> None:
    """Ensure unused pose layers are hidden at clip start."""
    for name, node in POSE_NODES.items():
        if name == "idle" or name in skip:
            continue
        a.value(f"Body/{node}:modulate", [(0.0, col(1, 1, 1, 0))])
    if "idle" not in skip:
        a.value("Body/Idle:modulate", [(0.0, col(1, 1, 1, 1))])
    if body_modulate:
        a.value("Body:modulate", [(0.0, col(1, 1, 1, 1))])


def fx_reset(a: Anim, ring: bool = True, flash: bool = True) -> None:
    """Clear transient one-shot FX at clip start.

    AnimationPlayer only writes the properties a clip actually has tracks for, so an
    interrupted cast/powerup would leave a half-faded ring visible forever unless the
    next clip explicitly resets it. Skip the FX the clip itself animates.
    """
    if ring:
        a.value("Fx/Ring:modulate", [(0.0, col(0.5, 0.9, 1, 0))])
        a.value("Fx/Ring:scale", [(0.0, vec(0.25, 0.25))])
    if flash:
        a.value("Fx/Flash:modulate", [(0.0, col(1, 1, 1, 0))])
        a.value("Fx/Flash:scale", [(0.0, vec(0.55, 0.55))])


# ---------------------------------------------------------------- idle
idle = Anim("idle", 3.2, loop=True)
pose_tracks(idle)
fx_reset(idle)
# 双脚固定：不做整体上下位移，只用极小幅度的呼吸缩放 + 轻微重心偏移
idle.value("Body:position", [(0.0, vec(0, 0)), (3.2, vec(0, 0))])
idle.value("Body:scale", [(0.0, vec(1, 1)), (1.6, vec(0.9975, 1.004)), (3.2, vec(1, 1))])
idle.value("Body:rotation", [(0.0, "0"), (1.6, "0.0025"), (3.2, "0")])
idle.value("Shadow:scale", [(0.0, vec(0.72, 1.0)), (1.6, vec(0.725, 0.995)), (3.2, vec(0.72, 1.0))])
idle.value("Glow:modulate", [
    (0.0, col(0.62, 0.9, 1.0, 0.16)),
    (1.6, col(0.62, 0.9, 1.0, 0.26)),
    (3.2, col(0.62, 0.9, 1.0, 0.16)),
])
idle.value("Glow:scale", [(0.0, vec(0.85, 0.85)), (1.6, vec(0.92, 0.92)), (3.2, vec(0.85, 0.85))])
idle.value("Fx/Ambient:emitting", [(0.0, "true")], update=0)

# ---------------------------------------------------------------- attack
# 快节奏：0.10s 内完成抬手，0.13s 命中（与 AttackAnimDelay 对齐），0.7s 回到待机
attack = Anim("attack", 0.72)
pose_tracks(attack, skip=("windup", "attack", "idle"))
fx_reset(attack, flash=False)
attack.value("Body:position", [
    (0.0, vec(0, 0)), (0.05, vec(-14, 3)), (0.11, vec(60, -8)),
    (0.20, vec(50, -4)), (0.34, vec(40, -2)), (0.48, vec(-6, 0)), (0.66, vec(0, 0)),
])
attack.value("Body:rotation", [
    (0.0, "0"), (0.05, "-0.12"), (0.11, "0.11"), (0.2, "0.05"),
    (0.48, "-0.02"), (0.66, "0"),
])
attack.value("Body:scale", [
    (0.0, vec(1, 1)), (0.05, vec(1.01, 0.985)), (0.11, vec(1.03, 0.99)),
    (0.36, vec(1, 1)), (0.66, vec(1, 1)),
])
attack.value("Body/Idle:modulate", alpha_keys("idle", [
    (0.0, 1), (0.05, 0), (0.52, 0), (0.64, 1),
]))
attack.value("Body/Windup:modulate", alpha_keys("windup", [
    (0.0, 0), (0.02, 0), (0.07, 1), (0.09, 1), (0.14, 0),
]))
attack.value("Body/Attack:modulate", alpha_keys("attack", [
    (0.0, 0), (0.08, 0), (0.13, 1), (0.5, 1), (0.62, 0),
]))
attack.value("Shadow:scale", [
    (0.0, vec(0.72, 1.0)), (0.05, vec(0.7, 1.0)), (0.13, vec(1.02, 0.82)), (0.5, vec(0.72, 1.0)),
])
attack.value("Fx/Flash:modulate", [
    (0.0, col(1, 1, 1, 0)), (0.12, col(1, 1, 1, 0)), (0.15, col(0.75, 0.92, 1, 0.85)),
    (0.26, col(1, 1, 1, 0)),
])
attack.value("Fx/Flash:scale", [
    (0.0, vec(0.4, 0.4)), (0.15, vec(0.52, 0.52)), (0.26, vec(0.78, 0.78)),
])
attack.value("Fx/Flash:rotation", [(0.0, "-0.35"), (0.72, "-0.35")])
attack.value("Fx/Burst:emitting", [(0.0, "false"), (0.14, "true"), (0.21, "false")], update=0)
attack.value("Glow:modulate", [
    (0.0, col(0.62, 0.9, 1.0, 0.16)), (0.14, col(0.7, 0.95, 1.0, 0.45)),
    (0.4, col(0.62, 0.9, 1.0, 0.18)),
])
attack.method("Anim", 0.72, "play", ['&"idle"'])

# ---------------------------------------------------------------- cast
# 四张过渡姿势串起来：站稳起手 -> 抬臂 -> 脚尖离地上浮 -> 悬浮施法
# 总长 0.85s，0.44s 到达施法峰值，与卡牌效果结算更接近
cast = Anim("cast", 0.85)
pose_tracks(cast, skip=("cast_start", "cast_raise", "cast_lift", "cast", "idle"))
fx_reset(cast, ring=False)
cast.value("Body:position", [
    (0.0, vec(0, 0)), (0.22, vec(0, -2)), (0.32, vec(0, -6)),
    (0.44, vec(0, -12)), (0.55, vec(0, -14)), (0.65, vec(0, -7)), (0.8, vec(0, 0)),
])
cast.value("Body:scale", [
    (0.0, vec(1, 1)), (0.35, vec(1.004, 0.998)), (0.7, vec(1, 1)), (0.8, vec(1, 1)),
])
cast.value("Body:rotation", [(0.0, "0"), (0.3, "-0.005"), (0.5, "0.007"), (0.78, "0")])
cast.value("Body/Idle:modulate", alpha_keys("idle", [
    (0.0, 1), (0.04, 1), (0.12, 0), (0.52, 0), (0.66, 1), (0.85, 1),
]))
cast.value("Body/CastStart:modulate", alpha_keys("cast_start", [
    (0.0, 0), (0.04, 0), (0.12, 1), (0.15, 1), (0.22, 0),
]))
cast.value("Body/CastRaise:modulate", alpha_keys("cast_raise", [
    (0.0, 0), (0.15, 0), (0.22, 1), (0.25, 1), (0.32, 0),
]))
cast.value("Body/CastLift:modulate", alpha_keys("cast_lift", [
    (0.0, 0), (0.25, 0), (0.32, 1), (0.35, 1), (0.42, 0),
]))
cast.value("Body/Cast:modulate", alpha_keys("cast", [
    (0.0, 0), (0.35, 0), (0.44, 1), (0.58, 1), (0.72, 0),
]))
cast.value("Fx/Burst:emitting", [(0.0, "false"), (0.46, "true"), (0.52, "false")], update=0)
cast.value("Fx/Ring:modulate", [
    (0.0, col(0.5, 0.9, 1, 0)), (0.38, col(0.5, 0.9, 1, 0)), (0.48, col(0.6, 0.95, 1, 0.9)),
    (0.58, col(0.5, 0.8, 1, 0.35)), (0.7, col(0.5, 0.8, 1, 0)),
])
cast.value("Fx/Ring:scale", [(0.0, vec(0.18, 0.18)), (0.48, vec(0.32, 0.32)), (0.72, vec(0.44, 0.44))])
cast.value("Glow:modulate", [
    (0.0, col(0.62, 0.9, 1.0, 0.16)), (0.48, col(0.7, 0.95, 1.0, 0.5)),
    (0.72, col(0.62, 0.9, 1.0, 0.2)),
])
cast.value("Glow:scale", [(0.0, vec(0.85, 0.85)), (0.48, vec(1.03, 1.03)), (0.75, vec(0.9, 0.9))])
cast.method("Anim", 0.85, "play", ['&"idle"'])

# ---------------------------------------------------------------- hurt
hurt = Anim("hurt", 0.5)
pose_tracks(hurt, skip=("hurt", "idle"), body_modulate=False)
fx_reset(hurt, flash=False)
hurt.value("Body:position", [
    (0.0, vec(0, 0)), (0.06, vec(-12, 3)), (0.14, vec(9, 0)), (0.24, vec(-6, 0)),
    (0.34, vec(3, 0)), (0.5, vec(0, 0)),
])
hurt.value("Body:rotation", [(0.0, "0"), (0.07, "-0.06"), (0.2, "0.03"), (0.5, "0")])
hurt.value("Body:modulate", [
    (0.0, col(1, 1, 1, 1)), (0.05, col(1, 0.55, 0.6, 1)), (0.2, col(1, 0.9, 0.92, 1)),
    (0.35, col(1, 1, 1, 1)),
])
hurt.value("Body/Idle:modulate", alpha_keys("idle", [
    (0.0, 1), (0.05, 0), (0.3, 0), (0.46, 1),
]))
hurt.value("Body/Hurt:modulate", alpha_keys("hurt", [
    (0.0, 0), (0.05, 1), (0.3, 1), (0.46, 0),
]))
hurt.value("Fx/Flash:modulate", [
    (0.0, col(1, 1, 1, 0)), (0.03, col(1, 0.6, 0.6, 0.6)), (0.22, col(1, 1, 1, 0)),
])
hurt.value("Fx/Flash:scale", [(0.0, vec(0.6, 0.6)), (0.22, vec(0.85, 0.85))])
hurt.method("Anim", 0.5, "play", ['&"idle"'])

# ---------------------------------------------------------------- die
die = Anim("die", 1.5)
pose_tracks(die, skip=("die", "idle"), body_modulate=False)
fx_reset(die)
die.value("Body:position", [(0.0, vec(0, 0)), (0.25, vec(0, -4)), (1.5, vec(0, 12))])
die.value("Body:rotation", [(0.0, "0"), (0.35, "-0.06"), (1.5, "0.13")])
die.value("Body:modulate", [
    (0.0, col(1, 1, 1, 1)), (0.8, col(1, 1, 1, 1)), (1.5, col(1, 1, 1, 0)),
])
die.value("Body/Idle:modulate", alpha_keys("idle", [(0.0, 1), (0.18, 0), (1.5, 0)]))
die.value("Body/Die:modulate", alpha_keys("die", [(0.0, 0), (0.18, 1), (1.5, 1)]))
die.value("Shadow:scale", [(0.0, vec(0.72, 1.0)), (1.5, vec(0.95, 0.7))])
die.value("Glow:modulate", [(0.0, col(0.62, 0.9, 1, 0.2)), (1.5, col(0.62, 0.9, 1, 0))])

# ---------------------------------------------------------------- revive
revive = Anim("revive", 0.55)
pose_tracks(revive, skip=("die", "idle"), body_modulate=False)
fx_reset(revive)
revive.value("Body/Die:modulate", alpha_keys("die", [(0.0, 1), (0.3, 0), (0.55, 0)]))
revive.value("Body/Idle:modulate", alpha_keys("idle", [(0.0, 0), (0.28, 1), (0.55, 1)]))
revive.value("Body:modulate", [(0.0, col(1, 1, 1, 0)), (0.3, col(1, 1, 1, 1))])
revive.value("Body:position", [(0.0, vec(0, 14)), (0.55, vec(0, 0))])
revive.method("Anim", 0.55, "play", ['&"idle"'])

# ---------------------------------------------------------------- powerup
# 能力牌：同样走四段过渡，但光晕更强、总长 0.95s
powerup = Anim("powerup", 0.95)
pose_tracks(powerup, skip=("cast_start", "cast_raise", "cast_lift", "cast", "idle"))
fx_reset(powerup, ring=False)
powerup.value("Body/Idle:modulate", alpha_keys("idle", [
    (0.0, 1), (0.04, 1), (0.14, 0), (0.6, 0), (0.78, 1),
]))
powerup.value("Body/CastStart:modulate", alpha_keys("cast_start", [
    (0.0, 0), (0.04, 0), (0.14, 1), (0.17, 1), (0.24, 0),
]))
powerup.value("Body/CastRaise:modulate", alpha_keys("cast_raise", [
    (0.0, 0), (0.17, 0), (0.24, 1), (0.27, 1), (0.34, 0),
]))
powerup.value("Body/CastLift:modulate", alpha_keys("cast_lift", [
    (0.0, 0), (0.27, 0), (0.34, 1), (0.37, 1), (0.44, 0),
]))
powerup.value("Body/Cast:modulate", alpha_keys("cast", [
    (0.0, 0), (0.37, 0), (0.46, 1), (0.64, 1), (0.78, 0),
]))
powerup.value("Body:position", [
    (0.0, vec(0, 0)), (0.2, vec(0, -2)), (0.3, vec(0, -7)), (0.46, vec(0, -13)),
    (0.58, vec(0, -15)), (0.7, vec(0, -6)), (0.88, vec(0, 0)),
])
powerup.value("Glow:modulate", [
    (0.0, col(0.62, 0.9, 1, 0.2)), (0.5, col(0.85, 0.95, 1, 0.85)), (0.85, col(0.62, 0.9, 1, 0.2)),
])
powerup.value("Glow:scale", [(0.0, vec(0.85, 0.85)), (0.5, vec(1.2, 1.2)), (0.85, vec(0.9, 0.9))])
powerup.value("Fx/Burst:emitting", [(0.0, "false"), (0.48, "true"), (0.54, "false")], update=0)
powerup.value("Fx/Ring:modulate", [
    (0.0, col(0.6, 0.95, 1, 0)), (0.42, col(0.6, 0.95, 1, 0)), (0.52, col(0.7, 0.98, 1, 0.9)),
    (0.75, col(0.6, 0.95, 1, 0)),
])
powerup.value("Fx/Ring:scale", [(0.0, vec(0.18, 0.18)), (0.52, vec(0.42, 0.42)), (0.85, vec(0.55, 0.55))])
powerup.method("Anim", 0.95, "play", ['&"idle"'])

# ---------------------------------------------------------------- relaxed
relaxed = Anim("relaxed", 4.0, loop=True)
pose_tracks(relaxed)
fx_reset(relaxed)
relaxed.value("Body:position", [(0.0, vec(0, 0)), (2.0, vec(0, -4)), (4.0, vec(0, 0))])
relaxed.value("Body:scale", [(0.0, vec(1, 1)), (2.0, vec(0.995, 1.006)), (4.0, vec(1, 1))])
relaxed.value("Glow:modulate", [(0.0, col(0.62, 0.9, 1, 0.1)), (2.0, col(0.62, 0.9, 1, 0.18)), (4.0, col(0.62, 0.9, 1, 0.1))])

# ---------------------------------------------------------------- resources
reset = Anim("RESET", 0.001)
reset.value("Body/Idle:modulate", [(0.0, col(1, 1, 1, 1))])
fx_reset(reset)

anims = [reset, idle, attack, cast, hurt, die, revive, powerup, relaxed]
anim_ids = {}
for i, a in enumerate(anims):
    rid = f"Animation_{i}"
    anim_ids[a.name] = rid
    a.emit(rid)

lib = '[sub_resource type="AnimationLibrary" id="AnimationLibrary_main"]\n_data = {\n'
lib += ",\n".join(f'&"{name}": SubResource("{rid}")' for name, rid in anim_ids.items())
lib += "\n}"
subresources.append(lib)

# particle gradients + additive material
subresources.append(
    '[sub_resource type="Gradient" id="Gradient_ambient"]\n'
    "offsets = PackedFloat32Array(0, 0.2, 0.75, 1)\n"
    f"colors = PackedColorArray({carr(0.55, 0.92, 1, 0)}, {carr(0.6, 0.95, 1, 0.95)}, "
    f"{carr(0.75, 0.75, 1, 0.8)}, {carr(0.5, 0.6, 1, 0)})"
)
subresources.append(
    '[sub_resource type="Gradient" id="Gradient_burst"]\n'
    "offsets = PackedFloat32Array(0, 0.15, 0.7, 1)\n"
    f"colors = PackedColorArray({carr(0.9, 1, 1, 0)}, {carr(0.65, 0.95, 1, 1)}, "
    f"{carr(0.72, 0.6, 1, 0.85)}, {carr(0.5, 0.5, 1, 0)})"
)
subresources.append('[sub_resource type="CanvasItemMaterial" id="Mat_add"]\nblend_mode = 1')

shadow_scale = vec(0.72, 1.0)

scene: list[str] = []
scene.append('[node name="SeleeCreatureAnim" type="Node2D"]')
scene.append("")
scene.append('[node name="Visuals" type="Node2D" parent="."]')
scene.append("unique_name_in_owner = true")
scene.append("")
scene.append('[node name="Shadow" type="Sprite2D" parent="Visuals"]')
scene.append("modulate = " + col(1, 1, 1, 0.55))
scene.append(f"position = {vec(0, -6)}")
scene.append(f"scale = {shadow_scale}")
scene.append(f'texture = ExtResource("{tex["shadow"]}")')
scene.append("")
scene.append('[node name="Glow" type="Sprite2D" parent="Visuals"]')
scene.append('material = SubResource("Mat_add")')
scene.append("modulate = " + col(0.62, 0.9, 1.0, 0.2))
scene.append(f"position = {vec(0, -185)}")
scene.append(f"scale = {vec(0.85, 0.85)}")
scene.append(f'texture = ExtResource("{tex["glow"]}")')
scene.append("")
scene.append('[node name="Body" type="Node2D" parent="Visuals"]')
scene.append("")
for name, node in POSE_NODES.items():
    scene.append(f'[node name="{node}" type="Sprite2D" parent="Visuals/Body"]')
    if name != "idle":
        scene.append("modulate = " + col(1, 1, 1, 0))
    scene.append("centered = false")
    scene.append(f"offset = {vec(-TEX_W / 2, -TEX_H)}")
    scene.append(f"scale = {vec(SPRITE_SCALE, SPRITE_SCALE)}")
    scene.append(f'texture = ExtResource("{tex[name]}")')
    scene.append("")

scene.append('[node name="Fx" type="Node2D" parent="Visuals"]')
scene.append("")
scene.append('[node name="Ambient" type="CPUParticles2D" parent="Visuals/Fx"]')
scene.append("material = SubResource(\"Mat_add\")")
scene.append(f"position = {vec(0, -170)}")
scene.append("amount = 6")
scene.append("lifetime = 3.6")
scene.append("preprocess = 2.5")
scene.append("local_coords = false")
scene.append('texture = ExtResource("' + tex["butterfly"] + '")')
scene.append("emission_shape = 3")
scene.append(f"emission_rect_extents = {vec(105, 140)}")
scene.append(f"direction = {vec(0, -1)}")
scene.append("spread = 35.0")
scene.append(f"gravity = {vec(0, -10)}")
scene.append("initial_velocity_min = 3.0")
scene.append("initial_velocity_max = 16.0")
scene.append("angular_velocity_min = -20.0")
scene.append("angular_velocity_max = 20.0")
scene.append("scale_amount_min = 0.05")
scene.append("scale_amount_max = 0.12")
scene.append("color = " + col(0.7, 0.95, 1, 1))
scene.append('color_ramp = SubResource("Gradient_ambient")')
scene.append("")
scene.append('[node name="Burst" type="CPUParticles2D" parent="Visuals/Fx"]')
scene.append("material = SubResource(\"Mat_add\")")
scene.append(f"position = {vec(0, -160)}")
scene.append("emitting = false")
scene.append("amount = 16")
scene.append("lifetime = 0.95")
scene.append("one_shot = true")
scene.append("explosiveness = 0.85")
scene.append("local_coords = false")
scene.append('texture = ExtResource("' + tex["butterfly"] + '")')
scene.append("emission_shape = 3")
scene.append(f"emission_rect_extents = {vec(70, 110)}")
scene.append(f"direction = {vec(0.2, -1)}")
scene.append("spread = 55.0")
scene.append(f"gravity = {vec(0, -30)}")
scene.append("initial_velocity_min = 40.0")
scene.append("initial_velocity_max = 130.0")
scene.append("damping_min = 30.0")
scene.append("damping_max = 70.0")
scene.append("angular_velocity_min = -90.0")
scene.append("angular_velocity_max = 90.0")
scene.append("scale_amount_min = 0.06")
scene.append("scale_amount_max = 0.16")
scene.append("color = " + col(0.7, 0.95, 1, 1))
scene.append('color_ramp = SubResource("Gradient_burst")')
scene.append("")
scene.append('[node name="Ring" type="Sprite2D" parent="Visuals/Fx"]')
scene.append('material = SubResource("Mat_add")')
scene.append("modulate = " + col(0.5, 0.9, 1, 0))
scene.append(f"position = {vec(48, -195)}")
scene.append(f"scale = {vec(0.25, 0.25)}")
scene.append(f'texture = ExtResource("{tex["ring"]}")')
scene.append("")
scene.append('[node name="Flash" type="Sprite2D" parent="Visuals/Fx"]')
scene.append('material = SubResource("Mat_add")')
scene.append("modulate = " + col(1, 1, 1, 0))
scene.append(f"position = {vec(35, -175)}")
scene.append(f"rotation = -0.35")
scene.append(f"scale = {vec(0.55, 0.55)}")
scene.append(f'texture = ExtResource("{tex["flash"]}")')
scene.append("")
scene.append('[node name="Anim" type="AnimationPlayer" parent="Visuals"]')
scene.append('libraries = {\n&"": SubResource("AnimationLibrary_main")\n}')
scene.append('autoplay = "idle"')
scene.append("")
scene.append('[node name="Bounds" type="Control" parent="."]')
scene.append("unique_name_in_owner = true")
scene.append("layout_mode = 3")
scene.append("anchors_preset = 0")
scene.append(f"offset_left = -128.0")
scene.append(f"offset_top = -352.0")
scene.append(f"offset_right = 128.0")
scene.append("mouse_filter = 2")
scene.append("")
scene.append('[node name="CenterPos" type="Marker2D" parent="."]')
scene.append("unique_name_in_owner = true")
scene.append(f"position = {vec(0, -182)}")
scene.append("")
scene.append('[node name="IntentPos" type="Marker2D" parent="."]')
scene.append("unique_name_in_owner = true")
scene.append(f"position = {vec(0, -368)}")

header = f"[gd_scene load_steps={len(resources) + len(subresources) + 1} format=3]\n\n"
content = header + "\n".join(resources) + "\n\n" + "\n\n".join(subresources) + "\n\n" + "\n".join(scene) + "\n"
SCENE.write_text(content, encoding="utf-8")
print(f"wrote {SCENE.relative_to(ROOT)} ({len(content)} bytes)")
