using System.Collections.Generic;
using TownOfHost.Roles.Core;
using UnityEngine;
using static TownOfHost.GameSettingMenuStartPatch;

namespace TownOfHost
{
    /// <summary>
    /// わかば村: 役職タブの役職を、1行ずつではなくタイルの一覧で表示する。
    /// 行の部品(StringOption)をそのまま使い、タイルの見た目と行の見た目を切り替える。
    /// 詳細画面では同じ部品が出現率の行として使われるので、そのときは元の見た目に戻す。
    /// </summary>
    static class RoleTile
    {
        /// <summary>1行に並べるタイルの数</summary>
        public const int Columns = 3;
        /// <summary>タイル1行ぶんの高さ</summary>
        public const float RowHeight = 0.42f;
        /// <summary>見出しの直後のタイル1行ぶんの高さ</summary>
        public const float RowHeightAfterHeader = 0.68f;

        // 行の部品の中での位置(オプションのローカル座標)
        const float LabelCenterX = -2.2695f;
        const float LabelScaleX = 1.3f;
        const float LabelScaleY = 1.14f;
        const float RowLabelWidth = 5.0f * LabelScaleX;
        const float TileWidth = 3.15f;
        const float TileHeight = 0.5f;
        /// <summary>重ねるボタンの幅の補正(画面で見て、タイルの幅にそろうようにした値)</summary>
        const float ButtonWidthRate = 1.37f;
        /// <summary>重ねるボタンの位置の補正(画面で見て、タイルの中心にそろうようにした値)</summary>
        const float ButtonOffsetX = 0.535f;
        static readonly float[] ColumnCenterX = [-3.33f, -1.24f, 0.84f];

        class Saved
        {
            public OptionBehaviour Behaviour;
            public float RowX;
            public Vector3 TitlePos;
            public Vector2 TitleSize;
            public TMPro.TextAlignmentOptions TitleAlign;
            public bool TitleWrap;
            public bool TitleAutoSize;
            public float TitleFontSize;
            public float TitleFontSizeMin;
            public float TitleFontSizeMax;
            public Vector3 ButtonPos;
            public Vector3 ButtonScale;
            public Vector3 DetailPos;
            public Vector3 DetailScale;
        }
        static readonly Dictionary<OptionItem, Saved> saved = new();
        static readonly HashSet<OptionItem> tiled = new();

        /// <summary>タイルで表示するタブか(設定タブ以外)</summary>
        public static bool IsTileTab(TabGroup tab) => tab is not TabGroup.MainSettings;
        /// <summary>タイルで表示するオプションか(役職タブにある、役職の出現率)</summary>
        public static bool IsTileOption(OptionItem option)
            => option.CustomRole is not CustomRoles.NotAssigned && option.Parent == null && IsTileTab(option.Tab);
        /// <summary>出現率と配役数だけでは役職を有効にできない役職(バニラの役職)</summary>
        public static bool CanToggle(OptionItem option) => option.CustomRole is not CustomRoles.Crewmate and not CustomRoles.Impostor;

        /// <summary>「>」ボタンから詳細画面を開くときに立てる(タイルを押したときの切り替えと区別する)</summary>
        public static bool OpenDetailRequested;
        /// <summary>詳細画面を開いてから、役職が有効だったことがあるか</summary>
        static bool detailWasActive;

        /// <summary>詳細画面を開いたとき</summary>
        public static void OnOpenDetail() => detailWasActive = false;
        /// <summary>詳細画面で、有効だった役職が無効(出現率 0%)になったら true</summary>
        public static bool CheckTurnedOff(bool active)
        {
            if (active)
            {
                detailWasActive = true;
                return false;
            }
            if (!detailWasActive) return false;
            detailWasActive = false;
            return true;
        }

        public static void Clear()
        {
            saved.Clear();
            tiled.Clear();
            OpenDetailRequested = false;
            detailWasActive = false;
        }

