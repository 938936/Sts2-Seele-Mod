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

namespace Selee.SeleeCode.Cards;

public class HaiYongShengXi() : SeleeCard(1, CardType.Skill, CardRarity.Common, TargetType.Self)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [SeleeCardKeyword.XingHuanBaoFa];

    protected override IEnumerable<IHoverTip> ExtraHoverTips => [
        HoverTipFactory.FromPower<XingHuanNengJiPower>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new PowerVar<XingHuanNengJiPower>(20),
        new CardsVar(2),
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        // The card effect resolves immediately when played: gain 星环能级 and draw the cards now.
        // The 1.5s tide / star-ring performance is a fire-and-forget director on the room's VFX
        // container; it runs on its own clock and frees itself, so it never delays the effect.
        //
        // Probe with a negligible 10ms Cmd.Wait: in instant fast mode (including the solver's
        // instant deployment) the game's Wait returns an already-completed Task synchronously, so
        // we skip the performance entirely; in normal / fast play the performance starts right
        // away and the effect follows after the 10ms probe.
        Task waitProbe = Cmd.Wait(0.01f);
        if (!waitProbe.IsCompleted)
        {
            if (LocalContext.IsMe(base.Owner))
            {
                HaiYongShengXiPresentation.Create(base.Owner.Creature, (int)DynamicVars.Cards.BaseValue);
            }
            await waitProbe;
        }

        await PowerCmd.Apply<XingHuanNengJiPower>(choiceContext, base.Owner.Creature, DynamicVars["XingHuanNengJiPower"].BaseValue, base.Owner.Creature, this);
        await CardPileCmd.Draw(choiceContext, DynamicVars.Cards.BaseValue, base.Owner);
    }

    protected override void OnUpgrade()
    {
        DynamicVars["XingHuanNengJiPower"].UpgradeValueBy(5m);
        DynamicVars.Cards.UpgradeValueBy(1m);
    }
}
