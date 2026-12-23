using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;

namespace Selee.SeleeCode.Patch;

/// <summary>
/// The merchant room scene is a plain Node2D converted to NMerchantCharacter by BaseLib.
/// BaseLib's own NMerchantCharacter patches only skip the vanilla Spine playback for nodes
/// created through NodeFactory.CreateFromScene; scenes auto-converted on PackedScene.Instantiate
/// are not flagged, so vanilla _Ready/PlayAnimation would still build a MegaSprite from our
/// non-Spine Visuals child and throw. These prefixes are scoped to our Selee merchant scene
/// (identified by its Visuals/Anim AnimationPlayer) and forward playback to that AnimationPlayer.
/// </summary>
[HarmonyPatch(typeof(NMerchantCharacter))]
public static class SeleeMerchantCharacterPatch
{
    private const string AnimPath = "Visuals/Anim";

    private static AnimationPlayer? GetAnim(NMerchantCharacter node)
    {
        // NMerchantCharacterFactory uses a flexible structure: the source scene root
        // ("SeleeMerchant") is kept as a child of the converted NMerchantCharacter.
        return node.GetNodeOrNull<AnimationPlayer>("SeleeMerchant/" + AnimPath)
            ?? node.GetNodeOrNull<AnimationPlayer>(AnimPath)
            ?? node.FindChild("Anim", recursive: true, owned: false) as AnimationPlayer;
    }

    [HarmonyPatch(nameof(NMerchantCharacter._Ready))]
    [HarmonyPrefix]
    private static bool SkipVanillaReady(NMerchantCharacter __instance)
    {
        // AnimationPlayer autoplay = "idle" already starts the relaxed loop.
        return GetAnim(__instance) == null;
    }

    [HarmonyPatch(nameof(NMerchantCharacter.PlayAnimation))]
    [HarmonyPrefix]
    private static bool PlayCustomAnimation(NMerchantCharacter __instance, string anim, bool loop)
    {
        AnimationPlayer? player = GetAnim(__instance);
        if (player == null) return true;

        string[] candidates = anim switch
        {
            "relaxed_loop" => ["idle", "Idle", "relaxed_loop"],
            "die" => ["die", "Die"],
            _ => [anim],
        };
        foreach (string name in candidates)
        {
            if (!player.HasAnimation(name)) continue;
            if (player.CurrentAnimation == name) player.Stop();
            player.Play(name);
            return false;
        }
        if (player.HasAnimation("idle")) player.Play("idle");
        return false;
    }
}
