using BaseLib.Extensions;
using Selee.SeleeCode.Extensions;
using Selee.SeleeCode.Patch;
using Selee.SeleeCode.Powers;
using Selee.SeleeCode.Vfx;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace Selee.SeleeCode.Cards;

public class FeiYangDiHen() : SeleeCard(3, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy), ISeleeHook
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [SeleeCardKeyword.GongMing];

    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new DamageVar(7m, ValueProp.Move),
        new DynamicVar("HitCount", 3m),
    ];

    protected override bool ShouldGlowGoldInternal =>
        base.Owner.Creature.HasPower<JianBingDongNengPower>();

    public Task AfterGongMingTrigger(Player owner, CardModel triggerCard, PlayerChoiceContext? choiceContext = null)
    {
        if (owner == Owner)
        {
            base.EnergyCost.AddThisCombat(-1);
        }
        return Task.CompletedTask;
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");

        // Presentation: a small ripple gathers at the caster's hand, then each of the three hits
        // materialises a cyan water-crescent slash directly on the target (down-right, up-right,
        // then a wide purifying slash). No projectile or flight trail; each slash's burst, hit
        // sound and damage land together 0.09s later, keeping the hits at 75% of the old pace.
        var presentation = LocalContext.IsMe(base.Owner)
            ? FeiYangDiHenPresentation.Create(base.Owner.Creature, cardPlay.Target)
            : null;

        try
        {
            if (presentation != null)
            {
                await presentation.WaitCastAsync();
            }

            await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
                .WithHitCount(DynamicVars["HitCount"].IntValue)
                .FromCard(this, cardPlay).Targeting(cardPlay.Target)
                // The direct water crescents are this card's attack visual; no vanilla slash spark.
                .WithHitFx()
                .WithHitVfxNode(target =>
                {
                    presentation?.BeginStrike(target);
                    return null;
                })
                .BeforeDamage(async () =>
                {
                    if (presentation == null) return;
                    await presentation.WaitStrikeAsync();
                    presentation.Impact();
                })
                .Execute(choiceContext);

            if (presentation != null)
            {
                await presentation.WaitAfterglowAsync();
            }
        }
        finally
        {
            // Finished after the hits: let the bursts dissolve. Interrupted mid-wave: abort cleanly.
            presentation?.Complete();
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(2m);
    }
}
