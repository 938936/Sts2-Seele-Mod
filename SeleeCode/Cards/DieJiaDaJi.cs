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

public class DieJiaDaJi() : SeleeCard(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy)
{
    protected override HashSet<CardTag> CanonicalTags => new HashSet<CardTag> { CardTag.Strike };

    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<LiangZiDieJiaPower>()];

    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new DamageVar(9m, ValueProp.Move),
        new PowerVar<LiangZiDieJiaPower>(2),
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");
        var presentation = LocalContext.IsMe(base.Owner)
            ? DieJiaDaJiPresentation.Create(base.Owner.Creature, cardPlay.Target)
            : null;

        try
        {
            await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
                .FromCard(this, cardPlay).Targeting(cardPlay.Target)
                .WithHitFx()
                .WithHitVfxNode(target =>
                {
                    presentation?.BeginStrike(target);
                    return null;
                })
                .BeforeDamage(async () =>
                {
                    if (presentation != null)
                    {
                        await presentation.WaitStrikeAsync();
                    }
                    presentation?.Impact();
                })
                .Execute(choiceContext);

            presentation?.BeginSuperposition();
            if (presentation != null)
            {
                await presentation.WaitSuperpositionAsync();
            }
            presentation?.ApplySuperposition();
            await PowerCmd.Apply<LiangZiDieJiaPower>(choiceContext, base.Owner.Creature, DynamicVars["LiangZiDieJiaPower"].BaseValue, base.Owner.Creature, this);

            if (presentation != null)
            {
                await presentation.WaitAfterglowAsync();
            }
        }
        finally
        {
            presentation?.Complete();
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(3m);
    }
}
