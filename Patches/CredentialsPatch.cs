using System.Globalization;
using System.Text;
using HarmonyLib;
using TMPro;
using UnityEngine;

using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Templates;
using static TownOfHost.Translator;

namespace TownOfHost
{
    [HarmonyPatch]
    public static class CredentialsPatch
    {
        public static SpriteRenderer TohkLogo { get; private set; }
        private static TextMeshPro pingTrackerCredential = null;
        private static AspectPosition pingTrackerCredentialAspectPos = null;
        private static float deltaTime = 0.0f;

        [HarmonyPatch(typeof(PingTracker), nameof(PingTracker.Update))]
        class PingTrackerUpdatePatch
        {
            static StringBuilder sb = new();
            static StringBuilder exSb = new();
            static void Postfix(PingTracker __instance)
            {
                if (pingTrackerCredential == null)
                {
                    var uselessPingTracker = Object.Instantiate(__instance, __instance.transform.parent);
                    pingTrackerCredential = uselessPingTracker.GetComponent<TextMeshPro>();
                    Object.Destroy(uselessPingTracker);
                    pingTrackerCredential.alignment = TextAlignmentOptions.TopRight;
                    pingTrackerCredential.rectTransform.pivot = new(1f, 0.7f);  // 中心を右上角に設定
                    pingTrackerCredentialAspectPos = pingTrackerCredential.GetComponent<AspectPosition>();
                    pingTrackerCredentialAspectPos.Alignment = AspectPosition.EdgeAlignments.RightTop;
                    pingTrackerCredential.gameObject.name = "CredentialText";

                    if (GameStates.IsFreePlay && !uselessPingTracker.gameObject.active)
                        uselessPingTracker.gameObject.SetActive(true);
                }
                if (pingTrackerCredentialAspectPos)
                {
                    pingTrackerCredentialAspectPos.DistanceFromEdge = DestroyableSingleton<HudManager>.InstanceExists && DestroyableSingleton<HudManager>.Instance.Chat.chatButton.gameObject.active
                        ? new(2.5f, 0, 0)
                        : new(1.8f, 0, 0);
                }

                if ((FixedUpdatePatch.timer is 1 && GameStates.InGame) || GameStates.IsLobby || GameStates.IsFreePlay)
                {
                    sb.Clear();

                    sb.Append("\r\n").Append($"<{Main.ModColor}>{Main.ModName}</color> v{Main.PluginShowVersion}");
                    if (Main.DebugVersion) sb.Append($"<{Main.ModColor}>☆Debug☆</color>");

                    if (!GameStates.IsFreePlay)
                    {
                        if ((Options.NoGameEnd.OptionMeGetBool() && GameStates.IsLobby) || (Main.DontGameSet && !GameStates.IsLobby)) sb.Append($"\r\n").Append(Utils.ColorString(Color.red, GetString("NoGameEnd")));

                        switch (Options.CurrentGameMode)
                        {
                            case CustomGameMode.TaskBattle: sb.Append($"\r\n").Append(Utils.ColorString(Color.cyan, GetString("TaskBattle"))); break;
                        }
                        if (Options.EnableGM.OptionMeGetBool()) sb.Append($"\r\n").Append(Utils.ColorString(UtilsRoleText.GetRoleColor(CustomRoles.GM), GetString("GM")));
                        if (!GameStates.IsModHost) sb.Append($"\r\n").Append(Utils.ColorString(Color.red, GetString("Warning.NoModHost")));
                        if (DebugModeManager.IsDebugMode)
                        {
                            sb.Append("\r\n");
                            sb.Append(DebugModeManager.EnableTOHkDebugMode.OptionMeGetBool() ? "<#0066de>DebugMode</color>" : Utils.ColorString(Color.green, "デバッグモード"));
                        }

                        exSb.Clear();

                        // #ffef39
                        if (Options.ExHideChatCommand.GetBool())
                            exSb.Append($"<#ffdfaf>Ⓗ</color> ");
                        if (Options.ExAftermeetingflash.GetBool())
                            exSb.Append($"<#d62c12>Ⓚ</color> ");
                        if (Options.FixSpawnPacketSize.GetBool())
                            exSb.Append($"<#ffef39>Ⓟ</color> ");
                        if (Options.ExRpcWeightR.GetBool())
                            exSb.Append($"<#3d83c5>Ⓡ</color> ");

                        if (exSb.Length > 0)
                        {
                            sb.Append("\r\n<size=50%>").Append(exSb).Append("</size>");
                        }
                    }
                    else if (CustomSpawnEditor.ActiveEditMode)
                    {
                        sb.Append($"\r\n").Append(Utils.ColorString(Color.cyan, GetString("ED.CSE")));
                    }

                    if (GameStates.IsLobby)
                    {
                    }

                    pingTrackerCredential.text = sb.ToString();
                }
#if DEBUG
                if (Main.ViewPingDetails.Value)
                {
                    var serverName = GameStates.IsOnlineGame ? (Main.IsCs() ? ServerManager.Instance.CurrentRegion.Name : GetString(ServerManager.Instance.CurrentRegion.TranslateName)) : "ローカル";
                    deltaTime += (Time.unscaledDeltaTime - deltaTime) * 0.1f;
                    float fps = 1.0f / deltaTime;
                    __instance.text.text += $"({AmongUsClient.Instance.Ping / 1000f}秒/{serverName}/FPS: {Mathf.Ceil(fps)})\n";
                    __instance.text.alignment = TextAlignmentOptions.Top;
                }
                else __instance.text.alignment = TextAlignmentOptions.TopLeft;
#endif
            }
        }
        public static string Subver;
        [HarmonyPatch(typeof(VersionShower), nameof(VersionShower.Start))]
        class VersionShowerStartPatch
        {
            static TextMeshPro SpecialEventText;
            static void Postfix(VersionShower __instance)
            {
                if (!__instance) return;

                TMPTemplate.SetBase(__instance.text);

                CreateText();

                ErrorText.Create(__instance.text);
                if (Main.hasArgumentException && ErrorText.Instance != null)
                {
                    ErrorText.Instance.AddError(ErrorCode.Main_DictionaryError);
                }

                VersionChecker.Check();
#if DEBUG
                if (OptionItem.IdDuplicated)
                {
                    ErrorText.Instance.AddError(ErrorCode.OptionIDDuplicate);
                }
#endif

                if (SpecialEventText == null && TohkLogo != null)
                {
                    SpecialEventText = TMPTemplate.Create(
                        "SpecialEventText",
                        "",
                        Color.white,
                        alignment: TextAlignmentOptions.Center,
                        parent: TohkLogo.transform);
                    SpecialEventText.name = "SpecialEventText";
                    SpecialEventText.fontSizeMin = 3f;
                    SpecialEventText.transform.localPosition = new Vector3(0f, 0.8f, 0f);
                    SpecialEventText?.gameObject?.SetActive(true);
                }
                if (!SpecialEventText) return;
                SpecialEventText.enabled = TitleLogoPatch.amongUsLogo != null;
                if (Event.IsInitialRelease)
                {
                    SpecialEventText.text = $"Happy Birthday to {Main.ModName}!";
                    if (ColorUtility.TryParseHtmlString(Main.ModColor, out var col))
                    {
                        SpecialEventText.color = col;
                    }
                }
                if (Event.IsChristmas && CultureInfo.CurrentCulture.Name == "ja-JP")
                {
                    //このソースコ―ドを見た人へ。口外しないでもらえると嬉しいです...
                    //To anyone who has seen this source code. I would appreciate it if you would keep your mouth shut...
                    SpecialEventText.text = $"何とは言いませんが、特別な日ですね。\n<size=15%>\n\n末永く爆発しろ</size>";
                    SpecialEventText.color = UtilsRoleText.GetRoleColor(CustomRoles.Lovers);
                }
            }
        }

