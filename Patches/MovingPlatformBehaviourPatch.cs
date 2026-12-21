using HarmonyLib;
using UnityEngine;

namespace TownOfHost.Patches;

[HarmonyPatch(typeof(MovingPlatformBehaviour))]
public static class MovingPlatformBehaviourPatch
{
    private static bool isDisabled = false;

    [HarmonyPatch(nameof(MovingPlatformBehaviour.Start)), HarmonyPrefix]
    public static void StartPrefix(MovingPlatformBehaviour __instance)
    {
        isDisabled = Options.DisableAirshipMovingPlatform.GetBool();

        if (isDisabled)
        {
            __instance.transform.localPosition = __instance.DisabledPosition;
            ShipStatus.Instance.Cast<AirshipStatus>().outOfOrderPlat.SetActive(true);
        }
    }
    [HarmonyPatch(nameof(MovingPlatformBehaviour.IsDirty), MethodType.Getter), HarmonyPrefix]
    public static bool GetIsDirtyPrefix(ref bool __result)
    {
        if (isDisabled)
        {
            __result = false;
            return false;
        }
        return true;
    }
    public static byte MovingPlatformPlayerId = 200;
    [HarmonyPatch(nameof(MovingPlatformBehaviour.Use), typeof(PlayerControl)), HarmonyPrefix]
    public static bool UsePrefix([HarmonyArgument(0)] PlayerControl player)
    {
        if (AmongUsClient.Instance.AmHost is false || GameStates.IsFreePlay) return true;
        // TOHW: 死んだ人(乗る直前にキルされ、ラグで乗る操作だけが後から届いた人など)は乗せない。
        // 乗せると昇降機だけが動き、ほかの人の画面で昇降機が使用中のまま残って、着いた先で使えなくなる
        if (player == null || player.Data == null || player.Data.IsDead || !player.IsAlive() || player.inMovingPlat)
        {
            Logger.Info($"{player?.Data?.GetLogPlayerName()} は死んでいる(または使用中)ので、昇降機に乗せない", "MovingPlatform");
            return false;
        }
        // プレイヤーがぬーん使用不可状態のときに使用をブロック
        if (!PlayerState.GetByPlayerId(player.PlayerId).CanUseMovingPlatform)
        {
            return false;
        }
        if (!isDisabled)
        {
            if (!GameStates.CalledMeeting && !player.Data.IsDead && Options.LadderDeathNuuun.GetBool())
            {
                int chance = IRandom.Instance.Next(1, 101);
                if (chance <= FallFromLadder.Chance)
                {
                    var state = PlayerState.GetByPlayerId(player.PlayerId);
                    state.DeathReason = CustomDeathReason.Fall;
                    state.SetDead();
                    player.RpcMurderPlayerV2(player);
                    return false;
                }
            }
            MovingPlatformPlayerId = player.PlayerId;
            _ = new LateTask(() => MovingPlatformPlayerId = 0, 5);
        }
        return !isDisabled;
    }
    public static bool UseMovingPlatform(this PlayerControl player)
    {
        if (player.PlayerId == MovingPlatformPlayerId) return true;
        return false;
    }
    [HarmonyPatch(nameof(MovingPlatformBehaviour.SetSide)), HarmonyPrefix]
    public static bool SetSidePrefix() => !isDisabled;

    public static void SetPlatfrom()
    {
        if (AmongUsClient.Instance.AmHost is false) return;
        if (Main.NormalOptions.MapId is not 4) return;
        AirshipStatus airshipStatus = GameObject.FindObjectOfType<AirshipStatus>();
        if (airshipStatus && Options.AirShipPlatform.GetBool())
        {
            switch (Options.AirShipPlatform.GetValue())
            {
                //0(OFF) (来るわけないけど...)
                case 0: break;
                //ランダム
                case 1:
                    bool left = IRandom.Instance.Next(2) is 0;
                    airshipStatus.GapPlatform.SetSide(left);
                    Logger.Info($"ぬーんを{(left ? "左" : "右")}にセット(Random)", "SetPlatfrom");
                    break;
                //左
                case 2:
                    Logger.Info($"ぬーんを左にセット", "SetPlatfrom");
                    airshipStatus.GapPlatform.SetSide(true);
                    break;
                //右
                case 3:
                    Logger.Info($"ぬーんを右にセット", "SetPlatfrom");
                    airshipStatus.GapPlatform.SetSide(false);
                    break;
                default: Logger.Error($"予期せぬ値...{Options.AirShipPlatform.GetValue()}", "SetPlatfrom"); break;
            }
        }
    }
}
