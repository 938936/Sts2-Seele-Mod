using BaseLib.Extensions;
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

public class DiaoLingZhiWeiShengKai() : SeleeCard(1, CardType.Power, CardRarity.Rare, TargetType.Self)
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [
        HoverTipFactory.FromPower<YuHePower>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new DynamicVar("HpLoss", 6m),
        new PowerVar<YuHePower>(6),
        new PowerVar<DiaoLingZhiWeiShengKaiPower>(8),
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        // Presentation: the theme line plays and a small blood drop falls from above her; it hits
        // after 0.5s in the same frame the HP loss is settled, a white flower then blooms around
        // her, and only when the 2.8s run is over does she gain the powers.
        var presentation = LocalContext.IsMe(base.Owner)
            ? DiaoLingZhiWeiShengKaiPresentation.Create(base.Owner.Creature)
            : null;

        try
        {
            if (presentation != null)
            {
                await presentation.WaitDropAsync();
            }

            // Impact frame: the drop splashes, the flower starts to bloom and she loses the HP.
            presentation?.Impact();
            await CreatureCmd.Damage(choiceContext, base.Owner.Creature, DynamicVars["HpLoss"].BaseValue, ValueProp.Unblockable | ValueProp.Unpowered | ValueProp.Move, this, cardPlay);

            if (presentation != null)
            {
                await presentation.WaitBloomAsync();
            }
        }
        finally
        {
            // Interrupted before the bloom ran its course: drop the flower and cut the line.
            presentation?.Abort();
        }

        await PowerCmd.Apply<YuHePower>(choiceContext, base.Owner.Creature, DynamicVars["YuHePower"].BaseValue, base.Owner.Creature, this);
        await PowerCmd.Apply<DiaoLingZhiWeiShengKaiPower>(choiceContext, base.Owner.Creature, DynamicVars["DiaoLingZhiWeiShengKaiPower"].BaseValue, base.Owner.Creature, this);
    }

    protected override void OnUpgrade()
    {
        DynamicVars["YuHePower"].UpgradeValueBy(3m);
        DynamicVars["DiaoLingZhiWeiShengKaiPower"].UpgradeValueBy(4m);
    }
}
