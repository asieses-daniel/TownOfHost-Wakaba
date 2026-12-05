using System;
using System.Text.RegularExpressions;

using TMPro;
using HarmonyLib;
using UnityEngine;
using AmongUs.Data;
using Assets.InnerNet;

using TownOfHost.Templates;
using Object = UnityEngine.Object;
using TownOfHost.Modules;
using System.Linq;

namespace TownOfHost
{
    [HarmonyPatch(typeof(MainMenuManager))]
    public class MainMenuManagerPatch
    {
        private static SimpleButton discordButton;
        // [未使用] アップデート確認は削除済みで使われないため
        // public static SimpleButton UpdateButton { get; private set; }
        // public static SimpleButton UpdateDetailsButton { get; private set; }
        private static SimpleButton RoleInfoButton;
        // [未使用] アップデート確認は削除済みで使われないため
        // public static AnnouncementPopUp UpdateDetailsPopup;

        [HarmonyPatch(nameof(MainMenuManager.Start)), HarmonyPostfix, HarmonyPriority(Priority.Normal)]
        public static void StartPostfix(MainMenuManager __instance)
        {
            SimpleButton.SetBase(__instance.quitButton);
            if (SimpleButton.IsNullOrDestroyed(RoleInfoButton))
            {
                RoleInfoButton = CreateButton(
                    "RoleInfoButton",
                    new(2.4f, -2.6f, 1f), // わかば村: 右下に置く
                    new Color32(51, 156, 126, byte.MaxValue),
                    new Color32(103, 224, 190, byte.MaxValue),
                    () =>
                    {
                        RoleInfoShower.CreateMenu(__instance);
                    },
                    "Role/Achivement"
                );
            }
            //Discordボタンを生成
            if (SimpleButton.IsNullOrDestroyed(discordButton))
            {
                discordButton = CreateButton(
                    "DiscordButton",
                    new(-2.5f, -1f, 1f),
                    new(88, 101, 242, byte.MaxValue),
                    new(148, 161, byte.MaxValue, byte.MaxValue),
                    () => Application.OpenURL(Main.DiscordInviteUrl),
                    "Discord",
                    isActive: Main.ShowDiscordButton);
            }

            // [未使用] アップデート確認は削除済みで使われないため
            // //Updateボタンを生成
            // if (SimpleButton.IsNullOrDestroyed(UpdateButton))
            // {
            //     UpdateButton = CreateButton(
            //         "UpdateButton",
            //         new(0f, -1.7f, 1f),
            //         new(0, 202, 255, byte.MaxValue),
            //         new(60, 255, 255, byte.MaxValue),
            //         () =>
            //         {
            //             //if (!Main.AllowPublicRoom)
            //             //{
            //             UpdateButton.Button.gameObject.SetActive(false);
            //             ModUpdater.StartUpdate(ModUpdater.downloadUrl);
            //             //}
            //             /*else
            //             {
            //                 UpdateButton.Button.gameObject.SetActive(false);
            //                 ModUpdater.GoGithub();
            //             }*/
            //         },
            //         $"{Translator.GetString("updateButton")}\n{ModUpdater.latestTitle}",
            //         new(2.5f, 1f),
            //         isActive: false);
            // }
            // // アップデート(詳細)ボタンを生成
            // if (SimpleButton.IsNullOrDestroyed(UpdateDetailsButton))
            // {
            //     UpdateDetailsButton = CreateButton(
            //         "UpdateDetailsButton",
            //         new(1.3f, -1.9f, 1f),
            //         new(153, 153, 153, byte.MaxValue),
            //         new(209, 209, 209, byte.MaxValue),
            //         () =>
            //         {
            //             if (UpdateDetailsPopup == null)
            //             {
            //                 UpdateDetailsPopup = Object.Instantiate(__instance.announcementPopUp);
            //             }
            //             UpdateDetailsPopup.name = "Update Detail";
            //             UpdateDetailsPopup.gameObject.SetActive(true);
            //             UpdateDetailsPopup.AnnouncementListSlider.SetActive(false);
            //             UpdateDetailsPopup.Title.text = Main.ModName + " " + ModUpdater.latestTitle;
            //             UpdateDetailsPopup.AnnouncementBodyText.text = Regex.Replace(ModUpdater.body.Replace("#", "").Replace("**", ""), @"\[(.*?)\]\(.*?\)", "$1");
            //             UpdateDetailsPopup.DateString.text = "Latest Release";
            //             UpdateDetailsPopup.SubTitle.text = "";
            //             UpdateDetailsPopup.ListScroller.gameObject.SetActive(false);
            //         },
            //         "▽",
            //         new(0.5f, 0.5f),
            //         isActive: false,
            //         toolTip: "UpdateDetailsButtonInfo");
            // }
            // フリープレイの無効化
            var howToPlayButton = __instance.howToPlayButton;
            var freeplayButton = howToPlayButton.transform.parent.Find("FreePlayButton");
#if RELEASE
            if (freeplayButton != null)
            {
                var textm = freeplayButton.transform.FindChild("Text_TMP").GetComponent<TextMeshPro>();
                textm.DestroyTranslator();
                textm.text = Translator.GetString("EditCSp");

                freeplayButton.GetComponent<PassiveButton>().OnClick.AddListener((Action)(() => CustomSpawnEditor.ActiveEditMode = true));
            }
            // フリープレイが消えるのでHowToPlayをセンタリング | 消えないのでしません☆
            //howToPlayButton.transform.SetLocalX(0);
#endif
#if DEBUG
            var csbutton = GameObject.Instantiate(freeplayButton, freeplayButton.parent);
            var textm = csbutton.transform.FindChild("Text_TMP").GetComponent<TextMeshPro>();
            textm.DestroyTranslator();
            textm.text = Translator.GetString("EditCSp");

            csbutton.transform.localPosition = new Vector3(2.8704f, -1.9916f);
            csbutton.transform.localScale = new Vector3(0.6f, 0.6f);
            var pb = csbutton.GetComponent<PassiveButton>();
            pb.inactiveSprites.GetComponent<SpriteRenderer>().color = new(88, 101, 242, byte.MaxValue);
            pb.activeSprites.GetComponent<SpriteRenderer>().color = new(148, 161, byte.MaxValue, byte.MaxValue);
            pb.OnClick.AddListener((Action)(() => CustomSpawnEditor.ActiveEditMode = true));
            freeplayButton.GetComponent<PassiveButton>().OnClick.AddListener((Action)(() => CustomSpawnEditor.ActiveEditMode = false));//ボタンを生成
#endif
        }

