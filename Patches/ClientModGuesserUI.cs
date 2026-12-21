using System;
using System.Collections.Generic;
using System.Linq;

using HarmonyLib;
using TMPro;
using UnityEngine;

using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using static TownOfHost.Translator;

using Object = UnityEngine.Object;

namespace TownOfHost;

/// <summary>
/// TOHW: クライアントMOD表示のときの、ゲッサーの会議画面。<br/>
/// ・生きているほかの人の投票欄に小さな「?」のボタンを出す(自投票はいらない)<br/>
/// ・押すと、チャットに送られるのと同じ役職の一覧を画面に出す(多いときはページを切り替える)<br/>
/// ・役職を押すと推測する。結果はホストが決める(ホストはそのまま、MOD入りのクライアントは RPC で送る)<br/>
/// 推測できなくなった(回数を使い切った・死んだ・会議が終わる)ときはボタンを消す。
/// チャットでの推測(自投票 → 投票 → 番号)はそのまま使える
/// </summary>
public static class ClientModGuesserUI
{
    const string GuessButtonName = "WakabaGuessButton";

    /// <summary>投票欄に出しているボタン(投票欄の人の番号 → ボタン)</summary>
    static readonly Dictionary<byte, GameObject> guessButtons = new();
    /// <summary>役職の一覧の画面</summary>
    static GameObject panel;
    /// <summary>一覧を出しているあいだ隠しているもの(閉じるときに戻す)</summary>
    static readonly List<GameObject> hiddenObjects = new();
    static byte panelTargetId = byte.MaxValue;
    static int panelPage;
    static List<CustomRoles> panelRoles;
    /// <summary>開票が始まった(もう推測できない)</summary>
    static bool votingCompleted;

    static Sprite whiteSprite;
    static Sprite WhiteSprite
    {
        get
        {
            if (!whiteSprite) whiteSprite = UtilsSprite.CreateWhiteSprite(4, 4, 4f); // 1×1 の白い四角
            return whiteSprite;
        }
    }

    static readonly Color ButtonColor = new(0.25f, 0.25f, 0.25f, 1f);
    static readonly Color ButtonHoverColor = new(0.45f, 0.45f, 0.45f, 1f);
    static readonly Color NavColor = new(0.2f, 0.35f, 0.6f, 1f);
    static readonly Color NavHoverColor = new(0.3f, 0.5f, 0.85f, 1f);
    static readonly Color CloseColor = new(0.6f, 0.2f, 0.2f, 1f);
    static readonly Color CloseHoverColor = new(0.85f, 0.3f, 0.3f, 1f);

    // 一覧の並べ方
    const int Columns = 4;
    const int Rows = 8;
    const int PerPage = Columns * Rows;
    const float ColumnSpacing = 2.2f;
    const float RowSpacing = 0.44f;
    const float TopRowY = 1.55f;
    static readonly Vector2 RoleButtonSize = new(2.1f, 0.38f);

    /// <summary>この画面を使うか(クライアントMOD表示で、いまこの会議で推測できる)</summary>
    static bool ShouldShow()
    {
        if (votingCompleted || GameStates.ExiledAnimate) return false;
        var local = PlayerControl.LocalPlayer;
        if (local == null || !Options.UseClientModUI(local)) return false;
        return GuessManager.CanGuessNow(local);
    }

    /// <summary>会議の開始・終了で、前の会議のものを消す</summary>
    public static void Clear()
    {
        ClosePanel();
        foreach (var button in guessButtons.Values) if (button) Object.Destroy(button);
        guessButtons.Clear();
        votingCompleted = false;
    }

    public static void OnVotingComplete()
    {
        votingCompleted = true;
        ClosePanel();
        RemoveGuessButtons();
    }

    static void RemoveGuessButtons()
    {
        if (guessButtons.Count == 0) return;
        foreach (var button in guessButtons.Values) if (button) Object.Destroy(button);
        guessButtons.Clear();
    }

