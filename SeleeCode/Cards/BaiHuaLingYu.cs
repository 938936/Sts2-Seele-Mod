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

namespace Selee.SeleeCode.Cards;

public class BaiHuaLingYu() : SeleeCard(1, CardType.Power, CardRarity.Uncommon, TargetType.Self)
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [
        base.EnergyHoverTip,
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new PowerVar<BaiHuaLingYuPower>(1),
        new EnergyVar(1),
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        // Presentation: white flowers bloom around the caster inside a cyan domain ring while a
        // violet-cyan quantum orb rises from her hand and fans out blue-white rays (0.82s). On the
        // bloom frame the blessing chime, orb flash, domain/energy rings, burst sparkles and rising
        // energy motes land together with 白花领域 being applied; the field fades out by 2.30s.
        var presentation = LocalContext.IsMe(base.Owner)
            ? BaiHuaLingYuPresentation.Create(base.Owner.Creature)
            : null;

        try
        {
            if (presentation != null)
            {
                await presentation.WaitBloomAsync();
            }

            presentation?.Impact();

            await PowerCmd.Apply<BaiHuaLingYuPower>(choiceContext, base.Owner.Creature, DynamicVars["BaiHuaLingYuPower"].BaseValue, base.Owner.Creature, this);

            if (presentation != null)
            {
                await presentation.WaitFinishAsync();
            }
        }
        finally
        {
            // Interrupted before the run finished: drop the flowers, orb, rays, motes and sounds.
            presentation?.Abort();
        }
    }

    protected override void OnUpgrade()
    {
        AddKeyword(CardKeyword.Innate);
    }
}
