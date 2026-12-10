using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;
using Selee.SeleeCode.Audio;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Presentation helpers for "Birth=End": the horizontal sweep and the delayed X cuts.
/// All entry points are no-ops outside a live combat scene (tests, solver simulation).
/// </summary>
internal static class DanShengZhongMoFx
{
    public static void PlaySweep(ICombatState combatState)
    {
        if (TestMode.IsOn) return;

        var room = NCombatRoom.Instance;
        if (room == null) return;

        var enemyNodes = new List<NCreature>();
        foreach (var enemy in combatState.HittableEnemies)
        {
            var node = enemy.GetCreatureNode();
            if (node != null)
            {
                enemyNodes.Add(node);
            }
        }

        if (enemyNodes.Count == 0) return;

        float minX = float.MaxValue;
        float maxX = float.MinValue;
        float sumY = 0f;
        foreach (var node in enemyNodes)
        {
            var position = node.VfxSpawnPosition;
            minX = Mathf.Min(minX, position.X);
            maxX = Mathf.Max(maxX, position.X);
            sumY += position.Y;
        }

        float centerY = sumY / enemyNodes.Count;
        float viewportRight = room.GetViewportRect().Size.X;

        // Wide enough to cover the whole group, but the final right edge stops at the
        // rightmost enemy instead of running off the screen.
        float bladeWidth = Mathf.Max(1100f, (maxX - minX) + 620f);
        float endRight = Mathf.Min(maxX + 90f, Mathf.Max(maxX + 20f, viewportRight - 80f));
        float startRight = minX - 120f;
        float startOffset = startRight - endRight;
        float nodeX = endRight - bladeWidth * 0.5f;

        room.CombatVfxContainer.AddChildSafely(
            DanShengSweepVfx.Create(new Vector2(nodeX, centerY), bladeWidth, startOffset));
        SeleeAudio.PlaySweep();
    }

    public static void PlayCrossSlash(Creature enemy)
    {
        if (TestMode.IsOn) return;

        var room = NCombatRoom.Instance;
        var creatureNode = enemy.GetCreatureNode();
        if (room == null || creatureNode == null) return;

        room.CombatVfxContainer.AddChildSafely(DanShengCrossSlashVfx.Create(creatureNode.VfxSpawnPosition));
    }
}
