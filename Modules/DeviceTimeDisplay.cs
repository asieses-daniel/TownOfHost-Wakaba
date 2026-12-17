using System;
using System.Collections.Generic;
using UnityEngine;

namespace TownOfHost
{
    /// <summary>
    /// わかば村: 情報機器(アドミン・カメラ/ドアログ・バイタル)に時間制限があるとき、
    /// 機器のすぐそばに立っている人にだけ、その機器の残り時間を自分の名前の下に出す。<br/>
    /// 判定と名前の文字はホストが出すので、ホスト・MOD あり・Mod なしで同じに見える。
    /// (機器の画面を開いているあいだは名前が隠れるので、開く前と閉じた後に見える)<br/>
    /// クライアントMOD表示の MOD を入れた人には、開いた機器の画面の上にも出す(ClientModDeviceTimePatch)。
    /// </summary>
    public static class DeviceTimeDisplay
    {
        public enum Kind { None, Admin, CamAndLog, Vital }

        /// <summary>時間制限があって、「機器の前にいる人に残り時間を表示」が ON か</summary>
        public static bool Enabled
            => Options.OnlyUserSeeTimeLimit.GetBool() && (DisableDevice.optTimeLimitDevices || DisableDevice.optTurnTimeLimitDevice);

        /// <summary>すぐそば(機器を使える距離)にある情報機器の種類</summary>
        public static Kind NearKind(PlayerControl pc)
        {
            if (pc == null || !pc.IsAlive() || pc.inVent || ShipStatus.Instance == null) return Kind.None;
            var pos = pc.GetTruePosition();
            var distance = DisableDevice.UsableDistance();
            bool Near(string key) => DisableDevice.DevicePos.TryGetValue(key, out var p) && Vector2.Distance(pos, p) <= distance;
            // 「機器を無効化」で使えなくしている機器と、役職の設定で使えない機器では残り時間を出さない
            var disableOn = Options.DisableDevices.GetBool();
            bool Off(OptionItem option) => disableOn && option.GetBool();
            var adminOk = !DisableDevice.AdminUsecheck(pc);
            var camOk = !DisableDevice.LogAndCamUsecheck(pc);
            var vitalOk = !DisableDevice.VitealUsecheck(pc);
            switch ((MapNames)Main.NormalOptions.MapId)
            {
                case MapNames.Skeld:
                    if (Near("SkeldAdmin")) return adminOk && !Off(Options.DisableSkeldAdmin) ? Kind.Admin : Kind.None;
                    if (Near("SkeldCamera")) return camOk && !Off(Options.DisableSkeldCamera) ? Kind.CamAndLog : Kind.None;
                    break;
                case MapNames.MiraHQ:
                    if (Near("MiraHQAdmin")) return adminOk && !Off(Options.DisableMiraHQAdmin) ? Kind.Admin : Kind.None;
                    if (Near("MiraHQDoorLog")) return camOk && !Off(Options.DisableMiraHQDoorLog) ? Kind.CamAndLog : Kind.None;
                    break;
                case MapNames.Polus:
                    if ((Near("PolusLeftAdmin") || Near("PolusRightAdmin")) && pos.y < -19.8f) return adminOk && !Off(Options.DisablePolusAdmin) ? Kind.Admin : Kind.None;
                    if (Near("PolusCamera")) return camOk && !Off(Options.DisablePolusCamera) ? Kind.CamAndLog : Kind.None;
                    if (Near("PolusVital") && pos.y < -15.8f) return vitalOk && !Off(Options.DisablePolusVital) ? Kind.Vital : Kind.None;
                    break;
                case MapNames.Airship:
                    if (Near("AirshipCockpitAdmin")) return adminOk && !Off(Options.DisableAirshipCockpitAdmin) ? Kind.Admin : Kind.None;
                    if (Near("AirshipRecordsAdmin")) return adminOk && !Off(Options.DisableAirshipRecordsAdmin) ? Kind.Admin : Kind.None;
                    if (Near("AirshipCamera")) return camOk && !Off(Options.DisableAirshipCamera) ? Kind.CamAndLog : Kind.None;
                    if (Near("AirshipVital")) return vitalOk && !Off(Options.DisableAirshipVital) ? Kind.Vital : Kind.None;
                    break;
                case MapNames.Fungle:
                    if (Near("FungleVital")) return vitalOk && !Off(Options.DisableFungleVital) ? Kind.Vital : Kind.None;
                    break;
            }
            return Kind.None;
        }

