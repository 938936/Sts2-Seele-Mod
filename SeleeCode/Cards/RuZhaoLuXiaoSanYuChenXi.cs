using System.Linq;
using Selee.SeleeCode.Extensions;
using Selee.SeleeCode.Vfx;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;

namespace Selee.SeleeCode.Cards;

public class RuZhaoLuXiaoSanYuChenXi() : SeleeCard(2, CardType.Attack, CardRarity.Rare, TargetType.AllEnemies)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new DynamicVar("HpLoss", 6m),
        new DamageVar(21m, ValueProp.Move),
    ];

    private bool _killedEnemy;

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        _killedEnemy = false;

        await CreatureCmd.Damage(choiceContext, base.Owner.Creature, DynamicVars["HpLoss"].BaseValue, ValueProp.Unblockable | ValueProp.Unpowered | ValueProp.Move, this, cardPlay);

        var targets = base.CombatState!.HittableEnemies.ToList();

        // Presentation: the screen darkens while the theme line plays, the glass shatters the
        // instant it ends, and the screen brightens back up after the damage lands.
        var screen = RuZhaoLuChenXiFx.Begin();
        try
        {
            if (screen != null)
            {
                await screen.WaitBreakAsync();
            }

            await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
                .FromCard(this, cardPlay)
                .TargetingAllOpponents(base.CombatState!)
                .BeforeDamage(async () =>
                {
                    // Fracture starts with the hit and finishes exactly as damage is dealt.
                    screen?.Break(base.CombatState!);
                    await Cmd.Wait(0.25f);
                })
                .Execute(choiceContext);
        }
        finally
        {
            // Always restore the screen, even if the attack was interrupted mid-flight.
            screen?.FadeOut();
        }

        _killedEnemy = targets.Any(e => e.IsDead);

        if (_killedEnemy)
        {
            await CreatureCmd.Heal(base.Owner.Creature, DynamicVars["HpLoss"].BaseValue);
        }
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (_killedEnemy && cardPlay.Card == this)
        {
            _killedEnemy = false;
            await CardCmd.AutoPlay(choiceContext, this, cardPlay.Target);
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(7);
    }
}