        static Saved GetSaved(OptionItem option)
        {
            var behaviour = option.OptionBehaviour;
            if (saved.TryGetValue(option, out var s) && s.Behaviour == behaviour) return s;
            var stringOption = behaviour as StringOption;
            s = new Saved
            {
                Behaviour = behaviour,
                RowX = behaviour.transform.localPosition.x,
                TitlePos = stringOption.TitleText.transform.localPosition,
                TitleSize = stringOption.TitleText.rectTransform.sizeDelta,
                TitleAlign = stringOption.TitleText.alignment,
                TitleWrap = stringOption.TitleText.enableWordWrapping,
                TitleAutoSize = stringOption.TitleText.enableAutoSizing,
                TitleFontSize = stringOption.TitleText.fontSize,
                TitleFontSizeMin = stringOption.TitleText.fontSizeMin,
                TitleFontSizeMax = stringOption.TitleText.fontSizeMax,
            };
            if (rolebutton.TryGetValue(option.CustomRole, out var button))
            {
                s.ButtonPos = button.transform.localPosition;
                s.ButtonScale = button.transform.localScale;
            }
            var detail = GetDetailButton(option, stringOption);
            if (detail != null)
            {
                s.DetailPos = detail.localPosition;
                s.DetailScale = detail.localScale;
            }
            saved[option] = s;
            tiled.Remove(option);
            return s;
        }

        /// <summary>タイルの見た目にして、column 列目に置く(y は呼び出し側で決める)</summary>
        public static void ToTile(OptionItem option, int column)
        {
            if (option.OptionBehaviour is not StringOption stringOption) return;
            var s = GetSaved(option);
            // 値の変更ボタンなどは詳細画面で使うので、タイルでは隠す
            SetPartsActive(option, stringOption, false);

            var label = stringOption.LabelBackground;
            label.size = new Vector2(TileWidth / LabelScaleX, TileHeight / LabelScaleY);

            var title = stringOption.TitleText;
            // 右端の「>」ボタンに重ならないよう、文字は少し左に寄せる
            title.transform.localPosition = new Vector3(LabelCenterX - 0.25f, 0f, s.TitlePos.z);
            title.rectTransform.sizeDelta = new Vector2(TileWidth - 0.75f, TileHeight);
            title.alignment = TMPro.TextAlignmentOptions.Center;
            // 長い役職名(シュレディンガーの猫など)は折り返さず、タイルに収まるまで文字を小さくする
            title.enableWordWrapping = false;
            title.enableAutoSizing = true;
            title.fontSizeMax = s.TitleFontSize;
            title.fontSizeMin = s.TitleFontSize * 0.5f;

            if (rolebutton.TryGetValue(option.CustomRole, out var button))
            {
                var rate = TileWidth / RowLabelWidth;
                button.transform.localPosition = new Vector3(LabelCenterX + ((s.ButtonPos.x - LabelCenterX) * rate) + ButtonOffsetX, s.ButtonPos.y, s.ButtonPos.z);
                // ボタンの絵は左端が基準なので、幅だけ ButtonWidthRate で合わせる
                button.transform.localScale = new Vector3(s.ButtonScale.x * rate * ButtonWidthRate, s.ButtonScale.y * (TileHeight / (0.68f * LabelScaleY)), s.ButtonScale.z);
            }

            var detailButton = GetDetailButton(option, stringOption);
            if (detailButton != null)
            {
                detailButton.gameObject.SetActive(true);
                detailButton.localPosition = new Vector3(LabelCenterX + (TileWidth / 2) - DetailMarginX, DetailOffsetY, s.DetailPos.z);
                detailButton.localScale = s.DetailScale * DetailScaleRate;
            }

            var pos = option.OptionBehaviour.transform.localPosition;
            var col = Mathf.Clamp(column, 0, Columns - 1);
            option.OptionBehaviour.transform.localPosition = new Vector3(s.RowX + (ColumnCenterX[col] - LabelCenterX), pos.y, pos.z);
            tiled.Add(option);
            ApplyLook(option, stringOption);
        }

        /// <summary>
        /// タイルにしている役職の、有効/無効で変わる見た目を今の値に合わせる。
        /// 値が変わると OptionItem.Refresh で役職名が行の表示(FROM 付き)に書き戻されるので、その直後に呼ぶ。
        /// </summary>
        public static void RefreshLook(OptionItem option)
        {
            if (!tiled.Contains(option) || option.OptionBehaviour is not StringOption stringOption) return;
            ApplyLook(option, stringOption);
        }

