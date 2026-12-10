using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using TMPro;
using TownOfHost.Modules;
using UnityEngine;
using static TownOfHost.Translator;

namespace TownOfHost;

/// <summary>
/// わかば村: ゲーム設定の「ゲーム・プリセット」画面<br/>
/// 右側に「役職をリセットする」と、ユーザーが追加・編集・削除できるプリセット(最大6個)を並べる<br/>
/// プリセットを押すとその設定になる。「編集」から名前の変更・今の設定での上書き・削除ができる
/// </summary>
[HarmonyPatch(typeof(GamePresetsTab))]
partial class PresetMenu
{
    // 右側の列
    const float ColumnX = 5.561f;
    // 列のボタンを横に広げる倍率(右端はそのままで、左へ広げる)
    const float ColumnWidth = 1.35f;
    // 元のボタンの半分の幅(RowScale のとき)
    const float ColumnHalfWidth = 1.83f;
    const float ColumnCenterX = ColumnX - ColumnHalfWidth * (ColumnWidth - 1f);
    const float ColumnTopY = 1.7467f;
    const float RowSpacing = 0.75f;
    const float RowScale = 1.05f;
    // プリセットの色(上から順に使う)
    static readonly Color32[] PresetColors =
    [
        new(143, 209, 79, 255),
        new(110, 170, 60, 255),
        new(80, 135, 45, 255),
        new(60, 150, 110, 255),
        new(45, 120, 95, 255),
        new(35, 95, 75, 255),
    ];
    static readonly Color32 EditColor = new(70, 130, 230, 255);
    static readonly Color32 AddColor = new(70, 70, 70, 255);
    static readonly Color32 DeleteColor = new(190, 50, 50, 255);

    static GamePresetsTab tab;
    /// <summary>プリセット一覧として作ったもの(作り直すときに消す)</summary>
    static readonly List<GameObject> listObjects = new();
    /// <summary>編集欄として作ったもの</summary>
    static readonly List<GameObject> editObjects = new();
    static int editingIndex = -1;
    static bool deleteConfirm;
    /// <summary>プリセットの画面にだけ出すボタン(Discord パネルのときは隠す)</summary>
    static readonly List<GameObject> presetObjects = new();
    /// <summary>わかば村: プリセットの代わりに Discord の紐づけパネルを出しているか</summary>
    internal static bool DiscordMode;
    /// <summary>内側のボタンの文字の状態を、一度だけログに出したか(文字が見えないときの調査用)</summary>
    static bool loggedInnerText;

    [HarmonyPatch(nameof(GamePresetsTab.Start)), HarmonyPostfix]
    public static void StartPostfixPatch(GamePresetsTab __instance)
    {
        tab = __instance;
        listObjects.Clear();
        editObjects.Clear();
        editingIndex = -1;
        deleteConfirm = false;

        var AlternateRules = __instance.SecondPresetButton;
        AlternateRules.transform.localScale = new(0.6f, 0.6f);
        AlternateRules.transform.localPosition = new(-0.638f, 0.8f);//StandardRules
        var StandardRules = __instance.StandardPresetButton;
        StandardRules.transform.localScale = new(0.6f, 0.6f);
        StandardRules.transform.localPosition = new(-2.38f, 0.8f, 0);

        presetObjects.Clear();
        var roleReset = CreateButton(GetString("RoleReset"), new Color32(255, 100, 255, byte.MaxValue), new(ColumnCenterX, ColumnTopY), RowScale, ColumnWidth, () =>
        {
            if (!CheckHost()) return;
            ResetRoles();
            OptionItem.SyncAllOptions();
            OptionSaver.Save();
        });
        presetObjects.Add(roleReset.gameObject);

        // 一覧の下に、プリセットのファイルを扱う小さいボタン
        const float fileButtonY = ColumnTopY - RowSpacing * (WakabaPresetStore.MaxPresets + 1) - 0.05f;
        var openFile = CreateButton("ファイルの場所を開く", AddColor, new(ColumnCenterX - 1.55f, fileButtonY), 0.6f, 1.2f, () =>
        {
            if (Main.IsAndroid()) return;
            var path = WakabaPresetStore.FilePath;
            UtilsOutputLog.OpenDirectory(File.Exists(path) ? path : Path.GetDirectoryName(path));
        });
        var reload = CreateButton("ファイルを読み直す", AddColor, new(ColumnCenterX + 0.95f, fileButtonY), 0.6f, 1.2f, () =>
        {
            CloseEditor(false);
            WakabaPresetStore.Reload();
            RebuildList();
        });
        presetObjects.Add(openFile.gameObject);
        presetObjects.Add(reload.gameObject);

        // ファイルを差し替えたときのため、開くたびに読み直す
        WakabaPresetStore.Reload();
        ApplyMode();
    }