        /// <summary>残り秒数(制限がなければ null)。試合全体とターンごとの制限のうち、少ないほう</summary>
        public static float? RemainingSeconds(Kind kind)
        {
            float gameLimit, turnLimit, gameTimer, turnTimer;
            switch (kind)
            {
                case Kind.Admin:
                    gameLimit = DisableDevice.optTimeLimitAdmin; turnLimit = DisableDevice.optTurnTimeLimitAdmin;
                    gameTimer = DisableDevice.GameAdminTimer; turnTimer = DisableDevice.TurnAdminTimer;
                    break;
                case Kind.CamAndLog:
                    gameLimit = DisableDevice.optTimeLimitCamAndLog; turnLimit = DisableDevice.optTurnTimeLimitCamAndLog;
                    gameTimer = DisableDevice.GameLogAndCamTimer; turnTimer = DisableDevice.TurnLogAndCamTimer;
                    break;
                case Kind.Vital:
                    gameLimit = DisableDevice.optTimeLimitVital; turnLimit = DisableDevice.optTurnTimeLimitVital;
                    gameTimer = DisableDevice.GameVitalTimer; turnTimer = DisableDevice.TurnVitalTimer;
                    break;
                default:
                    return null;
            }
            float? remaining = null;
            if (DisableDevice.optTimeLimitDevices && gameLimit > 0) remaining = gameLimit - gameTimer;
            if (DisableDevice.optTurnTimeLimitDevice && turnLimit > 0)
            {
                var turn = turnLimit - turnTimer;
                remaining = remaining is float r ? Mathf.Min(r, turn) : turn;
            }
            return remaining;
        }

        /// <summary>「Ⓐ:12s」のような残り時間の文字(色つき)。制限がなければ空</summary>
        public static string Text(Kind kind)
        {
            if (RemainingSeconds(kind) is not float remaining) return "";
            var mark = kind switch
            {
                Kind.Admin => "<#00ff99>Ⓐ:",
                Kind.CamAndLog => (MapNames)Main.NormalOptions.MapId is MapNames.MiraHQ ? "<#cccccc>Ⓛ:" : "<#cccccc>Ⓒ:",
                _ => "<#33ccff>Ⓥ:",
            };
            return mark + (remaining <= 0 ? "×" : Math.Ceiling(remaining) + "s") + "</color>";
        }

        /// <summary>今その人の名前に出している文字 [ホストのみ]</summary>
        static readonly Dictionary<byte, string> nameTexts = new();
        static float syncTimer;

        /// <summary>名前の下に出す文字(UtilsNotifyRoles から呼ぶ) [ホストのみ]</summary>
        public static string GetNameText(PlayerControl seer)
            => seer != null && AmongUsClient.Instance.AmHost && nameTexts.TryGetValue(seer.PlayerId, out var text) && text != ""
                ? $"<size=130%>{text}</size>" : "";

        /// <summary>
        /// 毎フレーム、機器の前にいる人を確かめ、名前の文字が変わった人の名前を出し直す [ホストのみ]。
        /// MOD を入れた人が機器の前にいるあいだは、その人の画面の残り時間がずれないよう、ときどき時間を送る
        /// </summary>
        public static void HostUpdate()
        {
            if (!AmongUsClient.Instance.AmHost) return;
            if (!Enabled || !GameStates.IsInTask || GameStates.IsMeeting || GameStates.CalledMeeting)
            {
                // 会議の名前は作り直されるので、記録だけ消す
                nameTexts.Clear();
                syncTimer = 0f;
                return;
            }
            var anyModClientNear = false;
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc == null) continue;
                var kind = NearKind(pc);
                var text = Text(kind);
                if (kind != Kind.None && !pc.AmOwner && pc.IsModClient()) anyModClientNear = true;
                nameTexts.TryGetValue(pc.PlayerId, out var old);
                if ((old ?? "") == text) continue;
                nameTexts[pc.PlayerId] = text;
                UtilsNotifyRoles.NotifyRoles(SpecifySeer: pc);
            }
            if (anyModClientNear)
            {
                syncTimer -= Time.fixedDeltaTime;
                if (syncTimer <= 0f)
                {
                    syncTimer = 0.5f;
                    DisableDevice.SendMessage();
                }
            }
            else syncTimer = 0f;
        }
    }
}
