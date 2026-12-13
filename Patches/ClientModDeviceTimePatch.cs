using HarmonyLib;
using TMPro;
using UnityEngine;

namespace TownOfHost
{
    /// <summary>
    /// わかば村: クライアントMOD表示のとき、「機器の前にいる人に残り時間を表示」が ON なら、
    /// MOD を入れた本人が開いているアドミン・カメラ・ドアログ・バイタルの画面の下の真ん中に、その機器の残り時間を小数点まで出す。<br/>
    /// (名前の下の表示は、開いているあいだは画面に隠れるため)
    /// </summary>
    public static class ClientModDeviceTimePatch
    {
        const string LabelName = "TOHW_DeviceTime";
        static bool loggedHidden;

        static bool CanShow()
        {
            var pc = PlayerControl.LocalPlayer;
            return pc != null && pc.IsAlive() && GameStates.IsInTask && DeviceTimeDisplay.Enabled && Options.UseClientModUI(pc);
        }

        // MOD を入れた人の画面では、残り時間はホストから 0.5 秒ごとに届くので、届いてからの時間を引いてなめらかに減らす
        static DeviceTimeDisplay.Kind lastKind;
        static float lastValue = float.NaN;
        static float lastValueTime;
        static bool decreasing;
        static float SmoothRemaining(DeviceTimeDisplay.Kind kind, float remaining)
        {
            if (AmongUsClient.Instance.AmHost) return remaining; // ホストは毎フレーム正しい値を持っている
            if (kind != lastKind || remaining != lastValue)
            {
                // 減っている(誰かが使っている)ときだけ、次が届くまでのあいだ減らして見せる
                decreasing = kind == lastKind && !float.IsNaN(lastValue) && remaining < lastValue;
                lastKind = kind;
                lastValue = remaining;
                lastValueTime = Time.time;
                return remaining;
            }
            var elapsed = Time.time - lastValueTime;
            // 減っていない・しばらく届かない(使うのをやめた)ときは、届いた値のまま
            if (!decreasing || elapsed > 0.7f) return remaining;
            return remaining - elapsed;
        }

        static string Text(DeviceTimeDisplay.Kind kind) => CanShow() ? LiveText(kind) : "";

        /// <summary>小数点まで、なめらかに減る残り時間の文字(MOD を入れた人の画面用)</summary>
        public static string LiveText(DeviceTimeDisplay.Kind kind)
        {
            if (DeviceTimeDisplay.RemainingSeconds(kind) is not float remaining) return "";
            remaining = SmoothRemaining(kind, remaining);
            var mark = kind switch
            {
                DeviceTimeDisplay.Kind.Admin => "<#00ff99>Ⓐ ",
                DeviceTimeDisplay.Kind.CamAndLog => (MapNames)Main.NormalOptions.MapId is MapNames.MiraHQ ? "<#cccccc>Ⓛ " : "<#cccccc>Ⓒ ",
                _ => "<#33ccff>Ⓥ ",
            };
            return mark + (remaining <= 0 ? "×" : remaining.ToString("0.0") + "s") + "</color>";
        }

        /// <param name="parent">開いている機器の画面</param>
        /// <param name="bottomY">画面の下の真ん中の位置(画面の中での高さ)</param>
        static void Show(Transform parent, DeviceTimeDisplay.Kind kind, float bottomY)
        {
            if (parent == null) return;
            var label = parent.Find(LabelName)?.GetComponent<TextMeshPro>();
            var text = kind == DeviceTimeDisplay.Kind.None ? "" : Text(kind);
            if (kind != DeviceTimeDisplay.Kind.None && text == "" && !loggedHidden)
            {
                // 出ないときの調査用(1回だけ)
                loggedHidden = true;
                var pc = PlayerControl.LocalPlayer;
                Logger.Info($"残り時間を出さない: 設定={DeviceTimeDisplay.Enabled} クライアント表示={Options.UseClientModUI(pc)} 生存={pc?.IsAlive()} タスク中={GameStates.IsInTask} 制限={DeviceTimeDisplay.RemainingSeconds(kind)}", nameof(ClientModDeviceTimePatch));
            }
            if (label == null)
            {
                if (text == "" || HudManager.Instance == null || HudManager.Instance.TaskPanel == null || HudManager.Instance.TaskPanel.taskText == null) return;
                label = Object.Instantiate(HudManager.Instance.TaskPanel.taskText, parent);
                label.name = LabelName;
                label.gameObject.layer = parent.gameObject.layer;
                label.transform.localPosition = new Vector3(0f, bottomY, -10f);
                label.transform.localScale = Vector3.one;
                label.alignment = TextAlignmentOptions.Center;
                label.enableWordWrapping = false;
                label.overflowMode = TextOverflowModes.Overflow;
                label.fontSizeMin = label.fontSizeMax = label.fontSize = 3f;
                label.color = Color.white;
                label.outlineWidth = 0.2f;
                label.outlineColor = Color.black;
                // 機器の画面の絵より前に描く(描く順番は位置より並び順が優先されるので、画面の絵のいちばん上にする)
                var top = 0;
                var layerId = 0;
                foreach (var r in parent.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null || r.gameObject == label.gameObject) continue;
                    if (r.sortingOrder >= top) { top = r.sortingOrder; layerId = r.sortingLayerID; }
                }
                var renderer = label.GetComponent<Renderer>();
                if (renderer != null)
                {
                    renderer.sortingLayerID = layerId;
                    renderer.sortingOrder = top + 10;
                }
                Logger.Info($"{parent.name} に残り時間を出す(並び順 {top + 10})", nameof(ClientModDeviceTimePatch));
            }
            label.text = text;
            label.gameObject.SetActive(text != "");
        }

        /// <summary>本物のアドミン(イビルハッカーのマップ上の表示は時間制限がないので出さない)</summary>
        [HarmonyPatch(typeof(MapCountOverlay), nameof(MapCountOverlay.Update))]
        static class AdminPatch
        {
            public static void Postfix(MapCountOverlay __instance)
            {
                if (__instance == null) return;
                var kind = ClientModAdminMapPatch.Active ? DeviceTimeDisplay.Kind.None : DeviceTimeDisplay.Kind.Admin;
                Show(__instance.transform, kind, -2.3f);
            }
        }

        [HarmonyPatch(typeof(VitalsMinigame), nameof(VitalsMinigame.Update))]
        static class VitalsPatch
        {
            public static void Postfix(VitalsMinigame __instance)
                => Show(__instance?.transform, DeviceTimeDisplay.Kind.Vital, -2.45f);
        }

        [HarmonyPatch(typeof(SurveillanceMinigame), nameof(SurveillanceMinigame.Update))]
        static class SkeldCameraPatch
        {
            public static void Postfix(SurveillanceMinigame __instance)
                => Show(__instance?.transform, DeviceTimeDisplay.Kind.CamAndLog, -2.45f);
        }

        [HarmonyPatch(typeof(PlanetSurveillanceMinigame), nameof(PlanetSurveillanceMinigame.Update))]
        static class PlanetCameraPatch
        {
            public static void Postfix(PlanetSurveillanceMinigame __instance)
                => Show(__instance?.transform, DeviceTimeDisplay.Kind.CamAndLog, -2.45f);
        }

        [HarmonyPatch(typeof(SecurityLogGame), nameof(SecurityLogGame.Update))]
        static class DoorLogPatch
        {
            public static void Postfix(SecurityLogGame __instance)
                => Show(__instance?.transform, DeviceTimeDisplay.Kind.CamAndLog, -2.45f);
        }
    }
}
