using BaseLib.Extensions;
using Selee.SeleeCode.Extensions;
using Selee.SeleeCode.Patch;
using Selee.SeleeCode.Powers;
using Selee.SeleeCode.Vfx;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace Selee.SeleeCode.Cards;

public class KuaGuoHeiYeDeChenXi() : SeleeCard(3, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [SeleeCardKeyword.DieJiaX];

    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new DamageVar(30m, ValueProp.Move),
        new DynamicVar("DieJiaCount", 3m),
        new DynamicVar("EnergyReduction", 2m),
    ];

    protected override bool ShouldGlowGoldInternal =>
        (base.Owner.Creature.GetPower<LiangZiDieJiaPower>()?.Amount ?? 0) >= DynamicVars["DieJiaCount"].IntValue;

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");

        // Presentation: a blue phantom scythe swings down and drags a semicircular blade light onto
        // the target 0.42s after the play; the impact flash, the heavy hit sound and the damage all
        // land on that same frame.
        var presentation = LocalContext.IsMe(base.Owner)
            ? KuaGuoHeiYeDeChenXiPresentation.Create(cardPlay.Target)
            : null;

        try
        {
            if (presentation != null)
            {
                await presentation.WaitSwingAsync();
            }

            await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
                .FromCard(this, cardPlay).Targeting(cardPlay.Target)
                // The blade light is this card's attack visual; no vanilla slash spark on top.
                .WithHitFx()
                .BeforeDamage(() =>
                {
                    presentation?.Impact();
                    return Task.CompletedTask;
                })
                .Execute(choiceContext);

            if (presentation != null)
            {
                await presentation.WaitDissolveAsync();
            }
        }
        finally
        {
            // Interrupted before the hit: cut the swing sound and drop the weapon.
            presentation?.Abort();
        }

        var dieJiaPower = base.Owner.Creature.GetPower<LiangZiDieJiaPower>();
        if (dieJiaPower != null && dieJiaPower.Amount >= DynamicVars["DieJiaCount"].IntValue)
        {
            await PowerCmd.ModifyAmount(choiceContext, dieJiaPower, 1 - DynamicVars["DieJiaCount"].IntValue, Owner.Creature, this);
            await SeleeHook.AfterDieJiaTrigger(Owner, this, choiceContext);
        }
    }

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        modifiedCost = originalCost;
        if (card != this) return false;
        var dieJiaPower = base.Owner.Creature.GetPower<LiangZiDieJiaPower>();
        if (dieJiaPower == null || dieJiaPower.Amount < DynamicVars["DieJiaCount"].IntValue) return false;
        if (card.Pile?.Type != PileType.Hand && card.Pile?.Type != PileType.Play) return false;
        modifiedCost = originalCost - DynamicVars["EnergyReduction"].BaseValue;
        if (modifiedCost < 0m) modifiedCost = 0m;
        return true;
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(10m);
    }
}
