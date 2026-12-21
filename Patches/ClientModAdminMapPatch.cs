using HarmonyLib;
using UnityEngine;

using TownOfHost.Modules;
using TownOfHost.Roles.Core;

namespace TownOfHost
{
    /// <summary>
    /// TOHW: クライアントMOD表示のとき、MOD を入れた生存中のイビルハッカーは
    /// サボタージュマップ・通常マップを開くとアドミンの人数表示(MapCountOverlay)も一緒に出る。
    /// 歩きながら見られ、アドミンの制限時間は使わない。通信妨害中も見える。
    /// </summary>
    public static class ClientModAdminMapPatch
    {
        /// <summary>イビルハッカー用にマップへアドミン表示を重ねている最中か</summary>
        public static bool Active { get; private set; }

        /// <summary>自分がマップでアドミン表示を見られるイビルハッカーか</summary>
        public static bool IsEligible()
        {
            var pc = PlayerControl.LocalPlayer;
            // 会議中にマップを開いたときもアドミン表示にする
            if (pc == null || !GameStates.IsInGame) return false;
            if (GameStates.IsFreePlay && CustomSpawnEditor.ActiveEditMode) return false;
            if (!Options.UseClientModUI(pc)) return false;
            if (!pc.IsAlive() || !pc.Is(CustomRoles.EvilHacker)) return false;
            if (Roles.AddOns.Common.Amnesia.CheckAbilityreturn(pc)) return false;
            return true;
        }

        private static void Hide(MapBehaviour map)
        {
            Active = false;
            if (map == null || map.countOverlay == null) return;
            // 赤くした人型は本物のアドミンでも使い回されるので、元の色に戻しておく
            CountOverlayUpdatePatch.RestoreColors(map.countOverlay);
            map.countOverlayAllowsMovement = false;
            map.countOverlay.gameObject.SetActive(false);
        }

        [HarmonyPatch(typeof(MapBehaviour), nameof(MapBehaviour.Show))]
        public static class ShowPatch
        {
            public static void Prefix([HarmonyArgument(0)] MapOptions opts)
            {
                // 通常・サボタージュマップは開いたまま歩けるようにしておく
                if (opts != null && (opts.Mode is MapOptions.Modes.Normal or MapOptions.Modes.Sabotage) && IsEligible())
                    opts.AllowMovementWhileMapOpen = true;
            }
            public static void Postfix(MapBehaviour __instance, [HarmonyArgument(0)] MapOptions opts)
            {
                if (__instance == null || opts == null) return;
                // 本物のアドミン(CountOverlay)はバニラ通り(制限時間あり)
                if (opts.Mode == MapOptions.Modes.CountOverlay)
                {
                    Active = false;
                    CountOverlayUpdatePatch.RestoreColors(__instance.countOverlay);
                    return;
                }
                if (!__instance.IsOpen || !IsEligible())
                {
                    if (Active) Hide(__instance);
                    return;
                }
                if (__instance.countOverlay == null) return;

                Active = true;
                // 開いた直後に数え直す(前に開いたときの人数を出したままにしない)
                CountOverlayUpdatePatch.RecountNow();
                // 開いたままでも歩ける(IsOpenStopped にならない)ようにする
                __instance.countOverlayAllowsMovement = true;
                // アドミンと同じく部屋ごとの人数だけを出す(プレイヤーの位置は動かして見せない)。
                // 人数表示を出すとマップの色がアドミンの色に変わって見づらいので、開いたときの色(通常・サボタージュマップの色)に戻す
                var mapColor = __instance.ColorControl != null ? __instance.ColorControl.baseColor : (Color?)null;
                __instance.countOverlay.gameObject.SetActive(true);
                __instance.countOverlay.SetOptions(false, true);
                if (mapColor is Color color) __instance.ColorControl.SetColor(color);
                // タスクの表示は消す。サボタージュのボタン(infectedOverlay)は Show が出したまま残す
                __instance.taskOverlay?.Hide();
            }
        }

        [HarmonyPatch(typeof(MapBehaviour), nameof(MapBehaviour.Close))]
        public static class ClosePatch
        {
            public static void Postfix(MapBehaviour __instance)
            {
                if (Active) Hide(__instance);
            }
        }

        /// <summary>
        /// DisableDevice.CloseAddmin(MapCountOverlay.Update の Prefix)がアドミンの制限時間を数えたり、
        /// 時間切れでマップを閉じたりしないよう、イビルハッカー表示中は一時的にタイマーを 0 にして、後で元に戻す。
        /// </summary>
        [HarmonyPatch(typeof(MapCountOverlay), nameof(MapCountOverlay.Update))]
        public static class CountOverlayUpdatePatch
        {
            private static bool swapped;
            private static float savedGameTimer;
            private static float savedTurnTimer;

            /// <summary>
            /// イビルハッカー表示中は、バニラの人数の数え直し(通信妨害中は人数を隠す)を使わず、
            /// Postfix で自分で数え直す。通信妨害中も見え、設定のアドミンの時間制限も受けない
            /// </summary>
            [HarmonyPriority(Priority.First)]
            public static bool Prefix()
            {
                swapped = false;
                if (!Active) return true;
                if (!IsEligible())
                {
                    // 死亡・会議などで資格を失ったらアドミン表示を消す
                    Hide(MapBehaviour.Instance);
                    return true;
                }
                // 有効にした後で上書きされても、部屋ごとの人数表示にする
                MapBehaviour.Instance?.countOverlay?.SetOptions(false, true);
                swapped = true;
                savedGameTimer = DisableDevice.GameAdminTimer;
                savedTurnTimer = DisableDevice.TurnAdminTimer;
                DisableDevice.GameAdminTimer = 0f;
                DisableDevice.TurnAdminTimer = 0f;
                return false;
            }