    static bool CheckHost()
    {
        if (AmongUsClient.Instance.AmHost) return true;
        Logger.seeingame(GetString("Message.OnlyHostCanLoadOptions"));
        return false;
    }

    /// <summary>プリセットの一覧を作り直す</summary>
    static void RebuildList()
    {
        foreach (var obj in listObjects) if (obj) UnityEngine.Object.Destroy(obj);
        listObjects.Clear();
        if (DiscordMode) return;

        var presets = WakabaPresetStore.Presets;
        for (var i = 0; i < presets.Count; i++)
        {
            var index = i;
            var data = presets[i];
            var y = ColumnTopY - RowSpacing * (i + 1);
            var summary = WakabaPresetStore.Summary(data);
            var text = string.IsNullOrEmpty(summary) ? data.Name : $"{data.Name}\n<size=55%>{summary}</size>";
            var button = CreateButton(text, PresetColors[i % PresetColors.Length], new(ColumnCenterX, y), RowScale, ColumnWidth, () =>
            {
                if (!CheckHost()) return;
                WakabaPresetStore.Apply(index);
            });
            listObjects.Add(button.gameObject);

            // プリセットのボタンの中の左端に、小さい「編集」ボタン
            var edit = CreateButton(index == editingIndex ? "<b>編集中</b>" : "編集", EditColor, new(ColumnCenterX, y), 0.5f, 0.55f, () =>
            {
                if (!CheckHost()) return;
                OpenEditor(index);
            });
            PlaceInsideLeft(edit, button);
            listObjects.Add(edit.gameObject);
        }

        if (presets.Count < WakabaPresetStore.MaxPresets)
        {
            var y = ColumnTopY - RowSpacing * (presets.Count + 1);
            var add = CreateButton($"＋ 今の設定を追加 ({presets.Count}/{WakabaPresetStore.MaxPresets})", AddColor, new(ColumnCenterX, y), RowScale, ColumnWidth, () =>
            {
                if (!CheckHost()) return;
                var added = WakabaPresetStore.Add(WakabaPresetStore.NextDefaultName());
                if (added < 0) return;
                OpenEditor(added);
            });
            listObjects.Add(add.gameObject);
        }
    }

