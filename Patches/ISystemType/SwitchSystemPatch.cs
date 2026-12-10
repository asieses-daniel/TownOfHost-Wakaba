using System.Linq;
using HarmonyLib;
using Hazel;
using InnerNet;
using TownOfHost.Roles.AddOns.Common;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;
using TownOfHost.Roles.Neutral;
using UnityEngine;

namespace TownOfHost.Patches.ISystemType;

[HarmonyPatch(typeof(SwitchSystem), nameof(SwitchSystem.UpdateSystem))]
public static class SwitchSystemUpdateSystemPatch
{
    public static bool Prefix(SwitchSystem __instance, [HarmonyArgument(0)] PlayerControl player, [HarmonyArgument(1)] MessageReader msgReader)
    {
        byte amount;
        {
            var newReader = MessageReader.Get(msgReader);
            amount = newReader.ReadByte();
            newReader.Recycle();
        }

        if (!AmongUsClient.Instance.AmHost)
        {
            return true;
        }
        // 停電サボタージュが鳴らされた場合は関係なし(ホスト名義で飛んでくるため誤爆注意)
        if (amount.HasBit(SwitchSystem.DamageSystem))
        {
            return true;
        }
        var roleclass = player.GetRoleClass();
        var isMadmate =
            player.Is(CustomRoleTypes.Madmate) ||
            // マッド属性化時に削除
            (roleclass is SchrodingerCat schrodingerCat && schrodingerCat.AmMadmate);
        if (MadmateCannotFixLights(player)
        || (player.Is(CustomRoles.Amanojaku) && !Amanojaku.OptCanFixLightsOut.GetBool())
        || player.Is(CustomRoles.Water))
        {
            return false;
        }
        // ロールの処理
        if (Amnesia.CheckAbility(player))
        {
            if ((roleclass as ISystemTypeUpdateHook)?.UpdateSwitchSystem(__instance, amount) is false)
            {
                return false;
            }
        }
        if (Options.LightOutDonttouch.GetBool())
            if (Options.LightOutDonttouchTime.GetFloat() > Main.SabotageActivetimer)
            {
                return false;
            }

        if (RoleAddAddons.GetRoleAddon(player.GetCustomRole(), out var data, player, subrole: CustomRoles.Water) && data.GiveWater.GetBool()) return false;

        //Airshipの特定の停電を直せないならキャンセル
        if ((MapNames)Main.NormalOptions.MapId == MapNames.Airship)
        {
            var truePosition = player.GetTruePosition();
            if (Options.DisableAirshipViewingDeckLightsPanel.GetBool() && Vector2.Distance(truePosition, new(-12.93f, -11.28f)) <= 2f) return false;
            if (Options.DisableAirshipGapRoomLightsPanel.GetBool() && Vector2.Distance(truePosition, new(13.92f, 6.43f)) <= 2f) return false;
            if (Options.DisableAirshipCargoLightsPanel.GetBool() && Vector2.Distance(truePosition, new(30.56f, 2.12f)) <= 2f) return false;
        }

        // amount分だけ1を左にずらす
        // 各桁が各ツマミに対応する
        // 一番左のツマミが操作されたら(amount: 0) 00001
        // 一番右のツマミが操作されたら(amount: 4) 10000
        // ref: SwitchSystem.RepairDamage, SwitchMinigame.FixedUpdate
        var switchedKnob = (byte)(0b_00001 << amount);
        // ExpectedSwitches: すべてONになっているときのスイッチの上下状態
        // ActualSwitches: 実際のスイッチの上下状態
        // 操作されたツマミについて，ExpectedとActualで同じならそのツマミは既に直ってる
        bool IsDisturbancesSwitchs = (__instance.ActualSwitches & switchedKnob) == (__instance.ExpectedSwitches & switchedKnob);

        // サボタージュによる破壊ではない && 配電盤を下げられなくするオプションがオン
        if (IsDisturbancesSwitchs && Options.BlockDisturbancesToSwitches.GetBool()) return false;

        if (IsDisturbancesSwitchs is false)
        {
            foreach (var activeroleclass in CustomRoleManager.AllActiveRoles)
            {
                activeroleclass.Value.OnFixSabotage(player, Main.SabotageType, amount);
            }
        }
        return true;
    }

    /// <summary>
    /// わかば村: 設定で停電を直せないマッドメイト役職か<br/>
    /// マッドの「停電を直せる」設定はマッドスニッチだけに効く
    /// </summary>
    public static bool MadmateCannotFixLights(PlayerControl player)
        => (player.Is(CustomRoles.MadSnitch) && !Options.MadmateCanFixLightsOut.GetBool())
        || (player.Is(CustomRoles.MadBreaker) && !TownOfHost.Roles.Madmate.MadBreaker.OptionCanFixLightsOut.GetBool());
}

