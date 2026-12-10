using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using Selee.SeleeCode.Character;

namespace Selee.SeleeCode.Patch;

/*
 * 希儿的战斗形象是 Godot 动画场景（idle / attack / cast / hurt / die），
 * 由 BaseLib 的 CustomAnimation 补丁把 CreatureAnimator 的触发器转发给 AnimationPlayer。
 *
 * 攻击动画由 AttackCommand 自动触发（"Attack"），受伤/死亡由 CreatureCmd 触发；
 * 但 "Cast" / "PowerUp" 在原版卡牌里是每张牌在 OnPlay 里自己 await 的，
 * 本模组的卡牌没有逐个调用，因此这里统一为希儿的技能牌/能力牌补上施法动画。
 * 不等待动画，避免影响卡牌结算时序。
 */
[HarmonyPatch(typeof(CardModel), nameof(CardModel.OnPlayWrapper))]
internal static class SeleeCardCastAnimationPatch
{
    [HarmonyPrefix]
    private static void TriggerCastAnimation(CardModel __instance)
    {
        if (__instance?.Owner?.Character is not global::Selee.SeleeCode.Character.Selee)
        {
            return;
        }

        var creature = __instance.Owner.Creature;
        if (creature == null || creature.IsDead)
        {
            return;
        }

        string? trigger = __instance.Type switch
        {
            CardType.Skill => "Cast",
            CardType.Power => "PowerUp",
            _ => null
        };
        if (trigger == null)
        {
            return;
        }

        TaskHelper.RunSafely(CreatureCmd.TriggerAnim(creature, trigger, 0f));
    }
}
