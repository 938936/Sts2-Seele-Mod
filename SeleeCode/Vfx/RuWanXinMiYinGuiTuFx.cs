using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;
using Selee.SeleeCode.Audio;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Presentation entry point for "如晚星，谧引归途": plays the card's theme line and unfolds the
/// light wings across the middle of the screen. No-op outside a live combat (tests, solver).
/// </summary>
internal static class RuWanXinMiYinGuiTuFx
{
    public static void Play()
    {
        if (TestMode.IsOn) return;

        var room = NCombatRoom.Instance;
        if (room == null) return;

        var wings = RuWanXinWingsVfx.Create();
        if (wings != null)
        {
            room.BackCombatVfxContainer.AddChildSafely(wings);
        }

        SeleeAudio.PlayRuWanXinMiYinGuiTu();
    }
}
