using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

using Object = UnityEngine.Object;
using TownOfHost.Roles.Core;
using static TownOfHost.Translator;
using static TownOfHost.GameSettingMenuStartPatch;

namespace TownOfHost
{
    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.RpcSyncSettings))]
    public class RpcSyncSettingsPatch
    {
        public static void Postfix()
        {
            OptionShower.Update = true;
            OptionItem.SyncAllOptions();
        }
    }
    [HarmonyPatch(typeof(GameSettingMenu), nameof(GameSettingMenu.Close))]
    class GameSettingMenuClosePatch
    {
        public static bool Prefix()
        {
            if (ShowFilter.CallEsc(true)) return false;
            if (ShowRandomSpawnOption.CallEsc(true)) return false;
            return true;
        }
        public static void Postfix()
        {
            if (ShowFilter.CallEsc()) return;
            if (ShowRandomSpawnOption.CallEsc()) return;
            ModSettingsButton = null;
            ModSettingsTab = null;
            activeonly = null;
            webhookButton = null;
            discordButton = null;
            PresetMenu.DiscordMode = false;
            ActiveOnlyMode = false;
            list = null;
            scOptions = null;
            crlist = null;
            crOptions = null;
            roleopts = new();
            rolebutton = new();
            roleInfobutton = new();
            RoleTile.Clear();
            IsClick = false;
            ModoruTabu = (TabGroup.MainSettings, 0);
            tabGenerated = null;
            ShowFilter.CloseOptionMenu();
            ShowRandomSpawnOption.CloseOptionMenu();
            VanillaOptionHolder.SetOptinItem();
            StringOptionStartPatch.all?.Clear();
            NumberOptionStartPatch.all?.Clear();
            ToggleOptionStartPatch.all?.Clear();
        }
    }

    [HarmonyPatch(typeof(GameOptionsMenu))]
    class GameOptionsMenuInitializePatch
    {
        public static bool CheckModMenu(GameOptionsMenu __instance) => __instance.name.IndexOf("-Stg".AsSpan().ToString(), StringComparison.Ordinal) > 0;
        [HarmonyPrefix]
        [HarmonyPatch(nameof(GameOptionsMenu.Awake))]
        [HarmonyPatch(nameof(GameOptionsMenu.CloseMenu))]
        public static bool CheckPrefix(GameOptionsMenu __instance)
            => !CheckModMenu(__instance);

        [HarmonyPatch(nameof(GameOptionsMenu.Initialize)), HarmonyPrefix]
        public static bool InitializePrefix(GameOptionsMenu __instance)
        {
            if (!CheckModMenu(__instance)) return true;
            __instance.cachedData = GameOptionsManager.Instance.CurrentGameOptions;
            return false;
        }
    }

    [HarmonyPatch(typeof(GameSettingMenu), nameof(GameSettingMenu.Start))]
    class GameSettingMenuStartPatch
    {
        public static bool ShowModSetting;
        public static PassiveButton ModSettingsButton;
        public static RolesSettingsMenu ModSettingsTab;
        public static PassiveButton activeonly;
        /// <summary>TOHW: 「有効なMap設定/役職のみ表示する」の隣に置く、配役設定をウェブフックへ送るボタン</summary>
        public static PassiveButton webhookButton;
        /// <summary>TOHW: Discord の自動ミュートの紐づけパネル(ゲーム・プリセット画面)を開くボタン</summary>
        public static PassiveButton discordButton;
        public static bool ActiveOnlyMode;

        /// <summary>
        /// TOHW: 配役設定をウェブフックへ送るボタンを作る。<br/>
        /// 押すと、今の参加者と配役の設定を YouTube の概要欄に貼れる形で送る(ホストのロビーでのみ)
        /// </summary>
        static void CreateWebhookButton(PassiveButton template, Transform parent)
        {
            webhookButton = Object.Instantiate(template, parent);
            webhookButton.gameObject.name = "SendWebhookSettings";
            webhookButton.buttonText.DestroyTranslator();
            webhookButton.buttonText.text = GetString("SendWebhookSettings");
            var color = StringHelper.CodeColor("#8fd14f");
            webhookButton.inactiveSprites.GetComponent<SpriteRenderer>().color =
            webhookButton.activeSprites.GetComponent<SpriteRenderer>().color = color;
            webhookButton.selectedSprites.GetComponent<SpriteRenderer>().color = color.ShadeColor(-0.2f);
            webhookButton.OnClick = new();
            webhookButton.OnClick.AddListener((Action)(() =>
            {
                webhookButton.selected = false;
                if (AmongUsClient.Instance?.AmHost == true && GameStates.IsLobby)
                    TownOfHost.Modules.WakabaWebhook.SendGameSettings();
            }));
            webhookButton.gameObject.SetActive(false);
        }

        /// <summary>TOHW: Discord の自動ミュートの紐づけパネルを開くボタンを作る</summary>
        static void CreateDiscordButton(PassiveButton template, Transform parent)
        {
            discordButton = Object.Instantiate(template, parent);
            discordButton.gameObject.name = "OpenDiscordAutoMuteConfig";
            discordButton.buttonText.DestroyTranslator();
            discordButton.buttonText.text = GetString("DiscordLinkPanel");
            var color = StringHelper.CodeColor("#5865f2");
            discordButton.inactiveSprites.GetComponent<SpriteRenderer>().color =
            discordButton.activeSprites.GetComponent<SpriteRenderer>().color = color;
            discordButton.selectedSprites.GetComponent<SpriteRenderer>().color = color.ShadeColor(-0.2f);
            discordButton.OnClick = new();
            discordButton.OnClick.AddListener((Action)(() =>
            {
                discordButton.selected = false;
                if (AmongUsClient.Instance?.AmHost != true) return;
                // 「ゲーム・プリセット」画面へ移り、Discord パネルに切り替える
                GameSettingMenu.Instance.GamePresetsButton.OnClick.Invoke();
                PresetMenu.SetDiscordMode(true);
            }));
            discordButton.gameObject.SetActive(false);
        }
        public static Il2CppSystem.Collections.Generic.List<PassiveButton> tabButtons;
        public static CustomRoles NowRoleTab;
        public static CustomRoles Nowinfo;
        public static Dictionary<TabGroup, GameOptionsMenu> list = new();
        public static Dictionary<TabGroup, Il2CppSystem.Collections.Generic.List<OptionBehaviour>> scOptions = new();
        public static Dictionary<CustomRoles, GameOptionsMenu> crlist = new();
        public static Dictionary<CustomRoles, Il2CppSystem.Collections.Generic.List<OptionBehaviour>> crOptions = new();
        public static List<OptionItem> roleopts = new();
        public static Dictionary<CustomRoles, PassiveButton> rolebutton = new();
        public static Dictionary<CustomRoles, PassiveButton> roleInfobutton = new();
        public static (TabGroup, float) ModoruTabu;
        public static bool IsClick = false;
        public static TMPro.TextMeshPro InfoTimer;
        public static TMPro.TextMeshPro InfoCount;
        public static StringOption BaseOption;
        public static float roletaby;
        public static HashSet<TabGroup> tabGenerated;

        public static void Postfix(GameSettingMenu __instance)
        {
            var ErrorNumber = 0;

            try
            {
                var size = __instance.transform.localScale;
                __instance.transform.localScale = new(1, 1, 1);
                ModoruTabu = (TabGroup.MainSettings, 0);
                roleopts = new();
                rolebutton = new();
                roleInfobutton = new();
                NowRoleTab = CustomRoles.NotAssigned;
                tabGenerated = new();
                if (HudManager.Instance?.TaskPanel?.open is true)
                {
                    HudManager.Instance.TaskPanel.ToggleOpen();
                }
                else if (HudManager.Instance?.TaskPanel?.open is null)
                {
                    Logger.Error("HudManagerがnull!", "OptionMenu");
                }
                ActiveOnlyMode = false;
                var GamePresetButton = __instance.GamePresetsButton;
                var GameSettingsButton = __instance.GameSettingsButton;
                var RoleSettingsButton = __instance.RoleSettingsButton;

                ModSettingsButton = Object.Instantiate(RoleSettingsButton, RoleSettingsButton.transform.parent);
                activeonly = Object.Instantiate(GamePresetButton, __instance.RoleSettingsTab.transform.parent);
                CreateWebhookButton(GamePresetButton, __instance.RoleSettingsTab.transform.parent);
                CreateDiscordButton(GamePresetButton, __instance.RoleSettingsTab.transform.parent);

                ErrorNumber = 1;
                if (activeonly)
                {
                    activeonly.buttonText.text = $"{GetString("ActiveOptionOnly")} <size=5>(OFF)</size>";
                    activeonly.gameObject.name = "ActiveOnly";

                    activeonly.inactiveSprites.GetComponent<SpriteRenderer>().color =
                    activeonly.activeSprites.GetComponent<SpriteRenderer>().color =
                    activeonly.selectedSprites.GetComponent<SpriteRenderer>().color = ModColors.bluegreen;
                    activeonly.buttonText.DestroyTranslator();
                }

                GamePresetButton.transform.localScale = new(0.45f, 0.45f);
                GamePresetButton.transform.localPosition = new Vector3(-3.76f, -0.62f, -2);

                GamePresetButton.OnClick = new();
                GamePresetButton.OnClick.AddListener((Action)(() =>
                {
                    IsClick = true;
                    // TOHW: このボタンでは Discord パネルを閉じ、通常のプリセット画面にする
                    // (Discord紐づけボタンは、このあと Discord パネルに切り替え直す)
                    PresetMenu.SetDiscordMode(false);
                    __instance.ChangeTab(0, false);
                }));

                RoleSettingsButton.gameObject.SetActive(false);

                ModSettingsButton.gameObject.name = "TownOfHostSetting";
                ModSettingsButton.buttonText.text = Main.ModName;
                var activeSprite = ModSettingsButton.activeSprites.GetComponent<SpriteRenderer>();
                var selectedSprite = ModSettingsButton.selectedSprites.GetComponent<SpriteRenderer>();
                activeSprite.color = StringHelper.CodeColor(Main.ModColor);
                selectedSprite.color = StringHelper.CodeColor(Main.ModColor).ShadeColor(-0.2f);
                ModSettingsButton.buttonText.DestroyTranslator();//翻訳破壊☆

                ModSettingsButton.OnMouseOver.AddListener((Action)(() => { if (Controller.currentTouchType == Controller.TouchType.Joystick) __instance.ChangeTab(3, true); }));
                ControllerManager.Instance.CurrentUiState.SelectableUiElements.Add(ModSettingsButton);

                ErrorNumber = 2;
                activeonly.OnClick = new();
                activeonly.OnClick.AddListener((Action)(() =>
                {
                    if (ModSettingsButton.selected)
                    {
                        ActiveOnlyMode = !ActiveOnlyMode;
                        activeonly.inactiveSprites.GetComponent<SpriteRenderer>().color =
                        activeonly.activeSprites.GetComponent<SpriteRenderer>().color =
                        activeonly.selectedSprites.GetComponent<SpriteRenderer>().color = ActiveOnlyMode ? ModColors.GhostRoleColor : ModColors.bluegreen;
                        var now = ActiveOnlyMode ? "ON" : "OFF";
                        activeonly.buttonText.text = $"{GetString("ActiveOptionOnly")} <size=5>({now})</size>";
                        activeonly.selected = false;
                        ModSettingsTab.scrollBar.velocity = Vector2.zero;
                        ModSettingsTab.scrollBar.Inner.localPosition = new Vector3(ModSettingsTab.scrollBar.Inner.localPosition.x, 0, ModSettingsTab.scrollBar.Inner.localPosition.z);
                        ModSettingsTab.scrollBar.ScrollRelative(Vector2.zero);
                    }
                }));
                activeonly.gameObject.SetActive(false);

                ModSettingsTab = Object.Instantiate(__instance.RoleSettingsTab, __instance.RoleSettingsTab.transform.parent);
                ModSettingsTab.name = "ModSettingTab";
                var backButton = ModSettingsTab.BackButton.Cast<PassiveButton>();
                backButton.OnClick = new();
                backButton.OnClick.AddListener((Action)(() => { ModSettingsTab.CloseMenu(); __instance.ChangeTab(3, true); }));
                roletaby = ModSettingsTab.transform.position.y;

                Dictionary<TabGroup, GameObject> menus = new();
                Dictionary<CustomRoles, GameObject> crmenus = new();

                __instance?.GameSettingsTab?.gameObject?.SetActive(true);
                GameObject.Find("Main Camera/PlayerOptionsMenu(Clone)/MainArea/ModSettingTab/Gradient")?.SetActive(false);

                BaseOption = GameObject.Find("Main Camera/PlayerOptionsMenu(Clone)/MainArea/GAME SETTINGS TAB/Scroller/SliderInner/GameOption_String(Clone)")?.GetComponent<StringOption>();

                ErrorNumber = 4;

                list = new();
                scOptions = new();
                crlist = new();
                crOptions = new();

                var TabLength = EnumHelper.GetAllValues<TabGroup>().Length;

                ErrorNumber = 5;
                for (var i = 0; i < TabLength; i++)
                {
                    var tab = (TabGroup)i;
                    var optionsMenu = new GameObject($"{tab}-Stg").AddComponent<GameOptionsMenu>();
                    var transform = optionsMenu.transform;
                    transform.SetParent(ModSettingsTab.AdvancedRolesSettings.transform.parent);
                    transform.localPosition = new Vector3(0.7789f, -0.5101f);
                    list.Add(tab, optionsMenu);
                    scOptions[tab] = new();
                }
                foreach (var role in EnumHelper.GetAllValues<CustomRoles>())
                {
                    var optionsMenu = new GameObject($"{role}-Stg").AddComponent<GameOptionsMenu>();
                    var transform = optionsMenu.transform;
                    transform.SetParent(ModSettingsTab.AdvancedRolesSettings.transform.parent);
                    transform.localPosition = new Vector3(0.7789f, -0.5101f);
                    crlist.Add(role, optionsMenu);
                    crOptions[role] = new();
                }

                ErrorNumber = 6;

                ErrorNumber = 7;
                var templateTabButton = ModSettingsTab.AllButton;

                ModSettingsTab.roleTabs = new();
                tabButtons = new();

                for (var i = 0; i < TabLength; i++)
                {
                    var tab = (TabGroup)i;
                    var tabs = list[tab];
                    Il2CppSystem.Collections.Generic.List<OptionBehaviour> options = new();
                    tabs.Children = scOptions[tab];
                    tabs.gameObject.SetActive(false);
                    tabs.enabled = true;
                    menus.Add(tab, tabs.gameObject);

                    var tabButton = Object.Instantiate(templateTabButton, templateTabButton.transform.parent);
                    tabButton.name = tab.ToString();
                    // TOHW: マッド役職タブは使わないので隠して詰める
                    var pos = i > (int)TabGroup.MadmateRoles ? i - 1 : i;
                    tabButton.transform.position = templateTabButton.transform.position + new Vector3((0.762f * pos * 0.8f) + (0.762f * pos * 0.2f), 0, -300f);
                    if (tab is TabGroup.MadmateRoles) tabButton.gameObject.SetActive(false);
                    // TOHW: バニラのタブの上に、TOHW のタブアイコン(文字なし)を出す
                    tabButton.buttonText.DestroyTranslator();
                    tabButton.buttonText.text = "";
                    SetTabIcon(tabButton, tab);

                    tabButtons.Add(tabButton);
                }
                Object.Destroy(templateTabButton.buttonText.gameObject);
                ErrorNumber = 8;

                foreach (var role in EnumHelper.GetAllValues<CustomRoles>())
                {
                    var tabs = crlist[role];
                    Il2CppSystem.Collections.Generic.List<OptionBehaviour> options = new();
                    tabs.Children = crOptions[role];
                    tabs.gameObject.SetActive(false);
                    tabs.enabled = true;
                    crmenus.Add(role, tabs.gameObject);
                }

                ErrorNumber = 9;
                //一旦全部作ってから
                for (var i = 0; i < TabLength; i++)
                {
                    var tab = (TabGroup)i;
                    var tabButton = tabButtons[i];
                    if (tabButton == null) continue;

                    tabButton.OnClick = new();
                    tabButton.OnClick.AddListener((Action)(() =>
                    {
                        for (var i = 0; i < TabLength; i++)
                        {
                            var n = (TabGroup)i;
                            var tabButton = tabButtons[i];
                            if (tab != n) menus[n].SetActive(false);
                            tabButton.SelectButton(false);
                        }
                        crmenus[NowRoleTab].SetActive(false);
                        NowRoleTab = CustomRoles.NotAssigned;
                        tabButton.SelectButton(true);
                        menus[tab].SetActive(true);
                        var tabTitle = ModSettingsTab.quotaHeader;
                        CategoryHeaderEditRole[] tabSubTitle = tabTitle.transform.parent.GetComponentsInChildren<CategoryHeaderEditRole>();
                        tabTitle.Title.DestroyTranslator();
                        tabTitle.Title.text = GetString("TabGroup." + tab);

                        tabTitle.Background.color = ModColors.Gray;
                        tabTitle.Title.color = Color.white;

                        ModSettingsTab.scrollBar.velocity = Vector2.zero;
                        ModSettingsTab.scrollBar.Inner.localPosition = new Vector3(ModSettingsTab.scrollBar.Inner.localPosition.x, 0, ModSettingsTab.scrollBar.Inner.localPosition.z);
                        ModSettingsTab.scrollBar.ScrollRelative(Vector2.zero);
                        foreach (var sub in tabSubTitle)
                        {
                            Object.Destroy(sub.gameObject);
                        }

                        CreateOptions(tab, menus, crmenus, __instance.RoleSettingsTab.transform.parent);
                    }));

                    ModSettingsTab.roleTabs.Add(tabButton);
                }

                ErrorNumber = 11;

                ModSettingsButton.OnClick = new();
                ModSettingsButton.OnClick.AddListener((Action)(() =>
                {
                    __instance.ChangeTab(3, false);

                    if (ShowModSetting)
                    {
                        _ = new LateTask(() =>
                        {
                            if (!(ModSettingsTab?.gameObject?.active ?? false)) return;
                            ShowModSetting = false;
                            if (tabButtons[0] != null)
                                tabButtons[0].OnClick.Invoke();
                        }, 0.05f, "", true);
                    }
                }));

                ErrorNumber = 12;
                __instance.GameSettingsTab.gameObject.SetActive(false);

                ErrorNumber = 13;

                CreateLobbyInfo();

                ErrorNumber = 14;
                __instance.transform.localScale = size;
            }
            catch (Exception Error)
            {
                Logger.Error($"Error:{ErrorNumber}\n{Error.ToString()}", "OptionMenu");
            }

            void CreateLobbyInfo()
            {
                var baseTimer = GameStartManager._instance.RulesPresetText.transform.parent;
                var baseCount = GameStartManager._instance.PlayerCounter.transform.parent;

                var timer = GameObject.Instantiate(baseTimer, __instance.transform);
                var count = GameObject.Instantiate(baseCount, __instance.transform);

                // TOHW: 左上の歯車ボタンを消したので、空いた分だけ左に寄せている
                timer.transform.localPosition = new(-1.7905f - 2.15f, 3.9055f, -200f);
                count.transform.localPosition = new(-2.35f - 2.15f, 2.6545f, -200f);

                timer.transform.localScale = new(0.45f, 0.45f, 1);
                count.transform.localScale = new(0.45f, 0.45f, 1);

                InfoTimer = timer.transform.GetComponentInChildren<TMPro.TextMeshPro>();
                InfoCount = count.transform.GetComponentInChildren<TMPro.TextMeshPro>();
            }
        }

        static Sprite LabelSprite;
        /// <summary>TOHW: タブボタンの背景いっぱいにアイコン画像を重ねる</summary>
        static void SetTabIcon(PassiveButton tabButton, TabGroup tab)
        {
            // マッド役職タブは隠しているのでアイコンもない
            if (tab is TabGroup.MadmateRoles) return;
            var sprite = UtilsSprite.LoadSprite($"TownOfHost.Resources.Wakaba.Tabs.Tab_{tab}.png", 100f);
            if (sprite == null) return;

            // タブの背景(いちばん大きい画像)の大きさに合わせる
            SpriteRenderer background = null;
            foreach (var sr in tabButton.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (background == null || sr.bounds.size.sqrMagnitude > background.bounds.size.sqrMagnitude) background = sr;
            }

            var icon = new GameObject("WakabaTabIcon").AddComponent<SpriteRenderer>();
            icon.transform.SetParent(tabButton.transform, false);
            icon.sprite = sprite;
            icon.transform.localPosition = new(0f, 0f, -1f);
            if (background != null)
            {
                // タブの背景よりはっきり手前(カメラ寄り)に置く
                icon.transform.position = new(background.bounds.center.x, background.bounds.center.y, background.transform.position.z - 1f);
                // UIのカメラにだけ映るレイヤーに合わせないと表示されない
                icon.gameObject.layer = background.gameObject.layer;
                icon.maskInteraction = background.maskInteraction;
                // 前後は位置(z)で決める(描画順を上げると、上に重なる別の画面よりも手前に出てしまう)
                icon.sortingOrder = background.sortingOrder;
                // 背景の短い辺の85%に収める
                var target = Mathf.Min(background.bounds.size.x, background.bounds.size.y) * 0.85f;
                var current = Mathf.Max(icon.bounds.size.x, icon.bounds.size.y);
                if (current > 0f) icon.transform.localScale *= target / current;
            }
        }

        public static void CreateOptions(TabGroup tab, Dictionary<TabGroup, GameObject> menus, Dictionary<CustomRoles, GameObject> crmenus, Transform tabtransfrom, bool forceAllTabs = false)
        {
            if (!forceAllTabs && tabGenerated.Contains(tab)) return;
            var template = GetTeamplate();
            if (template == null) return;
            // TOHW: TOH-K のラベル画像は使わず、同じ大きさの白い四角を描く(色は行ごとに付く)
            // ※バニラのラベル背景は暗い灰色なので、色を付けると全体が暗くなってしまう
            if (!LabelSprite) LabelSprite = UtilsSprite.CreateWhiteSprite(202, 26);
            var LabelBackgroundSprite = LabelSprite;
            var LabelBackgroundToolSprite = LabelBackgroundSprite;

            foreach (var option in OptionItem.AllOptions)
            {
                if (!forceAllTabs && option.Tab != tab) continue;
                if (option.OptionBehaviour == null)
                {
                    var parentrole = option.ParentRole;
                    //タブの場合
                    if ((option as ObjectOptionitem)?.IsHedderObject is true)
                    {
                        var optionsMenu = parentrole is not CustomRoles.NotAssigned && option.CustomRole is CustomRoles.NotAssigned ?
                        crlist[parentrole] : list[option.Tab];
                        var defotabtitle = ModSettingsTab.transform.FindChild("Scroller/SliderInner/ChancesTab");
                        var tabtitle = Object.Instantiate(defotabtitle, optionsMenu.transform);
                        var chm = tabtitle.transform.FindChild("CategoryHeaderMasked").GetComponent<CategoryHeaderMasked>();
                        CategoryHeaderEditRole[] tabsubtitle = chm.transform.parent.GetComponentsInChildren<CategoryHeaderEditRole>();
                        chm.Title.DestroyTranslator();
                        chm.Title.text = $"<b>{option.GetName(false)}</b>";
                        option.OptionHedder = chm;
                        tabtitle.name = option.Name;
                        tabtitle.transform.localPosition = new Vector3(-0.7789f, -0.15f, -10);

                        if (parentrole is not CustomRoles.NotAssigned && option.CustomRole is CustomRoles.NotAssigned)
                        {
                            roleopts.Add(option);
                        }
                        continue;
                    }
                    //役職設定の場合
                    if (parentrole is not CustomRoles.NotAssigned && option.CustomRole is CustomRoles.NotAssigned)
                    {
                        var optionsMenu = crlist[parentrole];
                        var stringOption = Object.Instantiate(template, optionsMenu.transform);
                        crOptions[parentrole].Add(stringOption);
                        roleopts.Add(option);
                        stringOption.TitleText.text = $"<b>{option.GetName()}</b>";
                        stringOption.Value = stringOption.oldValue = option.CurrentValue;
                        stringOption.ValueText.text = "読み込み中..";
                        stringOption.name = option.Name;
                        stringOption.LabelBackground.sprite = option.Tooltip.Invoke() == "" ? LabelBackgroundSprite : LabelBackgroundToolSprite;
                        if (option.HideValue)
                        {
                            stringOption.PlusBtn.transform.localPosition = new Vector3(100, 100, 100);
                            stringOption.MinusBtn.transform.localPosition = new Vector3(100, 100, 100);
                        }
                        // フィルターオプション、属性設定なら
                        if (option is FilterOptionItem or AssignOptionItem)
                        {
                            stringOption.MinusBtn.OnClick = new();
                            stringOption.MinusBtn.OnClick.AddListener((System.Action)(() =>
                            {
                                if (option is FilterOptionItem filterOptionItem) filterOptionItem.SetRoleValue(parentrole);
                                if (option is AssignOptionItem assignoptionitem) assignoptionitem.SetRoleValue(new());
                            }));
                            stringOption.MinusBtn.transform.FindChild("Text_TMP").GetComponent<TMPro.TextMeshPro>().text = "<size=80%>←";
                            stringOption.PlusBtn.transform.FindChild("Text_TMP").GetComponent<TMPro.TextMeshPro>().text = "<rotate=-20>ρ";
                            stringOption.PlusBtn.OnClick = new();
                            stringOption.PlusBtn.OnClick.AddListener((System.Action)(() =>
                            {
                                CustomRoles[] notAssign = [];
                                var (imp, mad, crew, neu, addon) = (true, true, true, true, true);
                                if (option is FilterOptionItem filterOptionItem)
                                {
                                    notAssign = filterOptionItem.NotAssin?.Invoke() ?? [];
                                    (imp, mad, crew, neu, addon) = filterOptionItem.roles;
                                    ShowFilter.NowOption = option;
                                    ShowFilter.CreateFilterOptionMenu(tabtransfrom, null, notAssign, (imp, mad, crew, neu, addon));
                                    return;
                                }
                                if (option is AssignOptionItem assignoptionitem)
                                {
                                    notAssign = assignoptionitem.NotAssin?.Invoke() ?? [];
                                    (imp, mad, crew, neu, addon) = assignoptionitem.roles;

                                    ShowFilter.NowOption = option;
                                    ShowFilter.CreateFilterOptionMenu(tabtransfrom, assignoptionitem.RoleValues[AssignOptionItem.Getpresetid()], notAssign, (imp, mad, crew, neu, addon));
                                    return;
                                }
                            }));
                        }
                        if ((option as ObjectOptionitem)?.ClickActionkey is not null)
                        {
                            stringOption.MinusBtn.transform.FindChild("Text_TMP").GetComponent<TMPro.TextMeshPro>().text = "<rotate=-20>ρ";
                            stringOption.PlusBtn.transform.localPosition = new Vector3(100, 100, 100);
                            stringOption.MinusBtn.OnClick = new();
                            stringOption.MinusBtn.OnClick.AddListener((Action)(() =>
                            {
                                SetAction((option as ObjectOptionitem)?.ClickActionkey, tabtransfrom);
                            }));
                        }
                        if (option.Tooltip.Invoke() is not "")//一旦こういう実装にしているが、？マークをどこかに設置してでもいいかも?
                        {
                            stringOption.LabelBackground.gameObject.AddComponent<PassiveButton>();
                            stringOption.LabelBackground.gameObject.AddComponent<BoxCollider2D>().autoTiling = true;
                            var passive = stringOption.LabelBackground.gameObject.GetComponent<PassiveButton>();
                            passive.OnMouseOut = new();
                            passive.OnMouseOver = new();
                            passive.OnClick = new();
                            passive.OnMouseOut.AddListener((Action)(() => ToolTip.Hide()));
                            passive.OnMouseOver.AddListener((Action)(() => ToolTip.Show(passive, option.Tooltip.Invoke(), null)));
                        }

                        var transform = stringOption.ValueText.transform;
                        var pos = transform.localPosition;
                        transform.localPosition = new Vector3(pos.x + 0.7322f, pos.y, pos.z);
                        stringOption.SetClickMask(optionsMenu.ButtonClickMask);
                        option.OptionBehaviour = stringOption;
                    }
                    else
                    {
                        var optionsMenu = list[option.Tab];
                        var stringOption = Object.Instantiate(template, optionsMenu.transform);
                        scOptions[option.Tab].Add(stringOption);
                        stringOption.TitleText.text = $"<b>{option.GetName()}</b>";
                        stringOption.Value = stringOption.oldValue = option.CurrentValue;
                        stringOption.ValueText.text = "読み込み中..";
                        stringOption.name = option.Name;

                        stringOption.LabelBackground.sprite = option.Tooltip.Invoke() == "" ? LabelBackgroundSprite : LabelBackgroundToolSprite;

                        if (option.HideValue)
                        {
                            stringOption.PlusBtn.transform.localPosition = new Vector3(100, 100, 100);
                            stringOption.MinusBtn.transform.localPosition = new Vector3(100, 100, 100);
                        }
                        // フィルターオプション、属性設定なら
                        if (option is FilterOptionItem or AssignOptionItem)
                        {
                            stringOption.MinusBtn.OnClick = new();
                            stringOption.MinusBtn.OnClick.AddListener((System.Action)(() =>
                            {
                                if (option is FilterOptionItem filterOptionItem) filterOptionItem.SetRoleValue(parentrole);
                                if (option is AssignOptionItem assignoptionitem) assignoptionitem.SetRoleValue(new());
                            }));
                            stringOption.MinusBtn.transform.FindChild("Text_TMP").GetComponent<TMPro.TextMeshPro>().text = "<size=80%>←";
                            stringOption.PlusBtn.transform.FindChild("Text_TMP").GetComponent<TMPro.TextMeshPro>().text = "<rotate=-20>ρ";
                            stringOption.PlusBtn.OnClick = new();
                            stringOption.PlusBtn.OnClick.AddListener((System.Action)(() =>
                            {
                                CustomRoles[] notAssign = [];
                                var (imp, mad, crew, neu, addon) = (true, true, true, true, true);
                                if (option is FilterOptionItem filterOptionItem)
                                {
                                    notAssign = filterOptionItem.NotAssin?.Invoke() ?? [];
                                    (imp, mad, crew, neu, addon) = filterOptionItem.roles;
                                }
                                if (option is AssignOptionItem assignoptionitem)
                                {
                                    notAssign = assignoptionitem.NotAssin?.Invoke() ?? [];
                                    (imp, mad, crew, neu, addon) = assignoptionitem.roles;

                                    ShowFilter.NowOption = option;
                                    ShowFilter.CreateFilterOptionMenu(tabtransfrom, assignoptionitem.RoleValues[AssignOptionItem.Getpresetid()], notAssign, (imp, mad, crew, neu, addon));
                                    return;
                                }
                                ShowFilter.NowOption = option;
                                ShowFilter.CreateFilterOptionMenu(tabtransfrom, null, notAssign, (imp, mad, crew, neu, addon));
                            }));
                        }
                        if (option.CustomRole is not CustomRoles.NotAssigned and not CustomRoles.GM)
                        {
                            var button = Object.Instantiate(GameSettingMenu.Instance.GameSettingsButton, stringOption.transform);
                            button.inactiveSprites.GetComponent<SpriteRenderer>().sprite =
                            button.selectedSprites.GetComponent<SpriteRenderer>().sprite = null;

                            button.OnClick = new();
                            button.buttonText.DestroyTranslator();
                            button.buttonText.text = " ";
                            button.gameObject.name = $"{option.Name}OptionButton";
                            button.transform.localPosition = new Vector3(-2.46f, 0.0446f, -2);
                            button.transform.localScale = new Vector3(1.44f, 1.14f, 1f);
                            button.activeSprites.GetComponent<SpriteRenderer>().sprite = option.Tooltip.Invoke() == "" ? LabelBackgroundSprite : LabelBackgroundToolSprite;
                            button.activeSprites.GetComponent<SpriteRenderer>().color = UtilsRoleText.GetRoleColor(option.CustomRole).ShadeColor(0.2f).SetAlpha(0.35f);

                            button.OnClick.AddListener((System.Action)(() =>
                            {
                                if (NowRoleTab is not CustomRoles.NotAssigned)
                                {
                                    var atabtitle = ModSettingsTab.transform.FindChild("Scroller/SliderInner/ChancesTab/CategoryHeaderMasked").GetComponent<CategoryHeaderMasked>();
                                    CategoryHeaderEditRole[] stabsubtitle = atabtitle.transform.parent.GetComponentsInChildren<CategoryHeaderEditRole>();
                                    atabtitle.Title.DestroyTranslator();
                                    atabtitle.Title.text = GetString("TabGroup." + ModoruTabu.Item1);

                                    atabtitle.Background.color = ModColors.Gray;
                                    atabtitle.Title.color = Color.white;
                                    NowRoleTab = CustomRoles.NotAssigned;
                                    menus[ModoruTabu.Item1].SetActive(true);
                                    crmenus[option.CustomRole].SetActive(false);
                                    foreach (var sub in stabsubtitle)
                                    {
                                        Object.Destroy(sub.gameObject);
                                    }
                                    ModSettingsTab.scrollBar.velocity = Vector2.zero;
                                    ModSettingsTab.scrollBar.ScrollRelative(Vector2.zero);
                                    ModSettingsTab.scrollBar.Inner.localPosition = new Vector3(ModSettingsTab.scrollBar.Inner.localPosition.x, ModoruTabu.Item2, ModSettingsTab.scrollBar.Inner.localPosition.z);
                                    return;
                                }
                                button.selected = false;
                                // TOHW: タイルを押したときは、有効(出現率 100%)と無効(出現率 0%)を切り替えるだけにする
                                // 詳細画面は、タイルの「>」ボタンから開く(RoleTile.OpenDetailRequested)
                                var openDetail = RoleTile.OpenDetailRequested;
                                RoleTile.OpenDetailRequested = false;
                                if (!openDetail && RoleTile.IsTileOption(option) && RoleTile.CanToggle(option))
                                {
                                    if (!AmongUsClient.Instance.AmHost) return;
                                    var rule = (option as IntegerOptionItem)?.Rule;
                                    option.SetValue(option.GetBool() ? 0 : rule?.GetNearestIndex(100) ?? 10);
                                    return;
                                }
                                RoleTile.OnOpenDetail();
                                NowRoleTab = option.CustomRole;
                                ModoruTabu = (option.Tab, ModSettingsTab.scrollBar.Inner.localPosition.y);

                                menus[option.Tab].SetActive(false);
                                crmenus[option.CustomRole].SetActive(true);
                                var tabtitle = ModSettingsTab.transform.FindChild("Scroller/SliderInner/ChancesTab/CategoryHeaderMasked").GetComponent<CategoryHeaderMasked>();
                                CategoryHeaderEditRole[] tabsubtitle = tabtitle.transform.parent.GetComponentsInChildren<CategoryHeaderEditRole>();
                                tabtitle.Title.DestroyTranslator();
                                Color.RGBToHSV(UtilsRoleText.GetRoleColor(option.CustomRole, true), out var h, out var s, out var v);
                                if (v < 0.6f)
                                {
                                    v = 0.6f;
                                }
                                var rolecolor = Color.HSVToRGB(h, s, v);
                                tabtitle.Title.text = Utils.ColorString(rolecolor, GetString(option.CustomRole.ToString()));
                                tabtitle.Title.color = Color.white;
                                var type = option.CustomRole.GetCustomRoleTypes();
                                Color color = ModColors.CrewMateBlue;

                                switch (type)
                                {
                                    case CustomRoleTypes.Impostor: color = ModColors.ImpostorRed; break;
                                    case CustomRoleTypes.Madmate: color = ModColors.MadMateOrenge; break;
                                    case CustomRoleTypes.Neutral: color = ModColors.NeutralGray; break;
                                    case CustomRoleTypes.Crewmate:
                                        color = ModColors.CrewMateBlue;
                                        if (option.CustomRole.IsAddOn()) color = ModColors.AddonsColor;
                                        if (option.CustomRole.IsGhostRole()) color = ModColors.GhostRoleColor;
                                        if (option.CustomRole.IsLovers()) color = UtilsRoleText.GetRoleColor(option.CustomRole);
                                        break;
                                }

                                tabtitle.Background.color = color.ShadeColor(0.7f);

                                ModSettingsTab.scrollBar.velocity = Vector2.zero;
                                ModSettingsTab.scrollBar.Inner.localPosition = new Vector3(ModSettingsTab.scrollBar.Inner.localPosition.x, 0, ModSettingsTab.scrollBar.Inner.localPosition.z);
                                ModSettingsTab.scrollBar.ScrollRelative(Vector2.zero);
                                foreach (var sub in tabsubtitle)
                                {
                                    Object.Destroy(sub.gameObject);
                                }
                            }));

                            rolebutton.Add(option.CustomRole, button);

                            {
                                var infobutton = Object.Instantiate(stringOption.MinusBtn, stringOption.transform);
                                {
                                    infobutton.gameObject.name = $"{option.Name}-InfoButton";
                                    infobutton.transform.FindChild("Text_TMP").GetComponent<TMPro.TextMeshPro>().text = "?";

                                    infobutton.OnClick = new();
                                    infobutton.OnClick.AddListener((System.Action)(() =>
                                    {
                                        var oldinfo = Nowinfo;
                                        Nowinfo = option.CustomRole;
                                        if (HudManager.Instance.TaskPanel.open is false || Nowinfo == oldinfo)
                                            HudManager.Instance.TaskPanel.ToggleOpen();
                                    }));
                                    infobutton.gameObject.transform.SetLocalX(-0.1f);
                                    infobutton.gameObject.transform.SetLocalZ(-50);

                                    roleInfobutton.Add(option.CustomRole, infobutton);
                                }
                            }
                            {
                                var Showoptionbutton = Object.Instantiate(stringOption.MinusBtn, stringOption.transform);
                                {
                                    Showoptionbutton.gameObject.name = $"{option.Name}-SetOption";
                                    // TOHW: 画像の代わりに「>」で設定を開くボタンだと分かるようにする
                                    Showoptionbutton.transform.FindChild("Text_TMP").GetComponent<TMPro.TextMeshPro>().text = ">";

                                    Showoptionbutton.OnClick = new();
                                    Showoptionbutton.OnClick.AddListener((System.Action)(() =>
                                    {
                                        // TOHW: 一覧(タイル)でこのボタンを押したときは、切り替えではなく詳細画面を開く
                                        if (NowRoleTab is CustomRoles.NotAssigned) RoleTile.OpenDetailRequested = true;
                                        button.OnClick.Invoke();
                                    }));
                                    Showoptionbutton.gameObject.transform.SetLocalX(-0.6f);
                                    Showoptionbutton.gameObject.transform.SetLocalZ(-50);
                                }
                            }
                        }
                        if ((option as ObjectOptionitem)?.ClickActionkey is not null)
                        {
                            stringOption.MinusBtn.transform.FindChild("Text_TMP").GetComponent<TMPro.TextMeshPro>().text = "<rotate=-20>ρ";
                            stringOption.PlusBtn.transform.localPosition = new Vector3(100, 100, 100);
                            stringOption.MinusBtn.OnClick = new();
                            stringOption.MinusBtn.OnClick.AddListener((Action)(() =>
                            {
                                SetAction((option as ObjectOptionitem)?.ClickActionkey, tabtransfrom);
                            }));
                        }
                        if (option.Tooltip.Invoke() is not "")
                        {
                            stringOption.LabelBackground.gameObject.AddComponent<PassiveButton>();
                            stringOption.LabelBackground.gameObject.AddComponent<BoxCollider2D>().autoTiling = true;
                            var passive = stringOption.LabelBackground.gameObject.GetComponent<PassiveButton>();
                            passive.OnMouseOut = new();
                            passive.OnMouseOver = new();
                            passive.OnClick = new();
                            passive.OnMouseOut.AddListener((Action)(() => ToolTip.Hide()));
                            passive.OnMouseOver.AddListener((Action)(() => ToolTip.Show(passive, option.Tooltip.Invoke(), null)));
                        }

                        var transform = stringOption.ValueText.transform;
                        var pos = transform.localPosition;
                        transform.localPosition = new Vector3((pos.x + 0.7322f), pos.y, pos.z);
                        stringOption.SetClickMask(optionsMenu.ButtonClickMask);
                        option.OptionBehaviour = stringOption;
                    }
                }
                option.OptionBehaviour.gameObject.active = true;
            }

            tabGenerated.Add(tab);
            Object.Destroy(template.gameObject);
        }

        public static StringOption GetTeamplate()
        {
            var template = Object.Instantiate(BaseOption);
            Vector3 pos = new();
            Vector3 scale = new();

            template.stringOptionName = AmongUs.GameOptions.Int32OptionNames.TaskBarMode;
            //Background
            var label = template.LabelBackground.transform;
            {
                label.localScale = new Vector3(1.3f, 1.14f, 1f);
                label.SetLocalX(-2.2695f);
            }
            //プラスボタン
            var plusButton = template.PlusBtn.transform;
            {
                pos = plusButton.localPosition;
                scale = plusButton.localScale;
                plusButton.localScale = new Vector3(scale.x, scale.y);
                plusButton.localPosition = new Vector3((pos.x + 1.1434f), pos.y, pos.z);
            }
            //マイナスボタン
            var minusButton = template.MinusBtn.transform;
            {
                pos = minusButton.localPosition;
                scale = minusButton.localScale;
                minusButton.localPosition = new Vector3((pos.x + 0.3463f), (pos.y), pos.z);
                minusButton.localScale = new Vector3(scale.x, scale.y);
            }
            //値を表示するテキスト
            var valueTMP = template.ValueText.transform;
            {
                pos = valueTMP.localPosition;
                valueTMP.localPosition = new Vector3((pos.x + 2.5f), pos.y, pos.z);
                scale = valueTMP.localScale;
                valueTMP.localScale = new Vector3(scale.x, scale.y, scale.z);
            }
            //上のテキストを囲む箱(ﾀﾌﾞﾝ)
            var valueBox = template.transform.FindChild("ValueBox");
            {
                pos = valueBox.localPosition;
                valueBox.localPosition = new Vector3((pos.x + 0.7322f), pos.y, pos.z);
                scale = valueBox.localScale;
                valueBox.localScale = new Vector3((scale.x + 0.2f), scale.y, scale.z);
            }
            //タイトル(設定名)
            var titleText = template.TitleText;
            {
                var transform = titleText.transform;
                pos = transform.localPosition;
                transform.localPosition = new Vector3((pos.x + -1.096f), pos.y, pos.z);
                scale = transform.localScale;
                transform.localScale = new Vector3(scale.x, scale.y, scale.z);
                titleText.rectTransform.sizeDelta = new Vector2(6.5f, 0.37f);
                titleText.alignment = TMPro.TextAlignmentOptions.MidlineLeft;
                titleText.SetOutlineColor(Color.black);
                titleText.SetOutlineThickness(0.125f);
            }
            template.OnValueChanged = new System.Action<OptionBehaviour>((o) => { });
            return template;
        }
        static void SetAction(string actionkey, Transform parent)
        {
            switch (actionkey)
            {
                case "ShowSleld": ShowRandomSpawnOption.CreateSpawanOptionMenu(parent, MapNames.Skeld); break;
                case "ShowMira": ShowRandomSpawnOption.CreateSpawanOptionMenu(parent, MapNames.MiraHQ); break;
                case "ShowPolus": ShowRandomSpawnOption.CreateSpawanOptionMenu(parent, MapNames.Polus); break;
                case "ShowAirship": ShowRandomSpawnOption.CreateSpawanOptionMenu(parent, MapNames.Airship); break;
                case "ShowFungle": ShowRandomSpawnOption.CreateSpawanOptionMenu(parent, MapNames.Fungle); break;
            }
        }
    }

    [HarmonyPatch(typeof(StringOption), nameof(StringOption.FixedUpdate))]
    class PrisetNamechengePatch
    {
        public static void Postfix(StringOption __instance)
        {
            if (ModSettingsTab == null) return;

            var option = PresetOptionItem.Preset;
            if (option == null) return;
            if (option.OptionBehaviour != __instance) return;

            __instance.ValueText.text = option.GetString();
        }
    }
    [HarmonyPatch(typeof(GameSettingMenu), nameof(GameSettingMenu.Start))]
    class Prisetkesu
    {
        public static void Postfix(GameSettingMenu __instance)
        {
            __instance.ChangeTab(1, false);
            GameSettingMenuChangeTabPatch.ClickCount = 0;
        }
    }

    [HarmonyPatch(typeof(RolesSettingsMenu), nameof(RolesSettingsMenu.Update))]
    class ModSettingsMenuUpdatePatch
    {
        public static bool Prefix(RolesSettingsMenu __instance)
        {
            if (__instance != ModSettingsTab) return true;

            if (!(ControllerManager.Instance.CurrentUiState.MenuName == __instance.name))
                return false;
            Rewired.Player player = Rewired.ReInput.players.GetPlayer(0);
            bool flag = false;
            if (__instance.selectedRoleTab > 0 && player.GetButtonDown(35))
            {
                --__instance.selectedRoleTab;
                flag = true;
            }
            if (__instance.selectedRoleTab < __instance.roleTabs.Count - 1 && player.GetButtonDown(34))
            {
                ++__instance.selectedRoleTab;
                flag = true;
            }
            if (flag)
            {
                __instance.roleTabs[__instance.selectedRoleTab].OnClick.Invoke();
            }
            __instance.glyphL.color = __instance.selectedRoleTab <= 0 ? __instance.glyphUnavailableColor : Color.white;
            if (__instance.selectedRoleTab < __instance.roleTabs.Count - 1)
                __instance.glyphR.color = Color.white;
            else
                __instance.glyphR.color = __instance.glyphUnavailableColor;
            return false;
        }
    }
}