        static void ApplyLook(OptionItem option, StringOption stringOption)
        {
            var active = option.GetBool();
            // 有効の役職は、役職の色を暗くした背景に白い文字で出す(明るい背景だと役職名が読めない)
            stringOption.LabelBackground.color = active ? UtilsRoleText.GetRoleColor(option.CustomRole).ShadeColor(0.9f) : new Color32(70, 70, 70, 255);
            stringOption.TitleText.text = GetTileText(option, active);
            if (rolebutton.TryGetValue(option.CustomRole, out var button))
            {
                button.activeSprites.GetComponent<SpriteRenderer>().color = active
                    ? UtilsRoleText.GetRoleColor(option.CustomRole).SetAlpha(0.25f)
                    : new Color(1f, 1f, 1f, 0.12f);
            }
        }

        /// <summary>タイルにしていたものを、元の行の見た目に戻す</summary>
        public static void ToRow(OptionItem option)
        {
            if (!tiled.Contains(option)) return;
            tiled.Remove(option);
            if (option.OptionBehaviour is not StringOption stringOption) return;
            if (!saved.TryGetValue(option, out var s) || s.Behaviour != option.OptionBehaviour) return;

            SetPartsActive(option, stringOption, true);
            var detailButton = GetDetailButton(option, stringOption);
            if (detailButton != null)
            {
                detailButton.localPosition = s.DetailPos;
                detailButton.localScale = s.DetailScale;
                // 詳細画面では「>」を出さない
                // (行全体のボタンと重なっていて、押すと一覧に戻った直後にその役職の有効/無効まで切り替わってしまうため)
                detailButton.gameObject.SetActive(false);
            }

            var title = stringOption.TitleText;
            title.transform.localPosition = s.TitlePos;
            title.rectTransform.sizeDelta = s.TitleSize;
            title.alignment = s.TitleAlign;
            title.enableWordWrapping = s.TitleWrap;
            title.enableAutoSizing = s.TitleAutoSize;
            title.fontSizeMin = s.TitleFontSizeMin;
            title.fontSizeMax = s.TitleFontSizeMax;
            title.fontSize = s.TitleFontSize;

            if (rolebutton.TryGetValue(option.CustomRole, out var button))
            {
                button.transform.localPosition = s.ButtonPos;
                button.transform.localScale = s.ButtonScale;
                button.activeSprites.GetComponent<SpriteRenderer>().color = UtilsRoleText.GetRoleColor(option.CustomRole).ShadeColor(0.2f).SetAlpha(0.35f);
            }

            var pos = option.OptionBehaviour.transform.localPosition;
            option.OptionBehaviour.transform.localPosition = new Vector3(s.RowX, pos.y, pos.z);
            // 役職名と値の表示を行のものに戻す
            option.Refresh();
        }

        static void SetPartsActive(OptionItem option, StringOption stringOption, bool active)
        {
            stringOption.PlusBtn.gameObject.SetActive(active);
            stringOption.MinusBtn.gameObject.SetActive(active);
            stringOption.ValueText.gameObject.SetActive(active);
            stringOption.transform.FindChild("ValueBox")?.gameObject.SetActive(active);
            if (roleInfobutton.TryGetValue(option.CustomRole, out var infobutton)) infobutton.gameObject.SetActive(active);
        }

        /// <summary>「>」ボタンの、タイルの右端からの距離</summary>
        const float DetailMarginX = 0.32f;
        /// <summary>「>」ボタンの縦の位置(画面で見て、タイルの高さの真ん中にそろうようにした値)</summary>
        const float DetailOffsetY = -0.05f;
        /// <summary>タイルでの「>」ボタンの大きさ(行のときに対する倍率)</summary>
        const float DetailScaleRate = 0.8f;

        /// <summary>詳細画面を開く「>」ボタン</summary>
        static Transform GetDetailButton(OptionItem option, StringOption stringOption)
            => stringOption.transform.FindChild($"{option.Name}-SetOption");

        static string GetTileText(OptionItem option, bool active)
        {
            var name = option.GetName(isoption: true);
            if (!active) return $"<size=90%><b><#9a9a9a>{name.RemoveHtmlTags()}</color></b></size>";

            var value = option.GetString().RemoveHtmlTags();
            if (Options.CustomRoleCounts.TryGetValue(option.CustomRole, out var count) && count != null && !count.HideValue)
                value += $" / {count.GetString().RemoveHtmlTags()}";
            return $"<line-height=85%><size=80%><b><#ffffff>{name.RemoveHtmlTags()}</color></b></size>\n<size=58%><#dddddd>{value}</color></size>";
        }
    }
}
