using System.Collections.Generic;
using System.Linq;
using AmongUs.Data.Player;
using Assets.InnerNet;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace TownOfHost;

/// <summary>
/// わかば村: MODのニュース(TOH-Kのお知らせ)は配信しない。
/// 以前に取得して端末に残っているMODニュースも表示しないよう取り除く。
/// </summary>
[HarmonyPatch]
public static class ModNewsRemovePatch
{
    [HarmonyPatch(typeof(PlayerAnnouncementData), nameof(PlayerAnnouncementData.SetAnnouncements)), HarmonyPrefix]
    public static void RemoveModAnnouncements([HarmonyArgument(0)] ref Il2CppReferenceArray<Announcement> aRange)
    {
        if (aRange == null) return;
        List<Announcement> vanilla = new();
        foreach (var news in aRange)
        {
            if (news == null || news.Id == "ModNews") continue;
            vanilla.Add(news);
        }
        if (vanilla.Count == aRange.Length) return;

        aRange = new(vanilla.Count);
        for (var i = 0; i < vanilla.Count; i++)
            aRange[i] = vanilla[i];
    }
}
