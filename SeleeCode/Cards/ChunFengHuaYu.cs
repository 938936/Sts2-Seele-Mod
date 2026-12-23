using BaseLib.Extensions;
using Selee.SeleeCode.Extensions;
using Selee.SeleeCode.Patch;
using Selee.SeleeCode.Powers;
using Selee.SeleeCode.Vfx;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace Selee.SeleeCode.Cards;

public class ChunFengHuaYu() : SeleeCard(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self)
{
    public override bool GainsBlock => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords => [SeleeCardKeyword.XingHuanBaoFa, SeleeCardKeyword.DieJia];

    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new CalculationBaseVar(6m),
        new CalculationExtraVar(4m),
        new CalculatedBlockVar( ValueProp.Move).WithMultiplier((CardModel card, Creature? _) => card.Owner.Creature.HasPower<LiangZiDieJiaPower>()?1m:0m),
        new DynamicVar("XingHuanNengJi", 15m),
        new DynamicVar("DieJiaXingHuanNengJi", 20m),
    ];

    protected override bool ShouldGlowGoldInternal =>
        base.Owner != null && base.Owner.Creature.HasPower<LiangZiDieJiaPower>();

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        // Presentation: the spring breeze and rain play for 1.6s; the blessing frame at 0.55s
        // (chime, halo, ripples, sprouts) lands together with the Block and Ring Energy.
        var presentation = LocalContext.IsMe(base.Owner)
            ? ChunFengHuaYuPresentation.Create(base.Owner.Creature)
            : null;

        decimal nengJi = DynamicVars["XingHuanNengJi"].BaseValue;

        var dieJiaPower = base.Owner.Creature.GetPower<LiangZiDieJiaPower>();
        if (dieJiaPower != null)
        {
            nengJi += DynamicVars["DieJiaXingHuanNengJi"].BaseValue;
        }

        try
        {
            if (presentation != null)
            {
                await presentation.WaitBreezeAsync();
            }

            // Blessing frame: the chime and the halo/ripple/sprout burst start in the same frame
            // the card gains its Block and Ring Energy.
            presentation?.Impact();

            await CreatureCmd.GainBlock(base.Owner.Creature, DynamicVars.CalculatedBlock.Calculate(cardPlay.Target), ValueProp.Move, cardPlay);
            await PowerCmd.Apply<XingHuanNengJiPower>(choiceContext, base.Owner.Creature, nengJi, base.Owner.Creature, this);

            if (dieJiaPower != null)
            {
                await SeleeHook.AfterDieJiaTrigger(Owner, this, choiceContext);
            }

            if (presentation != null)
            {
                await presentation.WaitFinishAsync();
            }
        }
        finally
        {
            // Interrupted before the 1.6s run finished: drop the wind, rain and sound.
            presentation?.Abort();
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.CalculationBase.UpgradeValueBy(2m);
        DynamicVars.CalculationExtra.UpgradeValueBy(2m);
        DynamicVars["DieJiaXingHuanNengJi"].UpgradeValueBy(10m);
    }
}
