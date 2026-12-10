extends SceneTree

# Headless smoke test for the generated creature visual scene.
# Run: godot --headless --path . --script res://tools/character_anim/validate_scene.gd

func _initialize() -> void:
	var packed: PackedScene = load("res://Selee/images/scenes/selee_creature_anim.tscn")
	if packed == null:
		printerr("FAILED: scene did not load")
		quit(1)
		return
	var n: Node = packed.instantiate()
	root.add_child(n)
	await process_frame

	var ap: AnimationPlayer = n.get_node_or_null("Visuals/Anim")
	if ap == null:
		printerr("FAILED: no Visuals/Anim AnimationPlayer")
		quit(1)
		return
	print("animations=", ap.get_animation_list())
	for name in ap.get_animation_list():
		var a: Animation = ap.get_animation(name)
		print("  ", name, " len=", a.length, " loop=", a.loop_mode, " tracks=", a.get_track_count())
	print("autoplay current=", ap.current_animation)
	ap.play("attack")
	await create_timer(1.15).timeout
	print("after attack -> ", ap.current_animation)
	ap.play("cast")
	await create_timer(1.6).timeout
	print("after cast -> ", ap.current_animation)
	print("body pos=", (n.get_node("Visuals/Body") as Node2D).position)
	quit(0)
