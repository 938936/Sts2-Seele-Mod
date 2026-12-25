using BaseLib.Extensions;
using Selee.SeleeCode.Extensions;
using Selee.SeleeCode.Vfx;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using Selee.SeleeCode.Powers;

namespace Selee.SeleeCode.Cards;

public class LiangZiHua() : SeleeCard(1, CardType.Skill, CardRarity.Basic, TargetType.Self)
{
    public override bool GainsBlock => true;

    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<LiangZiDieJiaPower>()];

    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new BlockVar(6m, ValueProp.Move),
        new PowerVar<LiangZiDieJiaPower>(2),
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        // Presentation: ribbons and a qubit lattice build for 0.312s, then the crystalline hex
        // shield snaps shut (and the SFX lands its lock) on the same frame Block and Quantum
        // Superposition are gained. The whole run lasts 0.78s.
        var presentation = LocalContext.IsMe(base.Owner)
            ? LiangZiHuaPresentation.Create(base.Owner.Creature)
            : null;

        try
        {
            if (presentation != null)
            {
                await presentation.WaitBuildAsync();
            }

            // Impact frame: the shield, shock ring, orbit rings and qubit burst start together
            // with the card's Block and Quantum Superposition.
            presentation?.Impact();

            await CreatureCmd.GainBlock(base.Owner.Creature, base.DynamicVars.Block, cardPlay);
            await PowerCmd.Apply<LiangZiDieJiaPower>(choiceContext, base.Owner.Creature, DynamicVars["LiangZiDieJiaPower"].BaseValue, base.Owner.Creature, this);

            if (presentation != null)
            {
                await presentation.WaitFinishAsync();
            }
        }
        finally
        {
            // Interrupted before the 0.78s run finished: drop the ribbons, lattice and sound.
            presentation?.Abort();
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Block.UpgradeValueBy(3m);
    }
}
