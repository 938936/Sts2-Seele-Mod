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

public class YongHengDengYuYiShun() : SeleeCard(0, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Innate, CardKeyword.Exhaust];

    protected override IEnumerable<IHoverTip> ExtraHoverTips => [
        HoverTipFactory.FromPower<LiangZiDieJiaPower>(),
        HoverTipFactory.FromPower<LiangZiTanSuoPower>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new DamageVar(10m, ValueProp.Move),
        new PowerVar<LiangZiDieJiaPower>(2),
        new PowerVar<LiangZiTanSuoPower>(2),
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");

        // Presentation: time freezes while a giant supernova and astrolabe clock grow above the
        // caster (0.52s). On the damage frame a razor-thin starlight line flashes through the target
        // and the frozen clock shatters. Superposition glints then gather on the caster and the
        // collapse seal closes on the target, timed with the two powers below.
        var presentation = LocalContext.IsMe(base.Owner)
            ? YongHengYiShunPresentation.Create(base.Owner.Creature, cardPlay.Target)
            : null;

        try
        {
            if (presentation != null)
            {
                await presentation.WaitWindupAsync();
            }

            await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
                .FromCard(this, cardPlay).Targeting(cardPlay.Target)
                // The starlight line and supernova burst are this card's attack visual: no scythe swing or hit spark.
                .WithAttackerAnim(null, 0f)
                .WithHitFx()
                .BeforeDamage(() =>
                {
                    presentation?.Impact();
                    return Task.CompletedTask;
                })
                .Execute(choiceContext);

            presentation?.StartBlessing();
            if (presentation != null)
            {
                await presentation.WaitBlessingAsync();
            }
            await PowerCmd.Apply<LiangZiDieJiaPower>(choiceContext, base.Owner.Creature, DynamicVars["LiangZiDieJiaPower"].BaseValue, base.Owner.Creature, this);

            presentation?.StartCollapse();
            if (presentation != null)
            {
                await presentation.WaitCollapseAsync();
            }
            await PowerCmd.Apply<LiangZiTanSuoPower>(choiceContext, cardPlay.Target, DynamicVars["LiangZiTanSuoPower"].BaseValue, base.Owner.Creature, this);

            if (presentation != null)
            {
                await presentation.WaitTailAsync();
            }
        }
        finally
        {
            // Interrupted before the cut (or during the feedback beats): cut every sound and free all VFX.
            presentation?.Abort();
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(4m);
        DynamicVars["LiangZiDieJiaPower"].UpgradeValueBy(1m);
        DynamicVars["LiangZiTanSuoPower"].UpgradeValueBy(1m);
    }
}