    /// <summary>プリセットの編集欄(名前・上書き保存・削除・閉じる)を出す</summary>
    static void OpenEditor(int index)
    {
        CloseEditor(false);
        var data = WakabaPresetStore.Presets.ElementAtOrDefault(index);
        if (data == null)
        {
            RebuildList();
            return;
        }
        editingIndex = index;
        deleteConfirm = false;

        // 右の一覧(6個並んだとき)の「編集」ボタンと重ならない位置
        const float left = -3.75f;
        const float nameY = -1.95f;
        const float buttonY = -2.85f;

        // 名前の入力欄(押すと入力できる。Enter か、ほかを押すと決定)
        var nameBox = CreateButton(data.Name, new Color32(30, 30, 30, 255), new(left + 2.3f, nameY), 0.95f, null);
        editObjects.Add(nameBox.gameObject);
        var textBox = nameBox.gameObject.AddComponent<TextBoxTMP>();
        textBox.AllowEmail = false;
        textBox.AllowSymbols = true;
        textBox.AllowPaste = true;
        textBox.tempTxt = new();
        textBox.outputText = nameBox.buttonText;
        textBox.compoText = "";
        textBox.characterLimit = 20;
        textBox.OnChange = new();
        textBox.OnEnter = new();
        textBox.OnFocusLost = new();
        // SetText は自前で足した TextBoxTMP だと落ちるので、文字は直接入れる
        textBox.text = textBox.outputText.text = data.Name;
        void CommitName()
        {
            if (editingIndex != index) return;
            var name = textBox.text;
            if (string.IsNullOrWhiteSpace(name))
            {
                textBox.text = textBox.outputText.text = WakabaPresetStore.Presets.ElementAtOrDefault(index)?.Name ?? "";
                return;
            }
            WakabaPresetStore.Rename(index, name);
            RebuildList();
        }
        textBox.OnEnter.AddListener((Action)CommitName);
        textBox.OnFocusLost.AddListener((Action)CommitName);
        nameBox.OnClick = new();
        nameBox.OnClick.AddListener((Action)(() =>
        {
            // 押したら空にして、新しい名前を打てるようにする(空のまま決定したら元の名前に戻る)
            textBox.text = textBox.outputText.text = "";
            textBox.GiveFocus();
        }));

        var label = CreateLabel("名前(押して入力)", new(left - 1.2f, nameY));
        editObjects.Add(label.gameObject);

        var overwrite = CreateButton("今の設定で上書き保存", PresetColors[index % PresetColors.Length], new(left, buttonY), 0.62f, () =>
        {
            if (!CheckHost()) return;
            WakabaPresetStore.Overwrite(index);
            RebuildList();
        });
        editObjects.Add(overwrite.gameObject);

        PassiveButton delete = null;
        delete = CreateButton("削除", DeleteColor, new(left + 2.05f, buttonY), 0.62f, () =>
        {
            if (!CheckHost()) return;
            // 間違えて消さないよう、2回押したら消す
            if (!deleteConfirm)
            {
                deleteConfirm = true;
                delete.buttonText.text = "もう一度押すと削除";
                return;
            }
            WakabaPresetStore.Delete(index);
            CloseEditor(true);
        });
        editObjects.Add(delete.gameObject);

        var close = CreateButton("閉じる", EditColor, new(left + 4.1f, buttonY), 0.62f, () => CloseEditor(true));
        editObjects.Add(close.gameObject);

        RebuildList();
    }

