using BaseLib.Extensions;
using Selee.SeleeCode.Extensions;
using Selee.SeleeCode.Patch;
using Selee.SeleeCode.Powers;
using Selee.SeleeCode.Vfx;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;

namespace Selee.SeleeCode.Cards;

public class SuHuiHaiYuDeYaoLan() : SeleeCard(0, CardType.Attack, CardRarity.Rare, TargetType.AllEnemies)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [SeleeCardKeyword.XingHuanBaoFa];

    protected override IEnumerable<IHoverTip> ExtraHoverTips => [
        HoverTipFactory.FromPower<JianBingDongNengPower>(),
        HoverTipFactory.FromPower<XingHuanNengJiPower>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new DamageVar(20m, ValueProp.Move),
        new DynamicVar("NengJiPerDongNeng", 10m),
        new CardsVar(1)
    ];

    protected override bool IsPlayable =>
        base.Owner != null && base.Owner.Creature.HasPower<XingHuanBaoFaPower>();

    protected override bool ShouldGlowGoldInternal =>
        base.Owner != null && base.Owner.Creature.HasPower<XingHuanBaoFaPower>();

    public int dongNengAmount = 0;

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        // Presentation: the background darkens and the caster fades out while the theme line plays,
        // a single tear condenses above the middle of the enemy row and falls for 2.8s, and the
        // impact turns it into one pale-blue shockwave; everything then dissolves within a second.
        var presentation = LocalContext.IsMe(base.Owner)
            ? SuHuiHaiYuDeYaoLanPresentation.Create(base.Owner.Creature, base.CombatState!)
            : null;

        try
        {
            if (presentation != null)
            {
                await presentation.WaitFallAsync();
            }

            await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
                .FromCard(this, cardPlay).TargetingAllOpponents(base.CombatState!)
                // The tear burst is this card's attack visual: no sword swing or hit spark on top.
                .WithAttackerAnim(null, 0f)
                .WithHitFx()
                .BeforeDamage(() =>
                {
                    // Impact frame: shockwave, impact sound and damage all land together.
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
            // Interrupted mid-fall: drop the tear and restore the caster immediately.
            presentation?.Abort();
        }

        var dongNengPower = base.Owner.Creature.GetPower<JianBingDongNengPower>();
        dongNengAmount = dongNengPower?.Amount ?? 0;

        await PowerCmd.Remove<XingHuanBaoFaPower>(base.Owner.Creature);
        if (dongNengAmount > 0)
        {
            decimal nengJiGain = dongNengAmount * DynamicVars["NengJiPerDongNeng"].BaseValue;
            await SeleeHook.AfterGongMingTrigger(base.Owner, this, choiceContext);
            await PowerCmd.Apply<XingHuanNengJiPower>(choiceContext, base.Owner.Creature, nengJiGain, base.Owner.Creature, this);
            await CardPileCmd.Draw(choiceContext, dongNengAmount * DynamicVars.Cards.IntValue, Owner);
        }
    }
    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(8m);
    }
}