        /// <summary>TOHロゴの子としてボタンを生成</summary>
        /// <param name="name">オブジェクト名</param>
        /// <param name="normalColor">普段のボタンの色</param>
        /// <param name="hoverColor">マウスが乗っているときのボタンの色</param>
        /// <param name="action">押したときに発火するアクション</param>
        /// <param name="label">ボタンのテキスト</param>
        /// <param name="scale">ボタンのサイズ 変更しないなら不要</param>
        public static SimpleButton CreateButton(
            string name,
            Vector3 localPosition,
            Color32 normalColor,
            Color32 hoverColor,
            Action action,
            string label,
            Vector2? scale = null,
            bool isActive = true,
            Transform transform = null,
            string toolTip = null)
        {
            var button = new SimpleButton(transform == null ? CredentialsPatch.TohkLogo.transform : transform, name, localPosition, normalColor, hoverColor, action, label, isActive);
            if (scale.HasValue)
            {
                button.Scale = scale.Value;
            }
            if (toolTip != null)
            {
                button.Button.OnMouseOver.AddListener((Action)(() =>
                {
                    var pos = ToolTip.GetMoucePos(new(-1.8f, -0.2f, -30)); //ejectボタンに隠れないように
                    ToolTip.Show(button.Button, Translator.GetString(toolTip), pos);
                }));
                button.Button.OnMouseOut.AddListener((Action)ToolTip.Hide);
            }
            return button;
        }

