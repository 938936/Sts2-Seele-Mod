using BaseLib.Extensions;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using Selee.SeleeCode.Extensions;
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

public class JiJiuXunLian() : SeleeCard(0, CardType.Skill, CardRarity.Common, TargetType.Self)
{
    public override bool GainsBlock => true;

    protected override IEnumerable<IHoverTip> ExtraHoverTips => [
        HoverTipFactory.FromPower<YuHePower>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new BlockVar(3m, ValueProp.Move),
        new PowerVar<YuHePower>(2),
    ];
    protected override bool ShouldGlowGoldInternal => !HasBeenPlayedThisTurn;
    private bool HasBeenPlayedThisTurn => CombatManager.Instance.History.CardPlaysFinished.Any((CardPlayFinishedEntry e) => e.CardPlay.Card == this && e.HappenedThisTurn(base.CombatState));

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        bool firstPlayThisTurn = !HasBeenPlayedThisTurn;

        // Gameplay stays immediate for this zero-cost common card. The 1.16s wrap / protection
        // performance (1.58s with the first-play healing bloom) is an autonomous room director.
        // Probe with Cmd.Wait so Instant mode (including solver deployment) skips the presentation.
        Task waitProbe = Cmd.Wait(0.01f);
        if (!waitProbe.IsCompleted)
        {
            if (LocalContext.IsMe(base.Owner))
            {
                JiJiuXunLianPresentation.Create(base.Owner.Creature, firstPlayThisTurn);
            }
            await waitProbe;
        }

        await CreatureCmd.GainBlock(base.Owner.Creature, base.DynamicVars.Block, cardPlay);
        if (firstPlayThisTurn)
        {
            await PowerCmd.Apply<YuHePower>(choiceContext, base.Owner.Creature, DynamicVars["YuHePower"].BaseValue, base.Owner.Creature, this);
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(1m);
        DynamicVars["YuHePower"].UpgradeValueBy(2m);
    }
}
