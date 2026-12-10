using BaseLib.Extensions;
using Selee.SeleeCode.Audio;
using Selee.SeleeCode.Extensions;
using Selee.SeleeCode.Powers;
using Selee.SeleeCode.Vfx;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;

namespace Selee.SeleeCode.Cards;

public class DanShengZhongMo() : SeleeCard(1, CardType.Attack, CardRarity.Rare, TargetType.AllEnemies)
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new DamageVar(9m, ValueProp.Move),
        new DynamicVar("MaxHpPercent", 10m),
    ];
    
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [
        HoverTipFactory.FromPower<LiangZiTanSuoPower>()
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var collapsedEnemies = base.CombatState!.HittableEnemies
            .Where(enemy => enemy.HasPower<LiangZiTanSuoPower>())
            .ToList();

        await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .TargetingAllOpponents(base.CombatState!)
            .BeforeDamage(async () =>
            {
                DanShengZhongMoFx.PlaySweep(base.CombatState!);
                await Cmd.Wait(0.14f);
            })
            .Execute(choiceContext);

        if (!collapsedEnemies.Any(enemy => !enemy.IsDead))
        {
            return;
        }

        // Brief beat after the sweep, then the quantum-collapsed enemies get their X cut.
        await Cmd.Wait(0.26f);

        foreach (var enemy in collapsedEnemies)
        {
            if (!enemy.IsDead)
            {
                DanShengZhongMoFx.PlayCrossSlash(enemy);
            }
        }

        SeleeAudio.PlayBloodSlash();
        await Cmd.Wait(0.08f);

        foreach (var enemy in collapsedEnemies)
        {
            if (enemy.IsDead)
            {
                continue;
            }

            int hpLoss = Math.Max((int)Math.Floor((decimal)enemy.MaxHp * DynamicVars["MaxHpPercent"].BaseValue / 100m), 1);
            await CreatureCmd.Damage(choiceContext, enemy, hpLoss, ValueProp.Unblockable | ValueProp.Unpowered, base.Owner.Creature, this, cardPlay);
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(3m);
        DynamicVars["MaxHpPercent"].UpgradeValueBy(5m);
    }
}
