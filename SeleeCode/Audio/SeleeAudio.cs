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
    private const string SuHuiHaiYuThemeFile = "su_hui_hai_yu_de_yao_lan.mp3";
    private const string SuHuiHaiYuBurstFile = "su_hui_hai_yu_de_yao_lan_burst.wav";
    private const string DiaoLingZhiWeiShengKaiFile = "diao_ling_zhi_wei_sheng_kai.mp3";
    private const string KuaGuoHeiYeSwingFile = "kua_guo_hei_ye_slash.mp3";
    private const string KuaGuoHeiYeImpactFile = "kua_guo_hei_ye_impact.mp3";
    private const string TianZhuiDeXingHuiFile = "tian_zhui_de_xing_hui.wav";
    private const string ChunFengWindFile = "chun_feng_hua_yu_wind.mp3";
    private const string ChunFengBlessFile = "chun_feng_hua_yu_bless.mp3";
    private const string LiangZiHuaFile = "liang_zi_hua.wav";
    private const string AnChaoLaunchFile = "an_chao_launch.mp3";
    private const string AnChaoHitFile = "an_chao_hit.mp3";
    private const string HuanDieCastFile = "huan_die_slash.mp3";
    private const string HuanDieImpactFile = "huan_die_impact.mp3";
    private const string HuanDieRippleFile = "huan_die_ripple.mp3";
    private const string FeiYangCastFile = "fei_yang_cast.wav";
    private const string FeiYangHitFile = "fei_yang_hit.wav";
    private const string FeiYangFinishFile = "fei_yang_finish.wav";
    private const string YuLuoCastFile = "yu_luo_cast.wav";
    private const string YuLuoBloomFile = "yu_luo_bloom.wav";
    private const string YuLuoBlessFile = "yu_luo_bless.wav";
    private const string YongHengCastFile = "yong_heng_cast.wav";
    private const string YongHengImpactFile = "yong_heng_impact.wav";
    private const string YongHengBlessFile = "yong_heng_bless.wav";
    private const string YongHengCollapseFile = "yong_heng_collapse.wav";
    private const string ChuXingXinYaCastFile = "chu_xing_xin_ya_cast.mp3";
    private const string ChuXingXinYaBlessFile = "chu_xing_xin_ya_bless.mp3";
    private const string AnYingHongLiuCastFile = "an_ying_hong_liu_cast.wav";
    private const string AnYingHongLiuSlashFile = "an_ying_hong_liu_slash.wav";
    private const string AnYingHongLiuImpactFile = "an_ying_hong_liu_impact.wav";
    private const string AnYingHongLiuResonanceFile = "an_ying_hong_liu_resonance.wav";
    private const string BaiHuaLingYuCastFile = "bai_hua_ling_yu_cast.wav";
    private const string BaiHuaLingYuBlessFile = "bai_hua_ling_yu_bless.wav";
    private const string HaiYongShengXiCastFile = "hai_yong_sheng_xi_cast.wav";
    private const string HaiYongShengXiImpactFile = "hai_yong_sheng_xi_impact.wav";
    private const string HaiYongShengXiDrawFile = "hai_yong_sheng_xi_draw.wav";
    private const string DieJiaDaJiSlashFile = "die_jia_da_ji_slash.wav";
    private const string DieJiaDaJiImpactFile = "die_jia_da_ji_impact.wav";
    private const string DieJiaDaJiStackFile = "die_jia_da_ji_stack.wav";
    private const string DianShuiJingLianCastFile = "dian_shui_jing_lian_cast.wav";
    private const string DianShuiJingLianRippleFile = "dian_shui_jing_lian_ripple.wav";
    private const string JiJiuXunLianWrapFile = "ji_jiu_xun_lian_wrap.wav";
    private const string JiJiuXunLianHealFile = "ji_jiu_xun_lian_heal.wav";
    private const string KaiQiMenFeiOpenFile = "kai_qi_men_fei_open.wav";
    private const string KaiQiMenFeiSealFile = "kai_qi_men_fei_seal.wav";
    private const string QiQuanSuiHaiChargeFile = "qi_quan_sui_hai_charge.wav";
    private const string QiQuanSuiHaiShatterFile = "qi_quan_sui_hai_shatter.wav";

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

    /// <summary>
    /// Theme line of "溯回海语的摇篮", played as the tears start falling. The returned player lets
    /// the card cut the line if the play is interrupted before the impact. Null outside a live
    /// (non-test) combat.
    /// </summary>
    public static AudioStreamPlayer? PlaySuHuiHaiYuDeYaoLan()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(SuHuiHaiYuThemeFile, volume: -1f);
    }

    /// <summary>Water shockwave that lands together with the tears hitting the enemies.</summary>
    public static void PlaySuHuiHaiYuBurst()
    {
        if (TestMode.IsOn) return;
        Audio.PlaySfx(SuHuiHaiYuBurstFile, volume: -1f, pitchVariation: 0.035f);
    }

    /// <summary>
    /// Theme line of "凋零，只为盛开", played the moment the card is played. The returned player lets
    /// the card cut the line if the play is interrupted before the blood drop lands. Null outside a
    /// live (non-test) combat.
    /// </summary>
    public static AudioStreamPlayer? PlayDiaoLingZhiWeiShengKai()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(DiaoLingZhiWeiShengKaiFile, volume: -1f);
    }

    /// <summary>
    /// Bright metallic swing of 「跨过黑夜的晨曦」, played while the phantom scythe comes down. The
    /// returned player lets the card cut it if the play is interrupted before the hit. Null outside a
    /// live (non-test) combat.
    /// </summary>
    public static AudioStreamPlayer? PlayKuaGuoHeiYeSwing()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(KuaGuoHeiYeSwingFile, volume: -1.5f, pitchVariation: 0.03f);
    }

    /// <summary>Heavy slam that lands together with the scythe hit and the damage.</summary>
    public static void PlayKuaGuoHeiYeImpact()
    {
        if (TestMode.IsOn) return;
        Audio.PlaySfx(KuaGuoHeiYeImpactFile, volume: -0.5f, pitchVariation: 0.03f);
    }

    /// <summary>Sound of 「天坠的星辉」, played once each time a meteor spawns.</summary>
    public static void PlayTianZhuiDeXingHui()
    {
        if (TestMode.IsOn) return;
        Audio.PlaySfx(TianZhuiDeXingHuiFile, volume: -1f, pitchVariation: 0.03f);
    }

    /// <summary>
    /// Spring breeze and soft rain of 「春风化雨」, played the moment the card starts. The returned
    /// player lets the card cut the breeze if the play is interrupted before the blessing lands.
    /// Null outside a live (non-test) combat.
    /// </summary>
    public static AudioStreamPlayer? PlayChunFengWind()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(ChunFengWindFile, volume: -1.5f, pitchVariation: 0.03f);
    }

    /// <summary>Crystal water-drop chime of 「春风化雨」, played as the Block and Ring Energy land.</summary>
    public static void PlayChunFengBless()
    {
        if (TestMode.IsOn) return;
        Audio.PlaySfx(ChunFengBlessFile, volume: -1f, pitchVariation: 0.03f);
    }

    /// <summary>
    /// Rising quantize shimmer and crystalline shield lock of 「量子化」, played the moment the card
    /// starts. Volume is 30% lower than the original mix (-1.5 dB -> -4.6 dB). The returned player
    /// lets the card cut it if the play is interrupted before the run finishes. Null outside a live
    /// (non-test) combat.
    /// </summary>
    public static AudioStreamPlayer? PlayLiangZiHua()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(LiangZiHuaFile, volume: -4.6f, pitchVariation: 0.03f);
    }

    /// <summary>
    /// First launch of 「暗潮」: spinning crimson ring leaves the caster's hand. The returned player
    /// is cut when the orb lands so the whoosh never smears into the impact. Null outside a live
    /// (non-test) combat.
    /// </summary>
    public static AudioStreamPlayer? PlayAnChaoLaunch()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(AnChaoLaunchFile, volume: -2f, pitchVariation: 0.04f);
    }

    /// <summary>Short ricochet whoosh for each following bounce of 「暗潮」.</summary>
    public static AudioStreamPlayer? PlayAnChaoBounce()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(AnChaoLaunchFile, volume: -6.5f, pitchVariation: 0.10f);
    }

    /// <summary>Impact of one 「暗潮」 bounce, played on the damage frame.</summary>
    public static void PlayAnChaoHit()
    {
        if (TestMode.IsOn) return;
        Audio.PlaySfx(AnChaoHitFile, volume: -2.5f, pitchVariation: 0.06f);
    }

    /// <summary>
    /// Wing flutter and golden slash whoosh of 「幻蝶涟漪」, played while the butterfly and slash
    /// fly toward the target. The returned player is cut on the hit frame so the whoosh never
    /// smears into the impact. Null outside a live (non-test) combat.
    /// </summary>
    public static AudioStreamPlayer? PlayHuanDieCast()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(HuanDieCastFile, volume: -2.5f, pitchVariation: 0.04f);
    }

    /// <summary>Crystalline golden-white burst of 「幻蝶涟漪」, played on the damage frame.</summary>
    public static void PlayHuanDieImpact()
    {
        if (TestMode.IsOn) return;
        Audio.PlaySfx(HuanDieImpactFile, volume: -1f, pitchVariation: 0.04f);
    }

    /// <summary>Ripple chime of 「幻蝶涟漪」, played when the 叠加 draw sends two butterflies back.</summary>
    public static void PlayHuanDieRipple()
    {
        if (TestMode.IsOn) return;
        Audio.PlaySfx(HuanDieRippleFile, volume: -2f, pitchVariation: 0.05f);
    }

    /// <summary>
    /// Opening hand-ripple shimmer of 「飞漾涤痕」. The returned player lets the director cut it if
    /// the play is interrupted before the first wave lands. Null outside a live (non-test) combat.
    /// </summary>
    public static AudioStreamPlayer? PlayFeiYangCast()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(FeiYangCastFile, volume: -2f, pitchVariation: 0.03f);
    }

    /// <summary>
    /// Water-blade hit of one 「飞漾涤痕」 wave, played on the damage frame. The pitch climbs a
    /// little on the first two hits; the third hit is the finishing wave with an extra crash.
    /// </summary>
    public static void PlayFeiYangHit(int hitIndex, bool finisher)
    {
        if (TestMode.IsOn) return;
        float basePitch = finisher ? 0.96f : 1f + 0.05f * (hitIndex % 3);
        Audio.PlaySfx(FeiYangHitFile, volume: finisher ? -1f : -2f, pitchVariation: 0.035f, basePitch: basePitch);
        if (finisher)
        {
            Audio.PlaySfx(FeiYangFinishFile, volume: -1f, pitchVariation: 0.02f);
        }
    }

    /// <summary>
    /// Feather-fall wind and descending chimes of 「羽落映花」, played when the feathers start
    /// falling. The returned player is cut on the hit frame so the wind never smears into the
    /// bloom. Null outside a live (non-test) combat.
    /// </summary>
    public static AudioStreamPlayer? PlayYuLuoCast()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(YuLuoCastFile, volume: -2f, pitchVariation: 0.03f);
    }

    /// <summary>Crystal feather-flower bloom of 「羽落映花」, played on the damage frame.</summary>
    public static void PlayYuLuoBloom()
    {
        if (TestMode.IsOn) return;
        Audio.PlaySfx(YuLuoBloomFile, volume: -1f, pitchVariation: 0.04f);
    }

    /// <summary>
    /// Rising light-pillar blessing of 「羽落映花」, played when 简并动能 is gained. The returned
    /// player lets the director cut it if the play is interrupted. Null outside a live (non-test)
    /// combat.
    /// </summary>
    public static AudioStreamPlayer? PlayYuLuoBless()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(YuLuoBlessFile, volume: -2f, pitchVariation: 0.03f);
    }

    /// <summary>
    /// Rising time-stop swell and accelerating clock ticks of 「永恒=一瞬」, played the moment the
    /// card starts. The returned player is cut on the impact frame so the freeze click never smears
    /// into the slash. Null outside a live (non-test) combat.
    /// </summary>
    public static AudioStreamPlayer? PlayYongHengCast()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(YongHengCastFile, volume: -1.5f, pitchVariation: 0.025f);
    }

    /// <summary>Crystalline starlight slash and boom of 「永恒=一瞬」, played on the damage frame.</summary>
    public static void PlayYongHengImpact()
    {
        if (TestMode.IsOn) return;
        Audio.PlaySfx(YongHengImpactFile, volume: -0.5f, pitchVariation: 0.03f);
    }

    /// <summary>Ascending superposition chimes of 「永恒=一瞬」, played as 量子叠加 is gained.</summary>
    public static AudioStreamPlayer? PlayYongHengBless()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(YongHengBlessFile, volume: -2.5f, pitchVariation: 0.03f);
    }

    /// <summary>Inward quantum collapse seal of 「永恒=一瞬」, played as 量子坍缩 is applied.</summary>
    public static AudioStreamPlayer? PlayYongHengCollapse()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(YongHengCollapseFile, volume: -2f, pitchVariation: 0.03f);
    }

    /// <summary>
    /// Blooming wind and rising shimmer of 「初醒新芽」, played the moment the card is played. The
    /// returned player lets the card cut it if the play is interrupted before the bloom opens.
    /// Null outside a live (non-test) combat.
    /// </summary>
    public static AudioStreamPlayer? PlayChuXingXinYaCast()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(ChuXingXinYaCastFile, volume: -2f, pitchVariation: 0.025f);
    }

    /// <summary>
    /// Crystalline harp-and-bell blessing of 「初醒新芽」, played when the lotus has fully opened and
    /// the card grants its boons.
    /// </summary>
    public static AudioStreamPlayer? PlayChuXingXinYaBless()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(ChuXingXinYaBlessFile, volume: -1.5f, pitchVariation: 0.025f);
    }

    /// <summary>
    /// Shadow vortex gathering and spinning up around the caster of 「暗影洪流」, played the moment
    /// the card starts. The returned player lets the card cut it if the play is interrupted before
    /// the waves land. Null outside a live (non-test) combat.
    /// </summary>
    public static AudioStreamPlayer? PlayAnYingHongLiuCast()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(AnYingHongLiuCastFile, volume: -2f, pitchVariation: 0.025f);
    }

    /// <summary>
    /// One torrent wave of 「暗影洪流」 landing on the damage frame. The first wave uses a slightly
    /// lower pitch with a soft impact layer; the second violet wave is louder and brighter.
    /// </summary>
    public static void PlayAnYingHongLiuSlash(int hitIndex)
    {
        if (TestMode.IsOn) return;
        bool second = hitIndex >= 1;
        Audio.PlaySfx(
            AnYingHongLiuSlashFile,
            volume: second ? -1f : -2.5f,
            pitchVariation: 0.03f,
            basePitch: second ? 1.07f : 0.94f);
        Audio.PlaySfx(
            AnYingHongLiuImpactFile,
            volume: second ? -1.5f : -5.5f,
            pitchVariation: 0.03f,
            basePitch: second ? 1.04f : 0.96f);
    }

    /// <summary>
    /// Resonant violet-crimson chime of 「暗影洪流」 when 共鸣 grants 简并动能. The returned player
    /// lets the director cut it if the play is interrupted. Null outside a live (non-test) combat.
    /// </summary>
    public static AudioStreamPlayer? PlayAnYingHongLiuResonance()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(AnYingHongLiuResonanceFile, volume: -1.5f, pitchVariation: 0.025f);
    }

    /// <summary>
    /// Soft flower-field bloom of 「白花领域」 (warm pad, gentle rising chimes and a faint
    /// low-passed air bed), played the moment the card is played. The returned player lets the
    /// card cut it if the play is interrupted before the orb lands. Null outside a live
    /// (non-test) combat.
    /// </summary>
    public static AudioStreamPlayer? PlayBaiHuaLingYuCast()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(BaiHuaLingYuCastFile, volume: -4f, pitchVariation: 0.025f);
    }

    /// <summary>
    /// Soft crystal-bell chord and warm energy bloom of 「白花领域」, played on the impact frame
    /// when the orb flashes and 白花领域 is applied. The returned player lets the director cut it
    /// on an interrupted play. Null outside a live (non-test) combat.
    /// </summary>
    public static AudioStreamPlayer? PlayBaiHuaLingYuBless()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(BaiHuaLingYuBlessFile, volume: -3f, pitchVariation: 0.025f);
    }

    /// <summary>
    /// Rising-tide swell of 「海涌生息」 (soft wave bed, bubbles and ascending bells), played the
    /// moment the card is played. The returned player lets the card cut it if the play is
    /// interrupted before the star-ring chimes. Null outside a live (non-test) combat.
    /// </summary>
    public static AudioStreamPlayer? PlayHaiYongShengXiCast()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(HaiYongShengXiCastFile, volume: -4.5f, pitchVariation: 0.025f);
    }

    /// <summary>Star-ring crystal chord and water burst of 「海涌生息」, played on the impact frame.</summary>
    public static AudioStreamPlayer? PlayHaiYongShengXiImpact()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(HaiYongShengXiImpactFile, volume: -1.5f, pitchVariation: 0.025f);
    }

    /// <summary>Water-droplet chimes of 「海涌生息」, played as the tide-light comets bring the drawn cards back.</summary>
    public static AudioStreamPlayer? PlayHaiYongShengXiDraw()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(HaiYongShengXiDrawFile, volume: -4f, pitchVariation: 0.025f);
    }

    /// <summary>Cyan crescent swing of 「叠加打击」, cropped so its peak reaches the hit frame.</summary>
    public static AudioStreamPlayer? PlayDieJiaDaJiSlash()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(DieJiaDaJiSlashFile, volume: -1.5f, pitchVariation: 0.025f);
    }

    /// <summary>Crystal cross-star impact of 「叠加打击」, played on the damage frame.</summary>
    public static void PlayDieJiaDaJiImpact()
    {
        if (TestMode.IsOn) return;
        Audio.PlaySfx(DieJiaDaJiImpactFile, volume: -1f, pitchVariation: 0.025f);
    }

    /// <summary>Two ascending quantum-lock chimes, played as the card grants 2 量子叠加.</summary>
    public static AudioStreamPlayer? PlayDieJiaDaJiStack()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(DieJiaDaJiStackFile, volume: -2f, pitchVariation: 0.02f);
    }

    /// <summary>
    /// Falling shimmer and water-drop tap of 「点水惊涟」. The drop transient lands at about
    /// 0.26s, aligned with the animated droplet reaching the pond. Null in test mode.
    /// </summary>
    public static AudioStreamPlayer? PlayDianShuiJingLianCast()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(DianShuiJingLianCastFile, volume: -2.5f, pitchVariation: 0.02f);
    }

    /// <summary>Soft cyan-violet ripple and crystalline card-return chimes of 「点水惊涟」.</summary>
    public static AudioStreamPlayer? PlayDianShuiJingLianRipple()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(DianShuiJingLianRippleFile, volume: -2f, pitchVariation: 0.025f);
    }

    /// <summary>
    /// Soft linen pulls of 「急救训练」, with the protection-lock tone landing at about 0.50s.
    /// The returned player is stopped with the autonomous director when its room goes away.
    /// </summary>
    public static AudioStreamPlayer? PlayJiJiuXunLianWrap()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(JiJiuXunLianWrapFile, volume: -2.5f, pitchVariation: 0.025f);
    }

    /// <summary>Warm restorative chord of 「急救训练」, played only on the first play each turn.</summary>
    public static AudioStreamPlayer? PlayJiJiuXunLianHeal()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(JiJiuXunLianHealFile, volume: -2f, pitchVariation: 0.025f);
    }

    /// <summary>
    /// Mechanical latches and spatial suction of 「开启门扉」. The main opening transient lands at
    /// about 0.60s, just as the oval gate reaches full width. The director stops it on interruption.
    /// </summary>
    public static AudioStreamPlayer? PlayKaiQiMenFeiOpen()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(KaiQiMenFeiOpenFile, volume: -2f, pitchVariation: 0.018f);
    }

    /// <summary>Descending coordinate-lock chime of 「开启门扉」; 叠加 adds a quiet violet low echo.</summary>
    public static AudioStreamPlayer? PlayKaiQiMenFeiSeal(bool empowered)
    {
        if (TestMode.IsOn) return null;
        var player = Audio.PlaySfx(
            KaiQiMenFeiSealFile,
            volume: -1.5f,
            pitchVariation: 0.018f,
            basePitch: empowered ? 1.06f : 1f);
        if (empowered)
        {
            Audio.PlaySfx(KaiQiMenFeiSealFile, volume: -8f, pitchVariation: 0.012f, basePitch: 0.78f);
        }
        return player;
    }

    /// <summary>Seven compact underwater knuckle thumps and a rising pressure lock of 「七拳碎海」.</summary>
    public static AudioStreamPlayer? PlayQiQuanSuiHaiCharge()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(QiQuanSuiHaiChargeFile, volume: -1.5f, pitchVariation: 0.018f);
    }

    /// <summary>Sub-heavy seventh punch and opaque ocean-plate rupture, played on the shatter frame.</summary>
    public static AudioStreamPlayer? PlayQiQuanSuiHaiShatter()
    {
        if (TestMode.IsOn) return null;
        return Audio.PlaySfx(QiQuanSuiHaiShatterFile, volume: -0.5f, pitchVariation: 0.015f);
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
