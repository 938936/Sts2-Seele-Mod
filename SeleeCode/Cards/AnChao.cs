using BaseLib.Extensions;
using Selee.SeleeCode.Extensions;
using Selee.SeleeCode.Vfx;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;

namespace Selee.SeleeCode.Cards;

public class AnChao() : SeleeCard(1, CardType.Attack, CardRarity.Common, TargetType.RandomEnemy)
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new DynamicVar("HpLoss", 2m),
        new DamageVar(3m, ValueProp.Move),
        new DynamicVar("HitCount", 5m),
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CreatureCmd.Damage(choiceContext, base.Owner.Creature, DynamicVars["HpLoss"].BaseValue, ValueProp.Unblockable | ValueProp.Unpowered | ValueProp.Move, this,cardPlay);

        // Presentation: one crimson ring orb ricochets between the randomly chosen targets, once per
        // hit. WithHitVfxNode is called for each hit with that hit's random target, so the orb bounces
        // to the real target; BeforeDamage waits out the arc, then the impact flash, the hit sound
        // and the damage all land on the same frame.
        bool isLocal = LocalContext.IsMe(base.Owner);
        AnChaoPresentation? presentation = null;
        try
        {
            await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
                .WithHitCount(base.DynamicVars["HitCount"].IntValue)
                .FromCard(this, cardPlay)
#pragma warning disable CS8604
                .TargetingRandomOpponents(base.CombatState)
#pragma warning restore CS8604
                // The bouncing ring is this card's attack visual; no vanilla slash spark on top.
                .WithHitFx()
                .WithHitVfxNode(target =>
                {
                    if (isLocal)
                    {
                        presentation ??= AnChaoPresentation.Create(base.Owner.Creature);
                        presentation?.NextBounce(target);
                    }
                    return null;
                })
                .BeforeDamage(async () =>
                {
                    if (presentation == null) return;
                    await presentation.WaitBounceAsync();
                    presentation.Impact();
                })
                .Execute(choiceContext);
        }
        finally
        {
            // Finished after the last hit: fade the orb out. Interrupted early: abort cleanly.
            presentation?.Complete();
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(1m);
    }
}
