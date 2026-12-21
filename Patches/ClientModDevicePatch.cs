using HarmonyLib;
using UnityEngine;

namespace TownOfHost
{
    /// <summary>
    /// TOHW: クライアントMOD表示のとき、停電を直せない設定のマッド役職(MOD を入れた本人)は、
    /// 停電の配電盤そのものを開けない(使うボタンが出ない)。<br/>
    /// Mod なしの人とホストMOD表示のときは今までどおり(開けるが、スイッチは下がったままに見える)。
    /// </summary>
    [HarmonyPatch(typeof(Console), nameof(Console.CanUse))]
    class ClientModLightsConsolePatch
    {
        [HarmonyPriority(Priority.Last)]
        public static void Postfix(Console __instance,
            [HarmonyArgument(0)] NetworkedPlayerInfo pc,
            [HarmonyArgument(1)] ref bool canUse,
            [HarmonyArgument(2)] ref bool couldUse,
            ref float __result)
        {
            if (__instance == null || pc == null || __instance.TaskTypes == null) return;
            var player = pc.Object;
            if (player == null || !player.AmOwner || !GameStates.IsInGame) return;
            if (!Options.UseClientModUI(player)) return;
            if (!Patches.ISystemType.SwitchSystemUpdateSystemPatch.MadmateCannotFixLights(player)) return;
            var isLights = false;
            foreach (var type in __instance.TaskTypes)
            {
                if (type == TaskTypes.FixLights) { isLights = true; break; }
            }
            if (!isLights) return;
            canUse = couldUse = false;
            __result = float.MaxValue;
        }
    }

    /// <summary>
    /// TOHW: クライアントMOD表示のとき、エアシップの「アーカイブのアドミンを無効化」が ON で使えないあいだは、
    /// アーカイブのアドミンの絵そのものを消す(MOD を入れた本人の画面だけ)。
    /// Mod なしの人とホストMOD表示のときは今までどおり(絵はあるが使えない)。
    /// </summary>
    public static class ClientModRecordsAdminView
    {
        static bool logged;

        /// <param name="admin">アーカイブのアドミン(records_admin_map)</param>
        /// <param name="usable">今この人が使えるか</param>
        public static void Apply(MapConsole admin, bool usable)
        {
            if (admin == null) return;
            var player = PlayerControl.LocalPlayer;
            var hide = !usable && Options.DisableAirshipRecordsAdmin.GetBool() && Options.UseClientModUI(player);
            var renderers = admin.GetComponentsInChildren<SpriteRenderer>(true);
            foreach (var renderer in renderers)
            {
                if (renderer != null) renderer.enabled = !hide;
            }
            if (!logged)
            {
                logged = true;
                Logger.Info($"アーカイブのアドミンの絵: {renderers.Length} 個 (消す: {hide})", nameof(ClientModRecordsAdminView));
            }
        }
    }
}
