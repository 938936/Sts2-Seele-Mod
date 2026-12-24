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

public class AnYingHongLiu() : SeleeCard(2, CardType.Attack, CardRarity.Rare, TargetType.AllEnemies)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [SeleeCardKeyword.GongMing];

    protected override IEnumerable<IHoverTip> ExtraHoverTips => [
        HoverTipFactory.FromPower<JianBingDongNengPower>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new DamageVar(12m, ValueProp.Move),
        new DynamicVar("HitCount", 2m),
        new DynamicVar("GongMingJianBingDongNengPower", 2m),
    ];

    private bool HasGongMing =>
        base.IsMutable && base.Owner != null && base.Owner.Creature.HasPower<JianBingDongNengPower>();

    protected override bool ShouldGlowGoldInternal =>
        base.Owner != null && base.Owner.Creature.HasPower<JianBingDongNengPower>();

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        // Presentation: the card art's crimson scythe ring spins up around the caster, then each of
        // the two hits sends a torrent wave across the whole enemy row (crimson left-to-right, then
        // violet right-to-left). On each damage frame the wave, cut streak, impact sound and damage
        // land together. In 共鸣 the ring snaps and bursts with a chime before 简并动能 is applied.
        var presentation = LocalContext.IsMe(base.Owner)
            ? AnYingHongLiuPresentation.Create(base.Owner.Creature, base.CombatState!)
            : null;

        try
        {
            if (presentation != null)
            {
                await presentation.WaitGatherAsync();
            }

            await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
                .WithHitCount(DynamicVars["HitCount"].IntValue)
                .FromCard(this, cardPlay).TargetingAllOpponents(base.CombatState!)
                // The torrent waves and shared cut streaks are this card's attack visual; no vanilla slash spark.
                .WithHitFx()
                .WithHitVfxNode(target =>
                {
                    presentation?.BeginWave(target);
                    return null;
                })
                .BeforeDamage(async () =>
                {
                    if (presentation == null) return;
                    await presentation.WaitWaveAsync();
                    presentation.Impact();
                })
                .Execute(choiceContext);

            if (HasGongMing)
            {
                presentation?.StartResonance();
                if (presentation != null)
                {
                    await presentation.WaitResonanceAsync();
                }

                await PowerCmd.Apply<JianBingDongNengPower>(choiceContext, base.Owner.Creature, DynamicVars["GongMingJianBingDongNengPower"].BaseValue, base.Owner.Creature, this);
            }

            if (presentation != null)
            {
                await presentation.WaitFinishAsync();
            }
        }
        finally
        {
            // Interrupted before the run finished: drop the ring, waves, hearts and sounds.
            presentation?.Abort();
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(4m);
    }
}