    /// <summary>毎フレーム呼ばれる。ボタンを出す・消す</summary>
    public static void Update(MeetingHud meetingHud)
    {
        if (!meetingHud) return;
        // ModDisplayMode = 0 のときは何もしない(何も作っていない)
        if (!Options.IsClientModDisplay && guessButtons.Count == 0 && !panel) return;
        try
        {
            if (!ShouldShow())
            {
                ClosePanel();
                RemoveGuessButtons();
                return;
            }

            var localId = PlayerControl.LocalPlayer.PlayerId;
            foreach (var pva in meetingHud.playerStates)
            {
                if (!pva) continue;
                var id = pva.PlayerId;
                var target = PlayerCatch.GetPlayerById(id);
                var canTarget = id != localId && !pva.AmDead && target != null && target.IsAlive();
                guessButtons.TryGetValue(id, out var button);
                if (canTarget && !button)
                {
                    guessButtons[id] = CreateGuessButton(meetingHud, pva);
                }
                else if (!canTarget && button)
                {
                    Object.Destroy(button);
                    guessButtons.Remove(id);
                }
                else if (!canTarget)
                {
                    guessButtons.Remove(id);
                }
            }

            // 一覧を出している相手が死んだら閉じる
            if (panel && panelTargetId != byte.MaxValue)
            {
                var target = PlayerCatch.GetPlayerById(panelTargetId);
                if (target == null || !target.IsAlive()) ClosePanel();
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex.ToString(), nameof(ClientModGuesserUI));
        }
    }

    /// <summary>投票欄の「?」ボタン</summary>
    /// <summary>推測ボタンの絵(Resources/Wakaba/Button/Guesser_Guess.png、256px 幅)</summary>
    static Sprite guessSprite;
    /// <summary>推測ボタンの絵の幅(ゲームの中の大きさ)</summary>
    const float GuessIconWidth = 0.55f;

    static GameObject CreateGuessButton(MeetingHud meetingHud, PlayerVoteArea pva)
    {
        if (!guessSprite) guessSprite = UtilsSprite.LoadSprite("TownOfHost.Resources.Wakaba.Button.Guesser_Guess.png", 256f / GuessIconWidth);
        if (guessSprite)
        {
            // 絵のボタン。左端はプレイヤーのアイコンと重なるので、右端に置く
            var iconObj = new GameObject(GuessButtonName);
            iconObj.layer = pva.gameObject.layer;
            iconObj.transform.SetParent(pva.transform, false);
            iconObj.transform.localPosition = new Vector3(1.05f, -0.02f, -1.31f);
            var icon = iconObj.AddComponent<SpriteRenderer>();
            icon.sprite = guessSprite;
            var iconSize = new Vector2(guessSprite.bounds.size.x, guessSprite.bounds.size.y);
            var id = pva.PlayerId;
            AddButton(iconObj, iconSize, icon, Color.white, new Color(0.75f, 0.75f, 0.75f, 1f), () => OpenPanel(meetingHud, id));
            return iconObj;
        }

        // 絵が読めなかったときは、今までの「?」のボタン
        var size = new Vector2(0.36f, 0.36f);
        var color = UtilsRoleText.GetRoleColor(CustomRoles.Guesser);
        var hover = Color.Lerp(color, Color.white, 0.35f);
        // 左端はプレイヤーのアイコンと重なるので、右端に置く
        var obj = CreateRect(GuessButtonName, pva.transform, new Vector3(1.1f, -0.05f, -1.31f), size, color, out var bg);
        CreateLabel(pva.NameText, obj.transform, "<b>?</b>", new Vector3(0f, 0f, -0.1f), 3f, size);
        var targetId = pva.PlayerId;
        AddButton(obj, size, bg, color, hover, () => OpenPanel(meetingHud, targetId));
        return obj;
    }

    static void OpenPanel(MeetingHud meetingHud, byte targetId)
    {
        if (!meetingHud || !ShouldShow()) return;
        var target = PlayerCatch.GetPlayerById(targetId);
        if (target == null || !target.IsAlive()) return;
        ClosePanel();
        panelTargetId = targetId;
        panelPage = 0;
        // チャットに送る一覧と同じもの
        panelRoles = GuessManager.GetGuessRoleList(PlayerControl.LocalPlayer);

        // 一覧のうしろの投票欄やスキップは、押せないよう隠しておく
        foreach (var pva in meetingHud.playerStates)
        {
            if (pva && pva.gameObject.activeSelf)
            {
                pva.gameObject.SetActive(false);
                hiddenObjects.Add(pva.gameObject);
            }
        }
        if (meetingHud.SkipVoteButton && meetingHud.SkipVoteButton.gameObject.activeSelf)
        {
            meetingHud.SkipVoteButton.gameObject.SetActive(false);
            hiddenObjects.Add(meetingHud.SkipVoteButton.gameObject);
        }

        BuildPanel(meetingHud);
    }

