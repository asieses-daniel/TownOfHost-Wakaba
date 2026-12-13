using HarmonyLib;
using UnityEngine;

using TownOfHost.Roles.Core;
using TownOfHost.Roles.Crewmate;

namespace TownOfHost
{
    /// <summary>
    /// わかば村: クライアントMOD表示で MOD を入れているシェリフが、自分の画面でタスクをできるようにする。<br/>
    /// シェリフは自分の画面ではインポスター(キルボタンのため)なので、バニラではタスクが偽物扱いになり、
    /// タスクのコンソールを使えない。ここでは「本物のタスクを持つシェリフ」(Sheriff.HasRealTasks)の時だけ、
    /// タスクのコンソールをクルーと同じように使えるようにする。<br/>
    /// キル・ベント不可・サボタージュ不可はそのまま(ここでは触らない)。
    /// </summary>
    static class ClientModSheriffPatch
    {
        /// <summary>この画面の持ち主が「本物のタスクを持つシェリフ」か</summary>
        public static bool IsLocalTaskSheriff(PlayerControl player)
        {
            if (player == null || !player.AmOwner) return false;
            if (!Options.IsClientModDisplay) return false;
            if (!GameStates.InGame) return false;
            return player.GetRoleClass() is Sheriff sheriff && sheriff.HasRealTasks;
        }
    }

    /// <summary>
    /// インポスターの役職は「インポスター用のコンソール(サボ直し等)以外は使えない」ので、タスクのコンソールだけ使えるようにする
    /// </summary>
    [HarmonyPatch(typeof(ImpostorRole), nameof(ImpostorRole.CanUse), new System.Type[] { typeof(IUsable) })]
    class ClientModSheriffImpostorRoleCanUsePatch
    {
        public static bool Prefix(ImpostorRole __instance, [HarmonyArgument(0)] IUsable usable, ref bool __result)
            => ClientModSheriffRoleCanUse.Prefix(__instance.Player, usable, ref __result);
    }
    /// <summary>死んだ後(インポスターの幽霊)も同じ</summary>
    [HarmonyPatch(typeof(ImpostorGhostRole), nameof(ImpostorGhostRole.CanUse), new System.Type[] { typeof(IUsable) })]
    class ClientModSheriffImpostorGhostRoleCanUsePatch
    {
        public static bool Prefix(ImpostorGhostRole __instance, [HarmonyArgument(0)] IUsable usable, ref bool __result)
            => ClientModSheriffRoleCanUse.Prefix(__instance.Player, usable, ref __result);
    }
    static class ClientModSheriffRoleCanUse
    {
        public static bool Prefix(PlayerControl player, IUsable usable, ref bool __result)
        {
            if (usable == null || !ClientModSheriffPatch.IsLocalTaskSheriff(player)) return true;
            var console = usable.TryCast<Console>();
            // コンソール以外(ベント・はしご・ドア等)はバニラのまま
            if (console == null || console.AllowImpostor) return true;
            __result = GameManager.Instance.LogicUsables.CanUse(usable, player);
            return false;
        }
    }

    /// <summary>
    /// Console.CanUse はバニラで「インポスターは AllowImpostor のコンソールしか使えない」ので、
    /// 本物のタスクを持つシェリフの時はクルーと同じ判定で計算し直す。<br/>
    /// (UsablesPatch.cs の CanUsePatch の Prefix の後に、Postfix で上書きする)
    /// </summary>
    [HarmonyPatch(typeof(Console), nameof(Console.CanUse))]
    class ClientModSheriffConsoleCanUsePatch
    {
        public static void Postfix(Console __instance,
            [HarmonyArgument(0)] NetworkedPlayerInfo pc,
            [HarmonyArgument(1)] ref bool canUse,
            [HarmonyArgument(2)] ref bool couldUse,
            ref float __result)
        {
            if (__instance == null || pc == null) return;
            if (__instance.AllowImpostor) return; // サボ直し等はもともと使える
            var player = pc.Object;
            if (!ClientModSheriffPatch.IsLocalTaskSheriff(player)) return;
            // ほかの役職と同じく、タスクができない状態(死人のタスク免除など)なら使えないまま
            if (!UtilsTask.HasTasks(pc, false) || !(player.GetRoleClass()?.CanTask() ?? true))
            {
                canUse = couldUse = false;
                __result = float.MaxValue;
                return;
            }

            // バニラ Console.CanUse の、インポスターの判定を除いたもの
            float distance = float.MaxValue;
            Vector2 truePosition = player.GetTruePosition();
            Vector3 position = __instance.transform.position;
            couldUse = (!pc.IsDead || (GameManager.Instance.LogicOptions.GetGhostsDoTasks() && !__instance.GhostsIgnored))
                && player.CanMove
                && (!__instance.onlySameRoom || __instance.InRoom(truePosition))
                && (!__instance.onlyFromBelow || truePosition.y < position.y)
                && __instance.FindTask(player) != null;
            canUse = couldUse;
            if (canUse)
            {
                distance = Vector2.Distance(truePosition, position);
                canUse &= distance <= __instance.UsableDistance;
                if (__instance.checkWalls)
                    canUse &= !PhysicsHelpers.AnythingBetween(truePosition, position, Constants.ShadowMask, false);
            }
            __result = distance;
        }
    }
}
