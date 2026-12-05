using System;
using System.Linq;
using HarmonyLib;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using UnityEngine;
using static TownOfHost.Translator;

namespace TownOfHost;

[HarmonyPatch(typeof(GamePresetsTab))]
class PresetMenu
{
    [HarmonyPatch(nameof(GamePresetsTab.Start)), HarmonyPostfix]
    public static void StartPostfixPatch(GamePresetsTab __instance)
    {
        var AlternateRules = __instance.SecondPresetButton;
        AlternateRules.transform.localScale = new(0.6f, 0.6f);
        AlternateRules.transform.localPosition = new(-0.638f, 0.8f);//StandardRules
        var StandardRules = __instance.StandardPresetButton;
        StandardRules.transform.localScale = new(0.6f, 0.6f);
        StandardRules.transform.localPosition = new(-2.38f, 0.8f, 0);

        var RoleReset = CreatePresetButton(GetString("RoleReset"), new Color32(255, 100, 255, byte.MaxValue), 0, () =>
        {
            ResetRoles();
            OptionItem.SyncAllOptions();
            OptionSaver.Save();
        });

        // わかば村6人レギュ: MAP POLUS / インポスター イビルハッカー
        var Wakaba6 = CreatePresetButton("わかば村6人レギュ\n<size=60%>イビルハッカー</size>", new Color32(143, 209, 79, byte.MaxValue), 1, () =>
        {
            ApplyWakabaRegulation(1, [MapNames.Polus], CustomRoles.EvilHacker);
        });

        // わかば村7人レギュ: MAP POLUS / インポスター イビルハッカー / クルー マッドスニッチ・メイヤー
        var Wakaba7 = CreatePresetButton("わかば村7人レギュ\n<size=60%>イビルハッカー・マッドスニッチ・メイヤー</size>", new Color32(110, 170, 60, byte.MaxValue), 2, () =>
        {
            ApplyWakabaRegulation(1, [MapNames.Polus], CustomRoles.EvilHacker, CustomRoles.MadSnitch, CustomRoles.Mayor);
        });

        // わかば村8人レギュ: MAP POLUS・AIRSHIP ランダム / インポスター2人 / 役職なし
        var Wakaba8 = CreatePresetButton("わかば村8人レギュ\n<size=60%>インポスター2人・POLUS/AIRSHIP</size>", new Color32(80, 135, 45, byte.MaxValue), 3, () =>
        {
            ApplyWakabaRegulation(2, [MapNames.Polus, MapNames.Airship]);
        });
    }

    /// <summary>全役職の出現率を0にし、スロット指定も空にする</summary>
    private static void ResetRoles()
    {
        foreach (var roleopt in Options.CustomRoleSpawnChances)
        {
            if (roleopt.Value.GetValue() is not 0)
                roleopt.Value.SetValue(0, false, false);
        }
        foreach (var slotopt in OptionItem.AllOptions.Where(opt => opt.Name.Contains("SlotRole")))
        {
            if (slotopt is AssignOptionItem assignOption)
            {
                assignOption.SetRoleValue([]);
            }
        }
    }

    /// <summary>
    /// わかば村のレギュレーションを適用する(指定役職は100%・1人)。
    /// マップが1つならそのマップに固定し、2つ以上ならその中からのランダムマップにする。
    /// </summary>
    private static void ApplyWakabaRegulation(int impostors, MapNames[] maps, params CustomRoles[] roles)
    {
        ResetRoles();
        foreach (var role in roles)
        {
            if (Options.CustomRoleSpawnChances.TryGetValue(role, out var chance)) chance.SetValue(10, false, false);
            // 人数オプションは値ではなくインデックスで持っているので、「1人」に当たるインデックスを入れる
            if (Options.CustomRoleCounts.TryGetValue(role, out var count))
                count.SetValue(count is IntegerOptionItem intOpt ? intOpt.Rule.GetNearestIndex(1) : 0, false, false);
        }

        Main.NormalOptions.NumImpostors = impostors;

        // マップが1つなら固定(ランダムマップは切る)、2つ以上ならその中からランダム
        var useRandomMap = maps.Length > 1;
        Options.RandomMapsMode.SetValue(useRandomMap ? 1 : 0, false, false);
        if (useRandomMap)
        {
            Options.AddedTheSkeld.SetValue(maps.Contains(MapNames.Skeld) ? 1 : 0, false, false);
            Options.AddedMiraHQ.SetValue(maps.Contains(MapNames.MiraHQ) ? 1 : 0, false, false);
            Options.AddedPolus.SetValue(maps.Contains(MapNames.Polus) ? 1 : 0, false, false);
            Options.AddedTheAirShip.SetValue(maps.Contains(MapNames.Airship) ? 1 : 0, false, false);
            Options.AddedTheFungle.SetValue(maps.Contains(MapNames.Fungle) ? 1 : 0, false, false);
        }
        Main.NormalOptions.MapId = (byte)maps[0];
        GameManager.Instance?.LogicOptions?.SyncOptions();

        // POLUS・AIRSHIPはランダムスポーンをONにする
        if (maps.Any(map => map is MapNames.Polus or MapNames.Airship))
        {
            if (Options.EnableRandomSpawn.CurrentValue is 0) Options.EnableRandomSpawn.SetValue(1, false, false);
            if (maps.Contains(MapNames.Polus) && Options.RandomSpawnPolus.CurrentValue is 0) Options.RandomSpawnPolus.SetValue(1, false, false);
            if (maps.Contains(MapNames.Airship) && Options.RandomSpawnAirship.CurrentValue is 0) Options.RandomSpawnAirship.SetValue(1, false, false);
        }

        OptionItem.SyncAllOptions();
        OptionSaver.Save();
    }

    private static PassiveButton CreatePresetButton(string text, Color32 color, int yNum, Action onClick)
    {
        var setPresetButton = GameObject.Instantiate(GameSettingMenu.Instance.GamePresetsButton, GameSettingMenu.Instance.PresetsTab.AlternateRulesText.transform.parent);
        if (setPresetButton)
        {
            setPresetButton.buttonText.text = text;
            setPresetButton.buttonText.DestroyTranslator();
            setPresetButton.inactiveSprites.GetComponent<SpriteRenderer>().color =
            setPresetButton.activeSprites.GetComponent<SpriteRenderer>().color =
            setPresetButton.selectedSprites.GetComponent<SpriteRenderer>().color = color;
            setPresetButton.transform.localPosition = new Vector3(5.561f, 1.7467f - (0.89803f * yNum), 0);
            setPresetButton.transform.localScale = new Vector3(1.25f, 1.25f, 0);
            setPresetButton.OnClick = new();
            setPresetButton.OnClick.AddListener(onClick);

            if (ControllerManager.Instance.CurrentUiState.MenuName == GameSettingMenu.Instance.PresetsTab.name)
                ControllerManager.Instance.CurrentUiState.SelectableUiElements.Add(setPresetButton);
            else
                GameSettingMenu.Instance.PresetsTab.ControllerSelectable.Add(setPresetButton);
        }
        return setPresetButton;
    }
}