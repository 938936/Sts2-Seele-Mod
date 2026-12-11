using BaseLib.Extensions;
using Selee.SeleeCode.Extensions;
using Selee.SeleeCode.Patch;
using Selee.SeleeCode.Powers;
using Selee.SeleeCode.Vfx;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace Selee.SeleeCode.Cards;

public class HuaXuWeiShi() : SeleeCard(1, CardType.Attack, CardRarity.Ancient, TargetType.AnyEnemy)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [SeleeCardKeyword.DieJia];

    protected override IEnumerable<IHoverTip> ExtraHoverTips => [
        HoverTipFactory.FromPower<LiangZiTanSuoPower>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new CalculationBaseVar(12m),
        new ExtraDamageVar(20m),
        new CalculatedDamageVar(ValueProp.Move)
            .WithMultiplier((CardModel card, Creature? _) => card.Owner.Creature.HasPower<LiangZiDieJiaPower>()?1m:0m),
        new DynamicVar("DieJiaLiangZiTanSuoPower", 2m),
    ];

    protected override bool ShouldGlowGoldInternal =>
        base.Owner != null && base.Owner.Creature.HasPower<LiangZiDieJiaPower>();

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");
        var dieJiaPower = base.Owner.Creature.GetPower<LiangZiDieJiaPower>();

        // Presentation: the white laser leaves her right hand now and reaches the target center
        // after 0.75s; the impact stops the firing sound, plays the hit sound, spawns the spherical
        // burst and lands the damage in the same frame.
        var presentation = HuaXuWeiShiPresentation.Create(base.Owner.Creature, cardPlay.Target);
        try
        {
            // The laser flies for 0.75s before it lands on the target center.
            if (presentation != null)
            {
                await presentation.WaitTravelAsync();
            }

            await DamageCmd.Attack(DynamicVars.CalculatedDamage)
                .FromCard(this, cardPlay).Targeting(cardPlay.Target)
                // The laser is this card's attack visual; no sword swing or slash spark on top.
                .WithAttackerAnim(null, 0f)
                .WithHitFx(null)
                .BeforeDamage(() =>
                {
                    // Impact frame: cut the firing sound, play the hit sound, burst, then damage.
                    presentation?.Impact();
                    return Task.CompletedTask;
                })
                .Execute(choiceContext);
        }
        finally
        {
            // Interrupted mid-flight: cut the beam and its sound so nothing lingers.
            presentation?.Abort();
        }

        if (dieJiaPower != null)
        {
            await PowerCmd.Apply<LiangZiTanSuoPower>(choiceContext, cardPlay.Target, DynamicVars["DieJiaLiangZiTanSuoPower"].BaseValue, base.Owner.Creature, this);
            await SeleeHook.AfterDieJiaTrigger(Owner, this,choiceContext);
        }

        // The burst keeps dissolving for 0.6s after the damage; the play ends with it.
        if (presentation != null)
        {
            await presentation.WaitDissolveAsync();
        }
    }

    protected override void OnUpgrade()
    {
        EnergyCost.UpgradeBy(-1);
    }
}
