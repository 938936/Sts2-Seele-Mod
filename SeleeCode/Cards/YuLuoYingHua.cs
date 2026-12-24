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

public class YuLuoYingHua() : SeleeCard(1, CardType.Attack, CardRarity.Uncommon, TargetType.AllEnemies)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [SeleeCardKeyword.XingHuanBaoFa];

    protected override IEnumerable<IHoverTip> ExtraHoverTips => [
        HoverTipFactory.FromPower<JianBingDongNengPower>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new DamageVar(4m, ValueProp.Move),
        new PowerVar<JianBingDongNengPower>(1),
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        // Presentation: cyan feathers swirl up around the caster, then ONE fast light beam falls
        // from the sky onto the middle of the enemy row (0.36s). On the damage frame it becomes ONE
        // shared pale-blue splash burst wide enough to cover every enemy. If 简并动能 is granted,
        // a vertical cyan light pillar rises behind the caster and peaks before the power applies.
        bool grantsDongNeng = !base.Owner.Creature.HasPower<XingHuanBaoFaPower>();
        var presentation = LocalContext.IsMe(base.Owner)
            ? YuLuoYingHuaPresentation.Create(base.Owner.Creature, base.CombatState!)
            : null;

        try
        {
            if (presentation != null)
            {
                await presentation.WaitFallAsync();
            }

            await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
                .FromCard(this, cardPlay).TargetingAllOpponents(base.CombatState!)
                // The sky beam and splash burst are this card's attack visual: no sword swing or hit spark.
                .WithAttackerAnim(null, 0f)
                .WithHitFx()
                .BeforeDamage(() =>
                {
                    presentation?.Impact();
                    return Task.CompletedTask;
                })
                .Execute(choiceContext);

            if (grantsDongNeng)
            {
                presentation?.StartBlessing();
                if (presentation != null)
                {
                    await presentation.WaitBlessingAsync();
                }

                await PowerCmd.Apply<JianBingDongNengPower>(choiceContext, base.Owner.Creature, DynamicVars["JianBingDongNengPower"].BaseValue, base.Owner.Creature, this);

                if (presentation != null)
                {
                    await presentation.WaitAfterBlessingAsync();
                }
            }
            else if (presentation != null)
            {
                await presentation.WaitAftermathAsync();
            }
        }
        finally
        {
            // Interrupted before the hit: cut the cast sound and drop the falling beam.
            presentation?.Abort();
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(2m);
        DynamicVars["JianBingDongNengPower"].UpgradeValueBy(1m);
    }
}
