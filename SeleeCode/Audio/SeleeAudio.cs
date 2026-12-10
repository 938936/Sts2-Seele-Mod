using BaseLib.Audio;
using MegaCrit.Sts2.Core.TestSupport;

namespace Selee.SeleeCode.Audio;

/// <summary>
/// Thin wrapper around BaseLib's mod audio pool. Sounds are loaded from res://Selee/audio.
/// </summary>
internal static class SeleeAudio
{
    private static readonly AutoModAudio Audio = new(MainFile.ResPath + "/audio");

    private const string SweepFile = "dan_sheng_sweep.mp3";
    private const string BloodSlashFile = "dan_sheng_blood_slash.mp3";
    private const string XingHuanBaoFaVoiceFile = "xing_huan_bao_fa_voice.mp3";

    public static void PlaySweep()
    {
        if (TestMode.IsOn) return;
        Audio.PlaySfx(SweepFile, volume: -2f, pitchVariation: 0.035f);
    }

    public static void PlayBloodSlash()
    {
        if (TestMode.IsOn) return;
        Audio.PlaySfx(BloodSlashFile, volume: 0f, pitchVariation: 0.05f);
    }

    /// <summary>Voice line played once when "星环爆发" is first entered.</summary>
    public static void PlayXingHuanBaoFaVoice()
    {
        if (TestMode.IsOn) return;
        Audio.PlaySfx(XingHuanBaoFaVoiceFile, volume: 0f);
    }
}