        public static TextMeshPro CreateText()
        {
            var Debugver = "";
            if (Main.DebugVersion) Debugver = $"<{Main.ModColor}>☆Debug☆</color>";
            Subver = "";
            if (FindAGameManager._instance)
            {
                Main.credentialsText = $"<{Main.ModColor}>{Main.ModName}</color> v{Main.PluginShowVersion}" + Debugver;
#if DEBUG
                if (!GameStates.InGame) Main.credentialsText += $"\n<{Main.ModColor}>{ThisAssembly.Git.Branch}({ThisAssembly.Git.Commit})</color>";
#endif
                var findGameCredentials = TMPTemplate.Create(
                    "TOHCredentialsText",
                    Main.credentialsText,
                    fontSize: 2f,
                    alignment: TextAlignmentOptions.Right,
                    setActive: true);
                findGameCredentials.transform.position = new Vector3(2.5f, -2.858f, 5f);
#if DEBUG
                findGameCredentials.transform.position += new Vector3(0, 0.185f);
#endif
                return findGameCredentials;
            }

            // わかば村: メインメニューでは背景の画像と重ならないよう、上部のヘッダー(名前と友達ボタンの間)に短く表示する
            Main.credentialsText = $"<{Main.ModColor}>TOH-W</color> {Main.PluginShowVersion}" + Debugver;
#if DEBUG
            if (!GameStates.InGame) Main.credentialsText += $" <size=60%><{Main.ModColor}>{ThisAssembly.Git.Branch}({ThisAssembly.Git.Commit})</color></size>";
#endif
            var credentials = TMPTemplate.Create(
                "TOHCredentialsText",
                Main.credentialsText,
                fontSize: 2.5f,
                alignment: TextAlignmentOptions.Right,
                setActive: true);
            credentials.transform.position = new Vector3(0.95f, 2.63f, -5f);
            return credentials;
        }

