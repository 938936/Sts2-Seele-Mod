using System.Reflection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using CombatSolver;
using MegaCrit.Sts2.Core.Models.Powers;

namespace Selee.SeleeCode.SolverCompat;

/// <summary>
/// Drop-in replacement for CombatSolver's <c>VanillaRootGate.ValidateVanillaOnly</c> with a
/// Selee-aware allowlist: models defined in sts2.dll, Selee.dll or BaseLib.dll pass; models from
/// any other foreign assembly still throw <see cref="IncompatibleGameplayModException"/> so the
/// solver keeps its "unknown content mod" safety behaviour for every other mod.
/// </summary>
internal static class SolverCompatGate
{
    private static readonly Assembly VanillaAssembly = typeof(AbstractModel).Assembly;
    // The compat layer now lives in its own assembly, so "Selee content" must be identified by the
    // main mod assembly, not by the assembly this file is compiled into.
    private static readonly Assembly SeleeAssembly = typeof(MainFile).Assembly;
    private static readonly Assembly? BaseLibAssembly = typeof(BaseLib.Abstracts.CustomCardModel).Assembly;

    /// <summary>Set when the last validation saw Selee content (diagnostics / future hooks).</summary>
    [ThreadStatic]
    private static bool t_lastRootHadSeleeContent;

    public static bool LastRootHadSeleeContent => t_lastRootHadSeleeContent;

    /// <summary>
    /// Standalone scan (independent of <see cref="Validate"/>) usable by other solver hooks that
    /// need to know whether this combat contains any model authored by the Selee assembly.
    /// </summary>
    public static bool HasSeleeContent(CombatState state)
    {
        if (state.Encounter is { } enc && enc.GetType().Assembly == SeleeAssembly) return true;
        if (state.Dominion is { } dom && dom.GetType().Assembly == SeleeAssembly) return true;

        foreach (Player player in state.Players)
        {
            if (player.Character?.GetType().Assembly == SeleeAssembly) return true;
            if (player.PlayerCombatState is not { } pcs) continue;

            foreach (CardModel card in pcs.AllCards)
            {
                if (card.GetType().Assembly == SeleeAssembly) return true;
                if (card.Enchantment?.GetType().Assembly == SeleeAssembly) return true;
                if (card.Affliction?.GetType().Assembly == SeleeAssembly) return true;
            }

            foreach (Creature creature in state.Creatures)
            {
                if (creature.Monster?.GetType().Assembly == SeleeAssembly) return true;
                foreach (PowerModel power in creature.Powers)
                    if (power.GetType().Assembly == SeleeAssembly) return true;
            }
        }

        return false;
    }

    /// <summary>Same walk as VanillaRootGate, but tolerant of Selee/BaseLib model assemblies.</summary>
    public static void Validate(CombatState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        bool sawSelee = false;

        sawSelee |= CheckModel(state.Encounter, "encounter");
        sawSelee |= CheckModel(state.Dominion, "dominion");

        foreach (ModifierModel modifier in state.Modifiers)
            sawSelee |= CheckModel(modifier, "combat_modifier");

        if (state.RunState?.Modifiers is { } runModifiers)
        {
            foreach (ModifierModel modifier in runModifiers)
                sawSelee |= CheckModel(modifier, "run_modifier");
        }

        foreach (Player player in state.Players)
        {
            sawSelee |= CheckModel(player.Character, "character");

            foreach (RelicModel relic in player.Relics)
                sawSelee |= CheckModel(relic, "relic");

            for (int slot = 0; slot < player.PotionSlots.Count; slot++)
                sawSelee |= CheckModel(player.GetPotionAtSlotIndex(slot), "potion");

            if (player.PlayerCombatState is { } pcs)
            {
                foreach (CardModel card in pcs.AllCards)
                    sawSelee |= CheckCard(card);

                foreach (OrbModel orb in pcs.OrbQueue.Orbs)
                    sawSelee |= CheckModel(orb, "orb");
            }
        }

        foreach (Creature creature in state.Creatures)
            sawSelee |= CheckCreature(creature);

        foreach (Creature escaped in state.EscapedCreatures)
            sawSelee |= CheckCreature(escaped);

        t_lastRootHadSeleeContent = sawSelee;
    }

    private static bool CheckCreature(Creature creature)
    {
        bool sawSelee = CheckModel(creature.Monster, "monster");
        foreach (PowerModel power in creature.Powers)
        {
            sawSelee |= CheckModel(power, "power");
            if (power is NightmarePower nightmare
                && nightmare.GetInternalData<NightmarePower.Data>().selectedCard is { } selected)
            {
                sawSelee |= CheckCard(selected);
            }
        }
        return sawSelee;
    }

    private static bool CheckCard(CardModel card)
    {
        bool sawSelee = CheckModel(card, "card");
        sawSelee |= CheckModel(card.Enchantment, "enchantment");
        sawSelee |= CheckModel(card.Affliction, "affliction");
        if (card.IsDupe && card.DupeOf is { } dupeOf)
            sawSelee |= CheckCard(dupeOf);
        return sawSelee;
    }

    /// <summary>True when <paramref name="type"/> comes from an assembly this compat layer is
    /// allowed to pass through the solver's vanilla root gate (sts2, Selee, BaseLib).</summary>
    public static bool IsAllowedModelType(Type type)
    {
        Assembly asm = type.Assembly;
        return asm == VanillaAssembly || asm == SeleeAssembly
            || (BaseLibAssembly != null && asm == BaseLibAssembly);
    }

    private static bool CheckModel(AbstractModel? model, string scope)
    {
        if (model == null)
            return false;

        Type type = model.GetType();
        Assembly asm = type.Assembly;
        if (IsAllowedModelType(type))
            return asm == SeleeAssembly;

        // Foreign gameplay content from a mod we have not adapted: keep the solver's
        // original hard stop so the player still gets an explicit "mod not adapted" notice.
        string asmName = asm.GetName().Name ?? "unknown";
        throw new IncompatibleGameplayModException(
            modId: asmName,
            modName: asmName,
            subject: type.FullName ?? type.Name,
            scope: scope);
    }
}