/// <summary>
/// わかば村: 停電を直せないマッドメイト役職の画面では、停電中のスイッチを常にすべて下がった状態に見せる。<br/>
/// 停電中は、配電盤の状態をホストがまとめて全員へ送るのをやめ、一人ずつ送る。
/// 直せる人には本当の状態を、停電を直せないマッドには「すべて下がっている」状態を送るので、
/// ほかの場所でスイッチが動かされても、マッドの画面には一瞬も反映されない。<br/>
/// 停電が直ったら、いつもどおり全員へまとめて送るので、マッドの画面も直った状態に戻る。<br/>
/// ゲームの普通の通信を使うので、MOD の有無にかかわらず効く(ホスト本人の画面は変えられない)。
/// </summary>
public static class MadmateSwitchDisplay
{
    /// <summary>スイッチのビットが 0 のとき、そのスイッチは下がっている(ゲームで確認済み)</summary>
    const byte AllDown = 0b_00000;
    /// <summary>
    /// マッドに送る「正解」の並び。すべて上にして、下がっているスイッチとすべて食い違うようにする。<br/>
    /// スイッチの下のランプは、スイッチが正解と同じ向きのときに点く。
    /// 本当の正解を送ると、正解のスイッチのランプだけ点いて、直し方のヒントになってしまうため。
    /// </summary>
    const byte FakeExpected = 0b_11111;
    /// <summary>変化がなくても、マッドへ送り直す間隔(万一届かなかったときのため)</summary>
    const float RefreshInterval = 0.5f;

    static float refreshTimer;
    static bool wasActive;

    static bool IsTarget(PlayerControl pc)
        => pc != null && !pc.AmOwner && pc.IsAlive() && SwitchSystemUpdateSystemPatch.MadmateCannotFixLights(pc);

    /// <summary>停電中で、偽の配電盤を見せる相手がいるか</summary>
    static bool ShouldHide(SwitchSystem system)
        => AmongUsClient.Instance.AmHost && GameStates.IsInGame && ShipStatus.Instance != null
        && system.ActualSwitches != system.ExpectedSwitches
        && PlayerCatch.AllAlivePlayerControls.Any(IsTarget);

    /// <summary>
    /// ゲームが「配電盤の状態が変わったので全員へ送るか」を確かめるときに呼ばれる。
    /// 停電中で偽の配電盤を見せる相手がいるなら、ここで一人ずつ送り、全員へのまとめ送りはさせない。
    /// </summary>
    [HarmonyPatch(typeof(SwitchSystem), nameof(SwitchSystem.IsDirty), MethodType.Getter)]
    static class IsDirtyPatch
    {
        public static void Postfix(SwitchSystem __instance, ref bool __result)
        {
            if (!__result || !ShouldHide(__instance)) return;

            __instance.IsDirty = false;
            __result = false;
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc == null || pc.AmOwner || pc.Data == null || pc.Data.Disconnected) continue;
                if (IsTarget(pc)) Send(pc, FakeExpected, AllDown, __instance.Value);
                else Send(pc, __instance.ExpectedSwitches, __instance.ActualSwitches, __instance.Value);
            }
            refreshTimer = RefreshInterval;
        }
    }

    /// <summary>毎フレーム呼ばれる。変化がなくても、ときどきマッドへ送り直す</summary>
    [HarmonyPatch(typeof(SwitchSystem), nameof(SwitchSystem.Deteriorate))]
    static class DeterioratePatch
    {
        public static void Postfix(SwitchSystem __instance, [HarmonyArgument(0)] float deltaTime)
        {
            if (!ShouldHide(__instance))
            {
                if (wasActive) Logger.Info("停電が直ったので、マッドの配電盤の偽装をやめる", "MadmateLights");
                wasActive = false;
                return;
            }
            if (!wasActive)
            {
                Logger.Info("停電中なので、マッドの配電盤をすべて下げて見せる", "MadmateLights");
                wasActive = true;
                refreshTimer = 0f;
            }
            refreshTimer -= deltaTime;
            if (refreshTimer > 0f) return;
            refreshTimer = RefreshInterval;
            foreach (var pc in PlayerCatch.AllAlivePlayerControls)
            {
                if (IsTarget(pc)) Send(pc, FakeExpected, AllDown, __instance.Value);
            }
        }
    }

    /// <summary>その人にだけ、配電盤の状態(ShipStatus の Electrical の部分)を送る</summary>
    static void Send(PlayerControl target, byte expected, byte actual, byte value)
    {
        var writer = MessageWriter.Get(SendOption.Reliable);
        writer.StartMessage(Tags.GameDataTo);
        {
            writer.Write(AmongUsClient.Instance.GameId);
            writer.WritePacked(target.GetClientId());
            writer.StartMessage(1); //0x01 Data
            {
                writer.WritePacked(ShipStatus.Instance.NetId);
                writer.StartMessage((byte)SystemTypes.Electrical);
                {
                    // SwitchSystem.Serialize と同じ並び
                    writer.Write(expected);
                    writer.Write(actual);
                    writer.Write(value);
                }
                writer.EndMessage();
            }
            writer.EndMessage();
        }
        writer.EndMessage();
        AmongUsClient.Instance.SendOrDisconnect(writer);
        writer.Recycle();
    }
}
