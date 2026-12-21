using System.Linq;
using HarmonyLib;
using TownOfHost.Roles.Core;
using UnityEngine;
using static TownOfHost.GameSettingMenuStartPatch;

namespace TownOfHost
{
    [HarmonyPatch(typeof(GameOptionsMenu), nameof(GameOptionsMenu.Update))]
    public class GameOptionsMenuUpdatePatch
    {
        private static float _timer = 1f;

        /// <summary>TOHW: ボタンの文字を、見えているボタンの絵の真ん中(縦横とも)に置く</summary>
        static void CenterButtonText(PassiveButton button)
        {
            if (!button.gameObject.activeInHierarchy) return;
            SpriteRenderer sprite = null;
            foreach (var renderer in button.GetComponentsInChildren<SpriteRenderer>())
            {
                if (renderer.enabled) { sprite = renderer; break; }
            }
            if (!sprite) return;
            var text = button.buttonText;
            text.alignment = TMPro.TextAlignmentOptions.Center;
            var textCenter = text.rectTransform.TransformPoint(text.rectTransform.rect.center);
            var spriteCenter = sprite.bounds.center;
            var pos = text.transform.position;
            text.transform.position = new Vector3(pos.x + spriteCenter.x - textCenter.x, pos.y + spriteCenter.y - textCenter.y, pos.z);
        }
        public static void Postfix(GameOptionsMenu __instance)
        {
            _timer += Time.deltaTime;
            if (_timer < 0.1f) return;
            _timer = 0f;

            try
            {
                if (activeonly)
                {
                    // TOHW: 左上の歯車ボタンを消したので、空いた分だけ左に寄せている
                    activeonly.transform.localPosition = new Vector3(-2.05f - 2.15f, 3.3f);
                    activeonly.transform.localScale = new Vector3(0.6f, 0.6f, 0f);
                    activeonly.gameObject.SetActive(ModSettingsButton?.selected ?? false);
                }
                if (webhookButton)
                {
                    // TOHW: 「有効なMap設定/役職のみ表示する」の右隣に置く。送れるのはホストだけ
                    webhookButton.transform.localPosition = new Vector3(-2.05f - 2.15f + 2.15f, 3.3f);
                    webhookButton.transform.localScale = new Vector3(0.6f, 0.6f, 0f);
                    webhookButton.gameObject.SetActive((ModSettingsButton?.selected ?? false) && AmongUsClient.Instance.AmHost);
                    CenterButtonText(webhookButton);
                }
                if (discordButton)
                {
                    // TOHW: 配役設定の送信ボタンの右隣に置く。開けるのはホストだけ
                    discordButton.transform.localPosition = new Vector3(-2.05f - 2.15f + 2.15f * 2, 3.3f);
                    discordButton.transform.localScale = new Vector3(0.6f, 0.6f, 0f);
                    discordButton.gameObject.SetActive((ModSettingsButton?.selected ?? false) && AmongUsClient.Instance.AmHost);
                    CenterButtonText(discordButton);
                }

                var isOnline = AmongUsClient.Instance.NetworkMode == NetworkModes.OnlineGame;
                var localString = DestroyableSingleton<TranslationController>.Instance.GetString(StringNames.LocalButton);

                if (InfoTimer) InfoTimer.text = isOnline ? GameStartManagerPatch.GetTimerString() : localString;
                if (InfoCount) InfoCount.text = GameStartManager._instance.PlayerCounter.text;
            }
            catch { }

            if (__instance?.transform?.name == "GAME SETTINGS TAB") return;

            if (ShowFilter.IsShowFilter)
            {
                ShowFilter.FixUpdate();
            }

            if (NowRoleTab is not CustomRoles.NotAssigned)
            {
                // TOHW: 詳細画面で出現率を 0% にしたら、役職を無効にしたとみなして一覧に戻る
                // (無効のまま「>」から開いたときは戻さず、一度有効にしてから 0% にしたときだけ戻す)
                if (Options.CustomRoleSpawnChances.TryGetValue(NowRoleTab, out var nowRoleOption)
                    && RoleTile.IsTileOption(nowRoleOption) && RoleTile.CanToggle(nowRoleOption)
                    && RoleTile.CheckTurnedOff(nowRoleOption.GetBool())
                    && rolebutton.TryGetValue(NowRoleTab, out var backButton))
                {
                    // NowRoleTab が決まっているときにこのボタンを押すと、一覧に戻る
                    backButton.OnClick.Invoke();
                    return;
                }
                float numItems = __instance.Children.Count;
                var offset = 2.7f;
                var y = 0.713f;
                foreach (var option in OptionItem.AllOptions)
                {
                    if (option.CustomRole != NowRoleTab && option.ParentRole != NowRoleTab) continue;
                    if (option?.OptionBehaviour == null || option.OptionBehaviour.gameObject == null)
                    {
                        if (option?.OptionHedder is not null)
                        {
                            SetHedder(option);
                        }
                        continue;
                    }
                    // TOHW: 一覧でタイルにしていた出現率の行を、行の見た目に戻す
                    RoleTile.ToRow(option);
                    var p = option;
                    var parentrole = option.ParentRole;
                    while (p.Parent != null)
                    {
                        p = p.Parent;
                    }
                    if (option.ParentRole == NowRoleTab)
                    {
                        if (!crOptions[NowRoleTab].Contains(p.OptionBehaviour))
                        {
                            p.OptionBehaviour.transform.parent = crlist[option.ParentRole].transform;
                            crOptions[NowRoleTab].Add(p.OptionBehaviour);
                            scOptions[p.Tab].Remove(p.OptionBehaviour);
                        }
                    }
                    if (!crOptions[NowRoleTab].Contains(option.OptionBehaviour) && option.Name == "Maximum")
                    {
                        option.OptionBehaviour.transform.parent = crlist[parentrole].transform;
                        crOptions[NowRoleTab].Add(option.OptionBehaviour);
                        scOptions[option.Tab].Remove(option.OptionBehaviour);
                    }

                    var enabled = true;
                    var parent = option.Parent;
                    var opt = option.OptionBehaviour.LabelBackground;
                    var isroleoption = option.CustomRole is not CustomRoles.NotAssigned;
                    if (roleInfobutton.TryGetValue(option.CustomRole, out var infobutton))
                    {
                        if (!infobutton.isActiveAndEnabled)
                        {
                            infobutton.gameObject.SetActive(true);
                        }
                    }
                    enabled = AmongUsClient.Instance.AmHost && !option.IsHiddenOn(Options.CurrentGameMode);
                    Color color = new Color32(200, 200, 200, 255);
                    Vector2 size = new(5.0f, 0.68f);

                    if (option.Tab is TabGroup.MainSettings or TabGroup.Combinations && (option.NameColor != Color.white || option.NameColorCode != "#ffffff"))
                    {
                        color = option.NameColor == Color.white ? StringHelper.CodeColor(option.NameColorCode) : option.NameColor;

                        color = color.ShadeColor(-6);
                    }
                    if (isroleoption)
                    {
                        color = option.NameColor.ShadeColor(-5);
                    }

                    Transform titleText = option.OptionBehaviour.transform.Find("Title Text");
                    RectTransform titleTextRect = titleText.GetComponent<RectTransform>();

                    var i = 0;
                    while (parent != null && enabled)
                    {
                        i++;
                        enabled = parent.CustomRole is not CustomRoles.NotAssigned || parent.GetBool() || (parent.CustomRole.IsAddOn() && option.Name is not "%roleTypes%Maximum" and not "Maximum" and not "FixedRole");
                        parent = parent.Parent;
                    }
                    if (i > 0 && option.Name != "Maximum")
                    {
                        i--;
                        if (option.NameColor == Color.white || option.NameColorCode == "#ffffff")
                        {
                            color = UtilsRoleText.GetRoleColor(NowRoleTab, true).ShadeColor(2f).ShadeColor(-0.25f);
                        }
                    }
                    switch (i)
                    {
                        case 0:
                            break;
                        case 1:
                            color = new Color32(40, 50, 80, 255);
                            size = new(4.6f, 0.68f);
                            titleText.transform.localPosition = new Vector3(-1.8566f, 0f);
                            titleTextRect.sizeDelta = new Vector2(6.4f, 0.6f);
                            break;
                        case 2:
                            color = new Color32(20, 60, 40, 255);
                            size = new(4.4f, 0.68f);
                            titleText.transform.localPosition = new Vector3(-1.7566f, 0f);
                            titleTextRect.sizeDelta = new Vector2(6.35f, 0.6f);
                            break;
                        case 3:
                            color = new Color32(60, 20, 40, 255);
                            size = new(4.2f, 0.68f);
                            titleText.transform.localPosition = new Vector3(-1.6566f, 0f);
                            titleTextRect.sizeDelta = new Vector2(6.3f, 0.6f);
                            break;
                        case 4:
                            color = new Color32(60, 40, 10, 255);
                            size = new(4.0f, 0.68f);
                            titleText.transform.localPosition = new Vector3(-1.6566f, 0f);
                            titleTextRect.sizeDelta = new Vector2(6.25f, 0.6f);
                            break;
                    }

                    option.OptionBehaviour.gameObject.SetActive(enabled);
                    if (enabled)
                    {
                        opt.color = color;
                        opt.size = size;

                        offset -= option.IsHeader ? 0.68f : 0.45f;
                        option.OptionBehaviour.transform.localPosition = new Vector3(
                            option.OptionBehaviour.transform.localPosition.x,//0.952f,
                            offset - 1.5f,//y,
                            option.OptionBehaviour.transform.localPosition.z);//-120f);
                        y -= option.IsHeader ? 0.68f : 0.45f;

                        if (option.IsHeader)
                        {
                            numItems += 0.5f;
                        }
                    }
                    if (option.Name == "Maximum")
                    {
                        numItems += 0.5f;
                        offset -= 0.23f;
                        y -= 0.23f;
                        var optionrp = OptionItem.AllOptions.FirstOrDefault(op => op.Name == "RoleOption");
                        if (optionrp?.OptionHedder is not null)
                        {
                            optionrp.OptionHedder.transform.parent = option.OptionBehaviour.transform.parent;
                            SetHedder(optionrp);
                        }
                    }
                    else
                    {
                        numItems--;
                    }
                }
                void SetHedder(OptionItem option)
                {
                    var hi = 0;
                    var henabled = AmongUsClient.Instance.AmHost && !option.IsHiddenOn(Options.CurrentGameMode);
                    var heparent = option.Parent;
                    while (heparent != null && henabled)
                    {
                        hi++;
                        henabled = option.Name == "RoleOption" || heparent.CustomRole is not CustomRoles.NotAssigned || heparent.GetBool() || (heparent.CustomRole.IsAddOn() && option.Name is not "%roleTypes%Maximum" and not "Maximum" and not "FixedRole");
                        heparent = heparent.Parent;
                    }
                    if (option.Name == "RoleOption")
                    {
                        var chm = option.OptionHedder.GetComponent<CategoryHeaderMasked>();
                        chm.Background.color = UtilsRoleText.GetRoleColor(NowRoleTab);
                        chm.Title.text = NowRoleTab.IsBuffAddon() || NowRoleTab.IsDebuffAddon() || NowRoleTab.IsLovers() ||
                        NowRoleTab is CustomRoles.Amanojaku ? "<b>Assign Setting</b>" : "<b>Role Setting</b>";
                        if (NowRoleTab.IsCombinationRole()) chm.Title.text = $"<b>{NowRoleTab} Setting</b>";
                        if (henabled) offset -= -0.23f;
                    }
                    else
                    {
                        var chm = option.OptionHedder.GetComponent<CategoryHeaderMasked>();
                        chm.Background.color = UtilsRoleText.GetRoleColor(NowRoleTab);
                    }
                    option.OptionHedder.gameObject.SetActive(henabled);
                    if (henabled)
                    {
                        offset -= option.IsHeader ? 0.68f : 0.45f;
                        option.OptionHedder.transform.localPosition = new Vector3(
                            option.OptionHedder.transform.localPosition.x,//0.952f,
                            offset - 1.5f,//y,
                            option.OptionHedder.transform.localPosition.z);//-120f);
                        y -= option.IsHeader ? 0.68f : 0.45f;
                        offset -= 0.23f;

                        if (option.IsHeader)
                        {
                            numItems += 0.5f;
                        }
                    }
                    else
                    {
                        numItems--;
                    }
                }
                __instance.GetComponentInParent<Scroller>().ContentYBounds.max = -offset + 0.75f;
                return;
            }

            #region  Tab
            foreach (var tab in EnumHelper.GetAllValues<TabGroup>())
            {
                if (__instance.gameObject.name != tab + "-Stg") continue;

                float numItems = __instance.Children.Count;
                var offset = 2.7f;
                var y = 0.713f;
                // TOHW: 今のタイルの行で、次に置く列(-1 はタイルの行がない、-2 は見出しの直後)
                var tileCol = -1;

                foreach (var option in OptionItem.AllOptions)
                {
                    if ((TabGroup)tab != option.Tab) continue;
                    var isroleoption = option.CustomRole is not CustomRoles.NotAssigned;
                    if (option?.OptionBehaviour == null || option.OptionBehaviour.gameObject == null)
                    {
                        if (!isroleoption && option.ParentRole is not CustomRoles.NotAssigned && option.Name is not "Maximum")
                        {
                            option.OptionBehaviour?.gameObject?.SetActive(false);
                            continue;
                        }
                        if (option?.OptionHedder is not null)
                        {
                            var hi = 0;
                            var henabled = AmongUsClient.Instance.AmHost && !option.IsHiddenOn(Options.CurrentGameMode);
                            var heparent = option.Parent;
                            while (option.Parent != null && henabled)
                            {
                                hi++;
                                // TOHW: 親が隠れている(別のマップの項目など)ときは、子も隠す
                                henabled = heparent.GetBool() && !heparent.IsHiddenOn(Options.CurrentGameMode);
                                heparent = heparent.Parent;
                            }
                            option.OptionHedder.gameObject.SetActive(henabled);
                            if (henabled)
                            {
                                tileCol = -2;
                                offset -= option.IsHeader ? 0.68f : 0.45f;
                                option.OptionHedder.transform.localPosition = new Vector3(
                                    option.OptionHedder.transform.localPosition.x,//0.952f,
                                    offset - 1.5f,//y,
                                    option.OptionHedder.transform.localPosition.z);//-120f);
                                y -= option.IsHeader ? 0.68f : 0.45f;

                                if (option.IsHeader)
                                {
                                    numItems += 0.5f;
                                }
                            }
                            else
                            {
                                numItems--;
                            }
                        }
                        continue;
                    }
                    var enabled = true;
                    var parent = option.Parent;

                    enabled = AmongUsClient.Instance.AmHost && !option.IsHiddenOn(Options.CurrentGameMode);


                    if (option.CustomRole is not CustomRoles.NotAssigned)
                    {
                        var p = option;
                        while (p.Parent != null)
                        {
                            p = p.Parent;
                        }
                        if (!scOptions[option.Tab].Contains(p.OptionBehaviour))
                        {
                            p.OptionBehaviour.transform.parent = list[option.Tab].transform;
                            scOptions[option.Tab].Add(p.OptionBehaviour);
                            crOptions[option.CustomRole].Remove(p.OptionBehaviour);
                        }
                    }
                    else
                    {
                        if (!scOptions[option.Tab].Contains(option.OptionBehaviour) && option.Name == "Maximum")
                        {
                            option.OptionBehaviour.transform.parent = list[option.Tab].transform;
                            scOptions[option.Tab].Add(option.OptionBehaviour);
                            crOptions[option.ParentRole].Remove(option.OptionBehaviour);
                        }
                    }
                    // TOHW: 役職タブでは配役数も一覧に出さず、詳細画面で設定する
                    if (!isroleoption && option.ParentRole is not CustomRoles.NotAssigned && (option.Name is not "Maximum" || RoleTile.IsTileTab(option.Tab)))
                    {
                        option.OptionBehaviour?.gameObject?.SetActive(false);
                        continue;
                    }

                    //起動時以外で表示/非表示を切り替える際に使う
                    if (enabled)
                    {
                        if (ActiveOnlyMode)
                        {
                            if (isroleoption)
                            {
                                enabled = option.GetBool();
                            }
                            if (OptionShower.Checkenabled(option) is false or null)
                            {
                                var v = OptionShower.Checkenabled(option);
                                enabled = v is not null && option.GetBool();
                            }
                            if (option.Parent is not null)
                                if (OptionShower.Checkenabled(option.Parent) is false or null)
                                {
                                    var v = OptionShower.Checkenabled(option.Parent);
                                    enabled = v is not null && option.Parent.GetBool();
                                }
                        }
                    }
                    var opt = option.OptionBehaviour.LabelBackground;
                    if (isroleoption && rolebutton.TryGetValue(option.CustomRole, out var button))
                    {
                        button.gameObject.SetActive(!(2f < (opt.transform.position.y - roletaby) ||
                        (opt.transform.position.y - roletaby) <= -2));

                        // TOHW: タイルでは「?」を出さない(詳細画面で出す)
                        if (!RoleTile.IsTileOption(option) && roleInfobutton.TryGetValue(option.CustomRole, out var infobutton))
                        {
                            if (!infobutton.isActiveAndEnabled) infobutton.gameObject.SetActive(true);
                        }
                    }

                    Color color = new Color32(200, 200, 200, 255);
                    Vector2 size = new(5.0f, 0.68f);

                    if (option.Tab is TabGroup.MainSettings or TabGroup.Combinations && (option.NameColor != Color.white || option.NameColorCode != "#ffffff"))
                    {
                        color = option.NameColor == Color.white ? StringHelper.CodeColor(option.NameColorCode) : option.NameColor;

                        color = color.ShadeColor(-6);
                    }
                    if (isroleoption)
                    {
                        color = option.NameColor.ShadeColor(-5);
                    }

                    Transform titleText = option.OptionBehaviour.transform.Find("Title Text");
                    RectTransform titleTextRect = titleText.GetComponent<RectTransform>();

                    var i = 0;
                    while (parent != null && enabled)
                    {
                        i++;
                        // TOHW: 親が隠れている(マップを変えて、前のマップの項目になったときなど)ときは、子も隠す
                        enabled = parent.GetBool() && !parent.IsHiddenOn(Options.CurrentGameMode);
                        parent = parent.Parent;
                    }

                    switch (i)
                    {
                        case 0:
                            break;
                        case 1:
                            color = new Color32(40, 50, 80, 255);
                            size = new(4.6f, 0.68f);
                            titleText.transform.localPosition = new Vector3(-1.8566f, 0f);
                            titleTextRect.sizeDelta = new Vector2(6.4f, 0.6f);
                            break;
                        case 2:
                            color = new Color32(20, 60, 40, 255);
                            size = new(4.4f, 0.68f);
                            titleText.transform.localPosition = new Vector3(-1.7566f, 0f);
                            titleTextRect.sizeDelta = new Vector2(6.35f, 0.6f);
                            break;
                        case 3:
                            color = new Color32(60, 20, 40, 255);
                            size = new(4.2f, 0.68f);
                            titleText.transform.localPosition = new Vector3(-1.6566f, 0f);
                            titleTextRect.sizeDelta = new Vector2(6.3f, 0.6f);
                            break;
                        case 4:
                            color = new Color32(60, 40, 10, 255);
                            size = new(4.0f, 0.68f);
                            titleText.transform.localPosition = new Vector3(-1.6566f, 0f);
                            titleTextRect.sizeDelta = new Vector2(6.25f, 0.6f);
                            break;
                    }

                    option.OptionBehaviour.gameObject.SetActive(enabled);
                    if (enabled && RoleTile.IsTileOption(option))
                    {
                        // TOHW: 役職はタイルにして、Columns 個ずつ横に並べる
                        if (tileCol < 0 || tileCol >= RoleTile.Columns)
                        {
                            // 見出しの直後は、見出しの帯に重ならないよう元の役職の行と同じだけ下げる
                            offset -= tileCol == -2 ? RoleTile.RowHeightAfterHeader : RoleTile.RowHeight;
                            tileCol = 0;
                        }
                        var tilePos = option.OptionBehaviour.transform.localPosition;
                        option.OptionBehaviour.transform.localPosition = new Vector3(tilePos.x, offset - 1.5f, tilePos.z);
                        RoleTile.ToTile(option, tileCol);
                        tileCol++;
                    }
                    else if (enabled)
                    {
                        tileCol = -1;
                        opt.color = color;
                        opt.size = size;
                        offset -= option.IsHeader ? 0.68f : 0.45f;
                        option.OptionBehaviour.transform.localPosition = new Vector3(
                            option.OptionBehaviour.transform.localPosition.x,//0.952f,
                            offset - 1.5f,//y,
                            option.OptionBehaviour.transform.localPosition.z);//-120f);
                        y -= option.IsHeader ? 0.68f : 0.45f;

                        if (option.IsHeader)
                        {
                            numItems += 0.5f;
                        }
                    }
                    else
                    {
                        numItems--;
                    }
                }
                __instance.GetComponentInParent<Scroller>().ContentYBounds.max = -offset + 0.75f;
            }
            #endregion
        }
    }
    [HarmonyPatch(typeof(GameOptionButton), nameof(GameOptionButton.SetInteractable))]
    class GameOptionButtonSetInteractablePatch
    {
        public static bool Prefix(GameOptionButton __instance)
        {
            __instance.isInteractable = true;
            return false;
        }
    }
    [HarmonyPatch(typeof(GameSettingMenu), nameof(GameSettingMenu.Update))]
    class GameSettingMenuUpdataPatch
    {
        public static void Postfix(GameSettingMenu __instance)
        {
            if (ModSettingsButton?.selected ?? false) __instance.MenuDescriptionText.text = GameSettingMenuChangeTabPatch.meg;
            var settingsButton = __instance.GameSettingsTab?.gameObject;
            var allButton = ModSettingsTab?.AllButton?.gameObject;
            if (settingsButton?.active == true && (ModSettingsButton?.selected ?? false) && __instance?.GameSettingsTab is not null)
            {
                __instance.GameSettingsTab?.gameObject?.SetActive(false);
            }
            if (allButton?.active == true)
                allButton?.SetActive(false);
        }
    }
}