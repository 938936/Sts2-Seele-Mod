extends SceneTree

func _check_rest() -> bool:
	var path := "res://Selee/images/scenes/rest_site/selee_rest_site.tscn"
	var packed := load(path) as PackedScene
	if packed == null:
		print("FAIL rest: cannot load scene")
		return false
	var n := packed.instantiate()
	var ok := true
	for req in ["ControlRoot", "ControlRoot/Visuals/Pivot/Body", "ControlRoot/Visuals/Anim", "ControlRoot/Hitbox", "ControlRoot/SelectionReticle", "ControlRoot/ThoughtBubbleLeft", "ControlRoot/ThoughtBubbleRight"]:
		if n.get_node_or_null(req) == null:
			print("FAIL rest: missing node ", req)
			ok = false
	var anim := n.get_node_or_null("ControlRoot/Visuals/Anim") as AnimationPlayer
	if anim == null or not anim.has_animation("idle"):
		print("FAIL rest: missing idle animation")
		ok = false
	else:
		print("rest: animations=", anim.get_animation_list(), " autoplay=", anim.autoplay)
	var hitbox := n.get_node_or_null("ControlRoot/Hitbox") as Control
	if hitbox != null:
		print("rest: hitbox=", hitbox.position, " size=", hitbox.size)
	var body := n.get_node_or_null("ControlRoot/Visuals/Pivot/Body") as Sprite2D
	if body != null and body.texture != null:
		print("rest: body texture=", body.texture.get_size())
	n.free()
	return ok


func _check_merchant() -> bool:
	var path := "res://Selee/images/scenes/merchant/selee_merchant.tscn"
	var packed := load(path) as PackedScene
	if packed == null:
		print("FAIL merchant: cannot load scene")
		return false
	var n := packed.instantiate()
	var ok := true
	for req in ["Visuals/Pivot/Body", "Visuals/Anim"]:
		if n.get_node_or_null(req) == null:
			print("FAIL merchant: missing node ", req)
			ok = false
	var anim := n.get_node_or_null("Visuals/Anim") as AnimationPlayer
	if anim == null or not anim.has_animation("idle") or not anim.has_animation("die"):
		print("FAIL merchant: missing idle/die animation")
		ok = false
	else:
		print("merchant: animations=", anim.get_animation_list(), " autoplay=", anim.autoplay)
	for arm in ["point", "rock", "paper", "scissors"]:
		var p := "res://Selee/images/charui/multiplayer_hand_selee_%s.png" % arm
		if not ResourceLoader.exists(p):
			print("FAIL hands: missing ", p)
			ok = false
		else:
			var tex := load(p) as Texture2D
			if tex == null or tex.get_size() != Vector2(424, 1200):
				print("FAIL hands: bad texture ", p)
				ok = false
	print("hands: 4 textures 424x1200 checked")
	var body := n.get_node_or_null("Visuals/Pivot/Body") as Sprite2D
	if body != null and body.texture != null:
		print("merchant: body texture=", body.texture.get_size())
	n.free()
	return ok


func _init() -> void:
	var ok := _check_rest()
	ok = _check_merchant() and ok
	print("VALIDATION ", "PASS" if ok else "FAIL")
	quit(0 if ok else 1)