        [HarmonyPatch(typeof(MainMenuManager), nameof(MainMenuManager.Start))]
        class TitleLogoPatch
        {
            public static GameObject amongUsLogo;

            [HarmonyPriority(Priority.VeryHigh)]
            static void Postfix(MainMenuManager __instance)
            {
                amongUsLogo = GameObject.Find("LOGO-AU");

                var rightpanel = __instance.gameModeButtons.transform.parent;
                var logoObject = new GameObject("titleLogo_TOHk");
                var logoTransform = logoObject.transform;
                TohkLogo = logoObject.AddComponent<SpriteRenderer>();
                logoTransform.parent = rightpanel;
                logoTransform.localPosition = new(0f, 0.15f, 1f);
                logoTransform.localScale *= 1.0f;
                // TOH-Kのロゴ画像は使わず、Mod名を文字で表示する
                // (ほかのボタンや表示がこのオブジェクトを親にしているので、オブジェクト自体は残す)
                TohkLogo.sprite = null;
                var aspectScaler = rightpanel.parent?.parent;
                SetBackgroundImage(aspectScaler);
                HideFrames(aspectScaler);
                AddMenuBackdrops(rightpanel);
            }
            /// <summary>
            /// わかば村: 「プレイ」などを押したときに右側に出るメニューの後ろに、半透明の黒い板を敷く<br/>
            /// (見出しの文字や線が背景の画像と重なって見えにくくならないようにする)
            /// </summary>
            static void AddMenuBackdrops(Transform blackScreen)
            {
                var blackScreenRenderer = blackScreen?.GetComponent<SpriteRenderer>();
                if (blackScreenRenderer == null) return;
                foreach (var menuName in new[] { "GameModeButtons", "AccountButtons", "OnlineButtons", "EnterCodeButtons", "ReedemCode" })
                {
                    var menu = blackScreen.Find(menuName);
                    if (menu == null) continue;
                    var backdrop = new GameObject("WakabaMenuBackdrop").AddComponent<SpriteRenderer>();
                    backdrop.transform.SetParent(menu, false);
                    backdrop.sprite = blackScreenRenderer.sprite;
                    backdrop.color = new Color(0f, 0f, 0f, 0.6f);
                    // 元の黒い画面と同じ場所・大きさにして、メニューの中身より奥に置く
                    var screenScale = blackScreen.lossyScale;
                    var menuScale = menu.lossyScale;
                    // 左のボタンに重ならないよう、少し小さくして右に寄せる
                    backdrop.transform.localScale = new(screenScale.x / menuScale.x * 0.92f, screenScale.y / menuScale.y * 0.95f, 1f);
                    backdrop.transform.position = new(blackScreen.position.x + 0.3f, blackScreen.position.y, menu.position.z + 1.5f);
                }
            }
            /// <summary>わかば村: 背景(宇宙船の画像)をタイトル画像(ロゴ入り)に差し替え、画面いっぱいに表示する</summary>
            static void SetBackgroundImage(Transform aspectScaler)
            {
                var background = aspectScaler?.Find("BackgroundTexture")?.GetComponent<SpriteRenderer>();
                if (background == null || background.sprite == null) return;
                var image = UtilsSprite.LoadSprite("TownOfHost.Resources.Wakaba.MenuImage.png", 100f);
                if (image == null) return;
                // 元の背景と同じ大きさになるようにする(元の背景は画面に合わせて拡大される)
                var original = background.sprite;
                var originalWidth = original.rect.width / original.pixelsPerUnit;
                var texture = image.texture;
                background.sprite = Sprite.Create(texture, new(0, 0, texture.width, texture.height), new(0.5f, 0.5f), texture.width / originalWidth);
                // 元の背景は窓の部分がくり抜かれていて、奥の星空が見えるようになっているので、くり抜きをやめる
                background.maskInteraction = SpriteMaskInteraction.None;
            }
            /// <summary>わかば村: 左右のパネルの枠と、右側の黒い画面を消して背景の画像が見えるようにする</summary>
            static void HideFrames(Transform aspectScaler)
            {
                if (aspectScaler == null) return;
                static void HideRenderer(Transform t)
                {
                    var sr = t?.GetComponent<SpriteRenderer>();
                    if (sr != null) sr.enabled = false;
                }
                var rightPanel = aspectScaler.Find("RightPanel");
                HideRenderer(rightPanel);
                HideRenderer(rightPanel?.Find("MaskedBlackScreen"));
                HideRenderer(rightPanel?.Find("ScreenCover"));
                rightPanel?.Find("WindowShine")?.gameObject.SetActive(false);
                HideRenderer(aspectScaler.Find("LeftPanel"));
            }
        }
        [HarmonyPatch(typeof(ModManager), nameof(ModManager.LateUpdate))]
        class ModManagerLateUpdatePatch
        {
            static int oldcount;
            static float olddeltimer;
            static float timer = 0;
            public static void Prefix(ModManager __instance)
            {
                __instance.ShowModStamp();

                LateTask.Update(Time.deltaTime);
                CheckMurderPatch.Update();

                if (Main.MegCount > 49)
                {
                    timer += Time.deltaTime;

                    if (timer > 1)
                    {
                        timer = 0;
                        olddeltimer = 0;
                        Main.MegCount = 0;
                    }
                }
                else if (Main.MegCount == oldcount)
                {
                    olddeltimer += Time.deltaTime;

                    if (olddeltimer > 1.3f)
                    {
                        timer = 0;
                        olddeltimer = 0;
                        Main.MegCount = 0;
                    }
                }

                oldcount = Main.MegCount;
            }
            public static void Postfix(ModManager __instance)
            {
                var offset_y = HudManager.InstanceExists ? 1.6f : 0.9f;
                __instance.ModStamp.transform.position = AspectPosition.ComputeWorldPosition(
                    __instance.localCamera, AspectPosition.EdgeAlignments.RightTop,
                    new Vector3(0.4f, offset_y, __instance.localCamera.nearClipPlane + 0.1f));
            }
        }
    }
}