            [HarmonyPriority(Priority.Last)]
            public static void Postfix(MapCountOverlay __instance)
            {
                if (!swapped) return;
                swapped = false;
                DisableDevice.GameAdminTimer = savedGameTimer;
                DisableDevice.TurnAdminTimer = savedTurnTimer;
                ColorImpostors(__instance);
            }

            private static float colorTimer;
            /// <summary>次のフレームですぐ数え直す</summary>
            public static void RecountNow() => colorTimer = 1f;
            /// <summary>赤くした人型をすべて元の色に戻す</summary>
            public static void RestoreColors(MapCountOverlay overlay)
            {
                try
                {
                    if (overlay == null || overlay.CountAreas == null) return;
                    foreach (var area in overlay.CountAreas)
                    {
                        if (area == null || area.myIcons == null) continue;
                        foreach (var icon in area.myIcons)
                        {
                            if (icon == null) continue;
                            var renderer = icon.GetComponent<SpriteRenderer>() ?? icon.GetComponentInChildren<SpriteRenderer>();
                            if (renderer != null && originalColors.ContainsKey(renderer.GetInstanceID())) Paint(renderer, IconColor.Original);
                        }
                    }
                    // プールに戻っている人型もあるので、プールの中も戻す
                    foreach (var area in overlay.CountAreas)
                    {
                        if (area?.pool?.inactiveChildren == null) continue;
                        foreach (var icon in area.pool.inactiveChildren)
                        {
                            if (icon == null) continue;
                            var renderer = icon.GetComponent<SpriteRenderer>() ?? icon.GetComponentInChildren<SpriteRenderer>(true);
                            if (renderer != null && originalColors.ContainsKey(renderer.GetInstanceID())) Paint(renderer, IconColor.Original);
                        }
                    }
                }
                catch (System.Exception ex)
                {
                    Logger.Error(ex.ToString(), nameof(ClientModAdminMapPatch));
                }
            }
            /// <summary>
            /// インポスターがいる部屋は、インポスターの人数ぶんの人型を赤くする(残りはクルーとして黄色)。
            /// 人数の数え直しはバニラが行うので、色だけを 0.1 秒ごとに付け直す
            /// </summary>
            private static void ColorImpostors(MapCountOverlay overlay)
            {
                try
                {
                    if (overlay == null || overlay.CountAreas == null) return;
                    colorTimer += Time.deltaTime;
                    if (colorTimer < 0.1f) return;
                    colorTimer = 0f;
                    // 通信妨害の表示(灰色の文字)は出さない
                    overlay.isSab = false;
                    if (overlay.SabotageText != null) overlay.SabotageText.gameObject.SetActive(false);
                    var admin = Modules.AdminProvider.CalculateAdmin();
                    foreach (var area in overlay.CountAreas)
                    {
                        if (area == null || area.myIcons == null) continue;
                        var found = admin.TryGetValue(area.RoomType, out var entry);
                        // 人数(死体を含む。アドミンと同じ数え方)
                        area.UpdateCount(found ? entry.TotalPlayers : 0);
                        var impostors = found ? entry.NumImpostors : 0;
                        for (var i = 0; i < area.myIcons.Count; i++)
                        {
                            var icon = area.myIcons[i];
                            if (icon == null) continue;
                            var renderer = icon.GetComponent<SpriteRenderer>() ?? icon.GetComponentInChildren<SpriteRenderer>();
                            if (renderer == null) continue;
                            Paint(renderer, i < impostors ? IconColor.Red : IconColor.Yellow);
                        }
                    }
                }
                catch (System.Exception ex)
                {
                    Logger.Error(ex.ToString(), nameof(ClientModAdminMapPatch));
                }
            }

            /// <summary>人型ごとの元の体の色(使い回される人型を元の色に戻すため)</summary>
            private static readonly System.Collections.Generic.Dictionary<int, (Color body, Color back)> originalColors = new();
            public enum IconColor { Original, Red, Yellow }
            /// <summary>
            /// 人型の体の部分だけを塗る(目の部分はそのまま)。インポスターは赤、クルーは黄色、本物のアドミンに戻すときは元の色。
            /// 全体の色(SpriteRenderer.color)を変えると目まで塗られるので、プレイヤーの色と同じ仕組みで体の色を変える
            /// </summary>
            private static void Paint(SpriteRenderer renderer, IconColor color)
            {
                renderer.color = Color.white;
                var material = renderer.material;
                var id = renderer.GetInstanceID();
                if (!originalColors.TryGetValue(id, out var original))
                {
                    original = (material.GetColor(PlayerMaterial.BodyColor), material.GetColor(PlayerMaterial.BackColor));
                    originalColors[id] = original;
                }
                if (color == IconColor.Red)
                {
                    PlayerMaterial.SetColors(0, renderer); // 0 = 赤
                }
                else if (color == IconColor.Yellow)
                {
                    PlayerMaterial.SetColors(5, renderer); // 5 = 黄色
                }
                else
                {
                    material.SetColor(PlayerMaterial.BodyColor, original.body);
                    material.SetColor(PlayerMaterial.BackColor, original.back);
                }
            }

            // 例外で Postfix が飛ばされてもタイマーを壊さない
            public static System.Exception Finalizer(System.Exception __exception)
            {
                if (swapped)
                {
                    swapped = false;
                    DisableDevice.GameAdminTimer = savedGameTimer;
                    DisableDevice.TurnAdminTimer = savedTurnTimer;
                }
                return __exception;
            }
        }
    }
}
