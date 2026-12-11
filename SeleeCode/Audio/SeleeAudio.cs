using BaseLib.Audio;
using Godot;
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
    private const string RuZhaoLuIntroFile = "ru_zhao_lu_chen_xi.mp3";
    private const string RuZhaoLuGlassFile = "ru_zhao_lu_glass_break.mp3";
    private const string RuWanXinMiYinGuiTuFile = "ru_wan_xin_mi_yin_gui_tu.wav";
    private const string HuaXuWeiShiFiringFile = "hua_xu_wei_shi_1.wav";
    private const string HuaXuWeiShiImpactFile = "hua_xu_wei_shi_2.wav";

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

    /// <summary>
    /// Theme line of "如朝露，消散于晨曦". The returned player lets the card wait for the exact
    /// moment the line ends before the glass breaks. Null outside a live (non-test) combat.
    /// </summary>
    public static AudioStreamPlayer? PlayRuZhaoLuChenXi()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(RuZhaoLuIntroFile, volume: -1f);
    }

    /// <summary>Glass shattering hit that lands together with the damage.</summary>
    public static void PlayRuZhaoLuGlassBreak()
    {
        if (TestMode.IsOn) return;
        Audio.PlaySfx(RuZhaoLuGlassFile, volume: -1f, pitchVariation: 0.035f);
    }

    /// <summary>Theme line of "如晚星，谧引归途", played as the light wings unfold.</summary>
    public static void PlayRuWanXinMiYinGuiTu()
    {
        if (TestMode.IsOn) return;
        Audio.PlaySfx(RuWanXinMiYinGuiTuFile, volume: -1f);
    }

    /// <summary>
    /// Firing sound of "化虚为实". The returned player is cut short when the laser lands, so the
    /// player lets the "命中时停止播放打出音效" rule work. Null outside a live (non-test) combat.
    /// </summary>
    public static AudioStreamPlayer? PlayHuaXuWeiShiFiring()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(HuaXuWeiShiFiringFile, volume: -1f);
    }

    /// <summary>Impact sound of "化虚为实", played the moment the laser hits the target.</summary>
    public static void PlayHuaXuWeiShiImpact()
    {
        if (TestMode.IsOn) return;
        Audio.PlaySfx(HuaXuWeiShiImpactFile, volume: -1f);
    }

    /// <summary>Stops a sound early (no-op when the player is gone or already finished).</summary>
    public static void StopSfx(AudioStreamPlayer? player)
    {
        if (player != null && GodotObject.IsInstanceValid(player))
        {
            player.Stop();
        }
    }
}