    static void BuildPanel(MeetingHud meetingHud)
    {
        if (panel) Object.Destroy(panel);
        var template = meetingHud.playerStates.FirstOrDefault(p => p)?.NameText;
        if (!template || panelRoles == null) return;
        var target = PlayerCatch.GetPlayerById(panelTargetId);
        if (target == null) return;

        panel = new GameObject("WakabaGuessPanel");
        panel.layer = meetingHud.gameObject.layer;
        panel.transform.SetParent(meetingHud.transform, false);
        panel.transform.localPosition = new Vector3(0f, 0f, -200f);

        // 背景(うしろを押せないよう当たり判定も付ける)
        var bgSize = new Vector2(9.4f, 4.9f);
        var background = CreateRect("Background", panel.transform, new Vector3(0f, 0f, 0f), bgSize, new Color(0f, 0f, 0f, 0.88f), out var bgRenderer);
        AddButton(background, bgSize, bgRenderer, bgRenderer.color, bgRenderer.color, null);

        // 見出し「○○ の役職を推測」
        CreateLabel(template, panel.transform,
            string.Format(GetString("GuessUITitle"), UtilsName.GetPlayerColor(target, true)),
            new Vector3(0f, 2.1f, -1f), 2.2f, new Vector2(9f, 0.4f));

        var pageCount = Math.Max(1, (panelRoles.Count + PerPage - 1) / PerPage);
        panelPage = Mathf.Clamp(panelPage, 0, pageCount - 1);

        for (var i = 0; i < PerPage; i++)
        {
            var index = panelPage * PerPage + i;
            if (index >= panelRoles.Count) break;
            var role = panelRoles[index];
            var column = i % Columns;
            var row = i / Columns;
            var x = (column - (Columns - 1) / 2f) * ColumnSpacing;
            var y = TopRowY - row * RowSpacing;
            var obj = CreateRect($"Role_{role}", panel.transform, new Vector3(x, y, -1f), RoleButtonSize, ButtonColor, out var bg);
            // チャットの一覧と同じ色付きの役職名(番号はなし)
            CreateLabel(template, obj.transform, UtilsRoleText.GetRoleColorAndtext(role), new Vector3(0f, 0f, -0.1f), 1.6f, RoleButtonSize);
            AddButton(obj, RoleButtonSize, bg, ButtonColor, ButtonHoverColor, () => OnSelectRole(role));
        }

        // 下の段: 前へ・ページ・次へ・閉じる
        const float navY = -2.1f;
        var navSize = new Vector2(1.3f, 0.36f);
        if (pageCount > 1)
        {
            var prev = CreateRect("Prev", panel.transform, new Vector3(-2.4f, navY, -1f), navSize, NavColor, out var prevBg);
            CreateLabel(template, prev.transform, GetString("GuessUIPrev"), new Vector3(0f, 0f, -0.1f), 1.7f, navSize);
            AddButton(prev, navSize, prevBg, NavColor, NavHoverColor, () => ChangePage(meetingHud, -1));

            CreateLabel(template, panel.transform, $"{panelPage + 1} / {pageCount}", new Vector3(-1.1f, navY, -1f), 1.8f, new Vector2(1.2f, 0.36f));

            var next = CreateRect("Next", panel.transform, new Vector3(0.2f, navY, -1f), navSize, NavColor, out var nextBg);
            CreateLabel(template, next.transform, GetString("GuessUINext"), new Vector3(0f, 0f, -0.1f), 1.7f, navSize);
            AddButton(next, navSize, nextBg, NavColor, NavHoverColor, () => ChangePage(meetingHud, 1));
        }
        var close = CreateRect("Close", panel.transform, new Vector3(3.3f, navY, -1f), navSize, CloseColor, out var closeBg);
        CreateLabel(template, close.transform, GetString("GuessUIClose"), new Vector3(0f, 0f, -0.1f), 1.7f, navSize);
        AddButton(close, navSize, closeBg, CloseColor, CloseHoverColor, ClosePanel);
    }

    static void ChangePage(MeetingHud meetingHud, int delta)
    {
        if (!panel || panelRoles == null) return;
        var pageCount = Math.Max(1, (panelRoles.Count + PerPage - 1) / PerPage);
        panelPage = (panelPage + delta + pageCount) % pageCount;
        BuildPanel(meetingHud);
    }

