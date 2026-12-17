using Godot;
using BaseLib.Extensions;
using Selee.SeleeCode.Extensions;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using Selee.SeleeCode.Vfx;

namespace Selee.SeleeCode.Cards;

public class TianZhuiDeXingHui() : SeleeCard(1, CardType.Attack, CardRarity.Rare, TargetType.RandomEnemy)
{
    private decimal _extraDamageFromPlays;
    private decimal _extraHitCountFromPlays;

    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new DamageVar(7m, ValueProp.Move),
        new DynamicVar("HitCount", 1m),
        new DynamicVar("Increase", 1m),
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        bool isLocal = LocalContext.IsMe(base.Owner);
        TianZhuiDeXingHuiMeteorVfx? pendingMeteor = null;
        try
        {
            await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
                .WithHitCount(base.DynamicVars["HitCount"].IntValue)
                .FromCard(this, cardPlay)
#pragma warning disable CS8604
                .TargetingRandomOpponents(base.CombatState)
#pragma warning restore CS8604
                // The red meteor is this card's attack visual; no vanilla slash spark on top.
                .WithHitFx()
                // Called once per hit with the randomly chosen target: spawn that hit's meteor and
                // play its sound. The meteor is added to the combat VFX container directly.
                .WithHitVfxNode(target =>
                {
                    if (isLocal)
                    {
                        pendingMeteor = TianZhuiDeXingHuiMeteorVfx.Create(target);
                    }
                    return null;
                })
                // Per hit: let the meteor fall for 0.33s, then land on the same frame as the damage.
                .BeforeDamage(async () =>
                {
                    if (pendingMeteor == null) return;
                    await Cmd.Wait(TianZhuiDeXingHuiMeteorVfx.FallSeconds);
                    var meteor = pendingMeteor;
                    pendingMeteor = null;
                    if (GodotObject.IsInstanceValid(meteor))
                    {
                        meteor.Impact();
                    }
                })
                .Execute(choiceContext);
        }
        finally
        {
            pendingMeteor?.Abort();
        }

        base.DynamicVars.Damage.BaseValue += base.DynamicVars["Increase"].BaseValue;
        _extraDamageFromPlays += base.DynamicVars["Increase"].BaseValue;
        base.DynamicVars["HitCount"].BaseValue += base.DynamicVars["Increase"].BaseValue;
        _extraHitCountFromPlays += base.DynamicVars["Increase"].BaseValue;
    }

    protected override void AfterDowngraded()
    {
        base.AfterDowngraded();
        base.DynamicVars.Damage.BaseValue += _extraDamageFromPlays;
        base.DynamicVars["HitCount"].BaseValue += _extraHitCountFromPlays;
    }

    protected override void OnUpgrade()
    {
        DynamicVars["HitCount"].UpgradeValueBy(1m);
    }
}