        [HarmonyPatch(nameof(MainMenuManager.OpenFindGame))]
        [HarmonyPrefix]
        public static bool ClickFindGame()
        {
            return !(VersionInfoManager.version == null || VersionInfoManager.allversion.DisableMM
            || (VersionInfoManager.allversion != null && VersionInfoManager.allversion.DisableMM));
        }
        [HarmonyPatch(nameof(MainMenuManager.OpenEnterCodeMenu))]
        [HarmonyPrefix]
        public static bool ClickOpenEnterCodeMenu()
        {
            return !(VersionInfoManager.version != null && VersionInfoManager.version.DisableRoomJoin == true
            && VersionInfoManager.allversion != null && VersionInfoManager.allversion.DisableRoomJoin == true);
        }
        [HarmonyPatch(nameof(MainMenuManager.ClickBackOnline))]
        [HarmonyPostfix]
        public static void ClickBackOnline(MainMenuManager __instance)
        {
            __instance.ResetScreen();
        }
        // プレイメニュー，アカウントメニュー，クレジット画面が開かれたらロゴとボタンを消す
        [HarmonyPatch(nameof(MainMenuManager.OpenGameModeMenu))]
        [HarmonyPatch(nameof(MainMenuManager.OpenAccountMenu))]
        [HarmonyPatch(nameof(MainMenuManager.OpenCredits))]
        [HarmonyPatch(nameof(MainMenuManager.OpenOnlineMenu))]
        [HarmonyPatch(nameof(MainMenuManager.GoBackCreateGame))]
        [HarmonyPatch(nameof(MainMenuManager.OpenEnterCodeMenu))]
        [HarmonyPatch(nameof(MainMenuManager.OpenRedeemCodeMenu))]
        [HarmonyPostfix]
        public static void OpenMenuPostfix(MainMenuManager __instance)
        {
            var Findbuttongo = GameObject.Find("MainMenuManager/MainUI/AspectScaler/RightPanel/MaskedBlackScreen/OnlineButtons/AspectSize/Scaler/Find Game Button");

            var codebuttongo = GameObject.Find("MainMenuManager/MainUI/AspectScaler/RightPanel/MaskedBlackScreen/OnlineButtons/AspectSize/Scaler/Enter Code Button");
            var Codebutton = codebuttongo.transform.GetComponent<PassiveButton>();

            var createbuttongameobject = GameObject.Find("MainMenuManager/MainUI/AspectScaler/RightPanel/MaskedBlackScreen/OnlineButtons/AspectSize/Scaler/Create Lobby Button");
            var createbutton = createbuttongameobject.transform.GetComponent<PassiveButton>();

            var version = VersionInfoManager.version;
            var allVersion = VersionInfoManager.allversion;

            if (Findbuttongo)
            {
                // var disable = version == null || version.DisableMM || (allVersion != null && allVersion.DisableMM);
                //Findbuttongo.SetActive(!disable);
                Findbuttongo.SetActive(false);
            }
            if (Codebutton && ((VersionInfoManager.version != null && VersionInfoManager.version.DisableRoomJoin == true) ||
            VersionInfoManager.allversion != null && VersionInfoManager.allversion.DisableRoomJoin == true))
            {
                var buttonCollider = Codebutton.GetComponent<BoxCollider2D>();
                buttonCollider.offset = new(100f, 100f);
            }
            if (Main.IsAndroid())
            {
                //    createbutton.GetComponent<BoxCollider2D>().offset = new(100f, 100);
            }

            if (CredentialsPatch.TohkLogo != null)
            {
                CredentialsPatch.TohkLogo.gameObject.SetActive(false);
            }

            {
                var warning = GameObject.Find("MainMenuManager/MainUI/AspectScaler/RightPanel/MaskedBlackScreen/OnlineButtons/AspectSize/CrossplayWarning");
                warning.SetActive(true);
                var TMPobjct = GameObject.Find("MainMenuManager/MainUI/AspectScaler/RightPanel/MaskedBlackScreen/OnlineButtons/AspectSize/CrossplayWarning/CrossPlayText/Text_TMP");

                var TMP = TMPobjct.transform.GetComponent<TextMeshPro>();
                var cantJoin = VersionInfoManager.version != null && VersionInfoManager.version.DisableRoomJoin == true;
                cantJoin |= VersionInfoManager.allversion != null && VersionInfoManager.allversion.DisableRoomJoin == true;
                var text = Main.IsAndroid() ? Translator.GetString("CantAndroidCreateGame") : cantJoin ? Translator.GetString("CantPublickAndJoin") : "";
                TMP.SetText(text);
                _ = new LateTask(() => TMP.SetText(text), 0.05f, "Set", true);
                if (text == "") warning.SetActive(false);
            }
            OptionsMenuBehaviourStartPatch.Instance = null;
        }
        [HarmonyPatch(nameof(MainMenuManager.ResetScreen)), HarmonyPostfix]
        public static void ResetScreenPostfix(MainMenuManager __instance)
        {
            if (CredentialsPatch.TohkLogo != null)
            {
                CredentialsPatch.TohkLogo?.gameObject?.SetActive(true);
            }
        }
        public static void DestroyButton()
        {
        }
    }
    /// <summary>わかば村: メニュー画面右下の「クルーが横切る」ボタンは使わないので消す</summary>
    [HarmonyPatch]
    class EjectMainMenuRemovePatch
    {
        public static void Hide(EjectMainMenu eject)
        {
            if (eject == null) return;
            if (eject.ejectButton != null) eject.ejectButton.SetActive(false);
            if (eject.pressState != null) eject.pressState.SetActive(false);
            eject.gameObject.SetActive(false);
            Logger.Info($"EjectMainMenu を非表示: {eject.gameObject.name}", "EjectMainMenu");
        }

        [HarmonyPatch(typeof(MainMenuManager), nameof(MainMenuManager.Start)), HarmonyPostfix]
        public static void MainMenuStartPostfix()
        {
            foreach (var eject in GameObject.FindObjectsOfType<EjectMainMenu>(true)) Hide(eject);
            // わかば村: 背景をふわふわ漂うクルーも画像に重なるので消す
            foreach (var particles in GameObject.FindObjectsOfType<PlayerParticles>(true))
            {
                particles.gameObject.SetActive(false);
                Logger.Info($"PlayerParticles を非表示: {particles.gameObject.name}", "MainMenu");
            }
        }

        [HarmonyPatch(typeof(EjectMainMenu), nameof(EjectMainMenu.Start)), HarmonyPostfix]
        public static void StartPostfix(EjectMainMenu __instance) => Hide(__instance);

        // 万一ボタンが残っていても押して何も起きないようにする
        [HarmonyPatch(typeof(EjectMainMenu), nameof(EjectMainMenu.EjectCrewmate)), HarmonyPrefix]
        public static bool EjectCrewmatePrefix(EjectMainMenu __instance)
        {
            Hide(__instance);
            return false;
        }
    }
}