    static void OnSelectRole(CustomRoles role)
    {
        var targetId = panelTargetId;
        ClosePanel();
        if (targetId == byte.MaxValue || !ShouldShow()) return;
        Logger.Info($"画面から推測: {targetId} => {role}", nameof(ClientModGuesserUI));
        // 結果はホストが決める(ホストはそのまま推測、クライアントは RPC で送る)
        GuessManager.RpcGuessFromUI(targetId, role);
    }

    public static void ClosePanel()
    {
        if (panel) Object.Destroy(panel);
        panel = null;
        panelTargetId = byte.MaxValue;
        panelRoles = null;
        foreach (var obj in hiddenObjects) if (obj) obj.SetActive(true);
        hiddenObjects.Clear();
    }

    /// <summary>色の付いた四角(当たり判定はまだない)。見た目は子の "Bg" を size に伸ばして作る</summary>
    static GameObject CreateRect(string name, Transform parent, Vector3 localPosition, Vector2 size, Color color, out SpriteRenderer renderer)
    {
        var obj = new GameObject(name);
        obj.layer = parent.gameObject.layer;
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = localPosition;

        var bgObj = new GameObject("Bg");
        bgObj.layer = obj.layer;
        bgObj.transform.SetParent(obj.transform, false);
        bgObj.transform.localPosition = Vector3.zero;
        bgObj.transform.localScale = new Vector3(size.x, size.y, 1f);
        renderer = bgObj.AddComponent<SpriteRenderer>();
        renderer.sprite = WhiteSprite;
        renderer.color = color;
        return obj;
    }

    /// <summary>押せるようにする(onClick が null なら押しても何もしない: うしろを押させないため)</summary>
    static void AddButton(GameObject obj, Vector2 size, SpriteRenderer renderer, Color normal, Color hover, Action onClick)
    {
        var collider = obj.AddComponent<BoxCollider2D>();
        collider.size = size;
        var button = obj.AddComponent<PassiveButton>();
        button.OnClick = new();
        button.OnMouseOver = new();
        button.OnMouseOut = new();
        button.OnClick.AddListener((Action)(() =>
        {
            try
            {
                onClick?.Invoke();
            }
            catch (Exception ex)
            {
                Logger.Error(ex.ToString(), nameof(ClientModGuesserUI));
            }
        }));
        button.OnMouseOver.AddListener((Action)(() => { if (renderer) renderer.color = hover; }));
        button.OnMouseOut.AddListener((Action)(() => { if (renderer) renderer.color = normal; }));
    }

    /// <summary>文字(投票欄の名前の文字を複製して作る)。真ん中ぞろえで、position が文字の中心になる</summary>
    static TextMeshPro CreateLabel(TextMeshPro template, Transform parent, string text, Vector3 localPosition, float fontSize, Vector2 box)
    {
        var label = Object.Instantiate(template, parent);
        label.name = "Label";
        // 名前の文字の下に付いているもの(あれば)は要らない
        for (var i = label.transform.childCount - 1; i >= 0; i--) Object.Destroy(label.transform.GetChild(i).gameObject);
        label.gameObject.layer = parent.gameObject.layer;
        label.transform.localPosition = localPosition;
        label.transform.localScale = Vector3.one;
        label.rectTransform.sizeDelta = box;
        label.text = text;
        label.color = Color.white;
        label.alignment = TextAlignmentOptions.Center;
        label.enableWordWrapping = false;
        label.enableAutoSizing = false;
        label.overflowMode = TextOverflowModes.Overflow;
        label.fontSizeMin = label.fontSizeMax = label.fontSize = fontSize;
        label.gameObject.SetActive(true);
        label.enabled = true;
        return label;
    }

    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Start))]
    static class StartPatch
    {
        public static void Postfix() => Clear();
    }
    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Update))]
    static class UpdatePatch
    {
        public static void Postfix(MeetingHud __instance) => Update(__instance);
    }
    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.VotingComplete))]
    static class VotingCompletePatch
    {
        // 開票の表示より先に、隠した投票欄を戻しておく
        public static void Prefix() => OnVotingComplete();
    }
    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.OnDestroy))]
    static class OnDestroyPatch
    {
        public static void Postfix() => Clear();
    }
}