    static void CloseEditor(bool rebuild)
    {
        foreach (var obj in editObjects) if (obj) UnityEngine.Object.Destroy(obj);
        editObjects.Clear();
        editingIndex = -1;
        deleteConfirm = false;
        if (rebuild) RebuildList();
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

    static Transform Parent => GameSettingMenu.Instance.PresetsTab.AlternateRulesText.transform.parent;

    /// <summary>inner を outer の中の左端(縦は真ん中)に置き、outer より手前に出す</summary>
    static void PlaceInsideLeft(PassiveButton inner, PassiveButton outer)
    {
        var outerSprite = VisibleSprite(outer);
        var innerSprite = VisibleSprite(inner);
        if (!outerSprite || !innerSprite) return;
        var outerBounds = outerSprite.bounds;
        var innerBounds = innerSprite.bounds;
        var margin = outerBounds.size.y * 0.15f;
        var target = new Vector3(outerBounds.min.x + margin + innerBounds.extents.x, outerBounds.center.y);
        var pos = inner.transform.position + (target - innerBounds.center);
        inner.transform.position = new Vector3(pos.x, pos.y, outer.transform.position.z - 0.5f);

        // 同じ描画順だと外側のボタンの後ろに隠れることがあるので、内側を1つ上にする
        var order = outerSprite.sortingOrder + 1;
        foreach (var renderer in inner.GetComponentsInChildren<SpriteRenderer>(true)) renderer.sortingOrder = order;
        inner.buttonText.sortingOrder = Math.Max(inner.buttonText.sortingOrder, order + 1);

        // 内側の文字はボタンの真ん中に出す
        var innerText = inner.buttonText;
        innerText.alignment = TextAlignmentOptions.Center;
        var textPos = innerText.transform.position;
        var textCenter = innerText.rectTransform.TransformPoint(innerText.rectTransform.rect.center);
        // 文字はボタンの背景より手前(z を小さく)に置く
        innerText.transform.position = new Vector3(textPos.x + innerSprite.bounds.center.x - textCenter.x, textPos.y, innerSprite.transform.position.z - 0.1f);
        // 背景と文字の描く層が違うと、描画順を上げても背景の後ろに隠れるので、背景と同じ層にそろえる
        innerText.sortingLayerID = innerSprite.sortingLayerID;
        innerText.sortingOrder = order + 1;
        innerText.enabled = true;
        // 枠に収まらないと TextMeshPro は何も描かないので、枠に合わせて縮め、はみ出しても描くようにする
        innerText.enableWordWrapping = false;
        innerText.overflowMode = TextOverflowModes.Overflow;
        innerText.enableAutoSizing = true;
        innerText.fontSizeMin = 0.5f;
        innerText.fontSizeMax = Math.Max(innerText.fontSize, 1f);
        innerText.ForceMeshUpdate();
        if (!loggedInnerText)
        {
            loggedInnerText = true;
            Logger.Info($"内側のボタンの文字: \"{innerText.text}\" active={innerText.gameObject.activeInHierarchy} alpha={innerText.color.a} "
                + $"size={innerText.fontSize} layer={innerText.sortingLayerID}/{innerText.sortingOrder} sprite={innerSprite.sortingLayerID}/{innerSprite.sortingOrder} "
                + $"textBounds={innerText.bounds} spriteBounds={innerSprite.bounds}", "PresetMenu");
        }

        // 外側の当たり判定から内側の部分を外す(重なっていると両方押されてしまう)
        var cut = innerSprite.bounds.max.x + margin * 0.5f;
        foreach (var collider in outer.GetComponentsInChildren<BoxCollider2D>(true))
        {
            var t = collider.transform;
            var localCut = t.InverseTransformPoint(new Vector3(cut, 0, t.position.z)).x;
            var right = collider.offset.x + collider.size.x / 2f;
            var left = collider.offset.x - collider.size.x / 2f;
            if (localCut <= left || localCut >= right) continue;
            collider.offset = new Vector2((localCut + right) / 2f, collider.offset.y);
            collider.size = new Vector2(right - localCut, collider.size.y);
        }
    }

    /// <summary>ボタンの今見えている背景(押せる状態によって切り替わる)</summary>
    static SpriteRenderer VisibleSprite(PassiveButton button)
    {
        foreach (var renderer in button.GetComponentsInChildren<SpriteRenderer>())
            if (renderer.enabled) return renderer;
        return null;
    }

    private static PassiveButton CreateButton(string text, Color32 color, Vector2 position, float scale, Action onClick)
        => CreateButton(text, color, position, scale, 1f, onClick);

    /// <param name="width">横だけ広げる(狭める)倍率。文字は伸ばさない</param>
    private static PassiveButton CreateButton(string text, Color32 color, Vector2 position, float scale, float width, Action onClick)
    {
        var button = UnityEngine.Object.Instantiate(GameSettingMenu.Instance.GamePresetsButton, Parent);
        if (!button) return button;
        button.buttonText.DestroyTranslator();
        button.buttonText.text = text;
        button.inactiveSprites.GetComponent<SpriteRenderer>().color =
        button.activeSprites.GetComponent<SpriteRenderer>().color =
        button.selectedSprites.GetComponent<SpriteRenderer>().color = color;
        button.transform.localPosition = new Vector3(position.x, position.y, 0);
        button.transform.localScale = new Vector3(scale * width, scale, 0);
        if (width != 1f)
        {
            // 文字は横に伸びないよう戻し、文字の枠だけボタンの幅に合わせる
            var textTransform = button.buttonText.rectTransform;
            var textScale = textTransform.localScale;
            textTransform.localScale = new Vector3(textScale.x / width, textScale.y, textScale.z);
            var size = textTransform.sizeDelta;
            textTransform.sizeDelta = new Vector2(size.x * width, size.y);
        }
        button.OnClick = new();
        if (onClick != null) button.OnClick.AddListener(onClick);

        if (ControllerManager.Instance.CurrentUiState.MenuName == GameSettingMenu.Instance.PresetsTab.name)
            ControllerManager.Instance.CurrentUiState.SelectableUiElements.Add(button);
        else
            GameSettingMenu.Instance.PresetsTab.ControllerSelectable.Add(button);
        return button;
    }

    private static TextMeshPro CreateLabel(string text, Vector2 position)
    {
        var label = UnityEngine.Object.Instantiate(GameSettingMenu.Instance.PresetsTab.AlternateRulesText, Parent);
        label.DestroyTranslator();
        label.text = text;
        label.alignment = TextAlignmentOptions.Right;
        label.fontSizeMin = label.fontSizeMax = label.fontSize = 1.6f;
        label.enableAutoSizing = false;
        label.transform.localPosition = new Vector3(position.x, position.y, 0);
        return label;
    }
}
