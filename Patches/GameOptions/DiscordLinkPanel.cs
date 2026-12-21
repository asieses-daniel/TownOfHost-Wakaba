using System.Collections.Generic;
using System.Linq;
using TMPro;
using TownOfHost.Modules;
using UnityEngine;
using static TownOfHost.Translator;

namespace TownOfHost;

/// <summary>
/// TOHW: 「ゲーム・プリセット」画面を切り替えて出す、Discord の自動ミュートの紐づけパネル。[ホストのみ]<br/>
/// ・「VCの一覧を更新」: Discord のボイスチャンネルにいる人の一覧を取り直す<br/>
/// ・「名前が同じ人を紐づけ」: まだ紐づいていない人のうち、名前が同じ VC の人を紐づける(自動)<br/>
/// ・「自動ミュート: ON/OFF」: 自動ミュートそのものを切り替える(ゲームの設定の「Discordの自動ミュート」と同じ)<br/>
/// ・左にロビーにいる人(名前と色)、右に VC にいる人を並べる。片方を選んでからもう片方を押すと紐づける(手動)<br/>
/// ・「解除」: その人の紐づけを外す<br/>
/// ボタンの色で、自動・手動・未設定・VC にいない、が分かる
/// </summary>
partial class PresetMenu
{
    static readonly Color32 DiscordColor = new(88, 101, 242, 255);
    static readonly Color32 AutoLinkColor = new(60, 150, 90, 255);
    static readonly Color32 ManualLinkColor = new(70, 130, 230, 255);
    static readonly Color32 NoLinkColor = new(70, 70, 70, 255);
    static readonly Color32 NotInVcColor = new(190, 120, 40, 255);
    static readonly Color32 SelectedColor = new(220, 170, 0, 255);

    /// <summary>Discord パネルとして作ったもの(作り直すときに消す)</summary>
    static readonly List<GameObject> discordObjects = new();
    static int builtVersion = -1;
    static int builtPlayers = -1;

    /// <summary>プリセットの画面と Discord パネルを切り替える</summary>
    internal static void SetDiscordMode(bool on)
    {
        DiscordMode = on;
        ApplyMode();
    }

    static void ApplyMode()
    {
        if (!tab) return;
        bool d = DiscordMode;
        foreach (var obj in presetObjects) if (obj) obj.SetActive(!d);
        SetVanillaActive(!d);
        if (d)
        {
            CloseEditor(false);
            RebuildList();
            BuildDiscordPanel();
        }
        else
        {
            ClearDiscordPanel();
            RebuildList();
        }
    }

    /// <summary>もともとの「スタンダード/もう一つのルール」のボタンと説明を出す・隠す</summary>
    static void SetVanillaActive(bool on)
    {
        if (on)
        {
            // 隠したものだけを元に戻す
            foreach (var obj in hiddenObjects) if (obj) obj.SetActive(true);
            foreach (var r in hiddenRenderers) if (r) r.enabled = true;
            foreach (var c in hiddenColliders) if (c) c.enabled = true;
            hiddenObjects.Clear();
            hiddenRenderers.Clear();
            hiddenColliders.Clear();
            return;
        }
        var ours = new HashSet<GameObject>(presetObjects.Concat(listObjects).Concat(editObjects).Concat(discordObjects).Where(o => o));
        Component[] vanilla = [tab.StandardPresetButton, tab.SecondPresetButton, tab.StandardRulesText, tab.AlternateRulesText, tab.PresetDescriptionText];
        foreach (var c in vanilla) if (c) Hide(c.transform, ours);
    }

    static readonly List<GameObject> hiddenObjects = new();
    static readonly List<Renderer> hiddenRenderers = new();
    static readonly List<Collider2D> hiddenColliders = new();

    /// <summary>
    /// もともとのものを隠す。自作のボタンを載せている親(Parent)やその上の階層は、
    /// 丸ごと消すと自作のボタンまで消えるので、その階層自体の見た目と当たり判定だけを消す
    /// </summary>
    static void Hide(Transform t, HashSet<GameObject> ours)
    {
        if (ours.Contains(t.gameObject)) return;
        var parent = Parent;
        if (t == parent || parent.IsChildOf(t))
        {
            foreach (var r in t.GetComponents<Renderer>())
                if (r.enabled) { r.enabled = false; hiddenRenderers.Add(r); }
            foreach (var c in t.GetComponents<Collider2D>())
                if (c.enabled) { c.enabled = false; hiddenColliders.Add(c); }
            for (int i = 0; i < t.childCount; i++) Hide(t.GetChild(i), ours);
            return;
        }
        if (!t.gameObject.activeSelf) return;
        t.gameObject.SetActive(false);
        hiddenObjects.Add(t.gameObject);
    }

    static void ClearDiscordPanel()
    {
        foreach (var obj in discordObjects) if (obj) Object.Destroy(obj);
        discordObjects.Clear();
    }

    /// <summary>毎フレーム呼ばれる。一覧や紐づけ、ロビーの人数が変わっていたら作り直す</summary>
    internal static void UpdateDiscordPanel()
    {
        if (!DiscordMode || !tab || !tab.isActiveAndEnabled) return;
        var players = DiscordAutoMute.LobbyPlayers().Count;
        if (builtVersion == DiscordAutoMute.Version && builtPlayers == players) return;
        BuildDiscordPanel();
    }

    static void BuildDiscordPanel()
    {
        ClearDiscordPanel();
        builtVersion = DiscordAutoMute.Version;
        var players = DiscordAutoMute.LobbyPlayers();
        builtPlayers = players.Count;

        // 上の段: 更新・設定ファイル・プリセットに戻る
        const float topY = 1.75f;
        var refresh = CreateButton(DiscordAutoMute.Refreshing ? GetString("DiscordLinkRefreshing") : GetString("DiscordLinkRefresh"),
            DiscordColor, new(-2.6f, topY), 0.6f, 1.2f, () =>
            {
                if (!CheckHost()) return;
                DiscordAutoMute.Refresh();
            });
        discordObjects.Add(refresh.gameObject);
        var open = CreateButton(GetString("OpenDiscordAutoMuteConfig"), NoLinkColor, new(0.4f, topY), 0.6f, 1.2f, () =>
        {
            if (!CheckHost()) return;
            DiscordAutoMute.OpenConfigFile();
        });
        discordObjects.Add(open.gameObject);
        var back = CreateButton(GetString("DiscordLinkBack"), EditColor, new(3.4f, topY), 0.6f, 1.2f, () => SetDiscordMode(false));
        discordObjects.Add(back.gameObject);

        // 2 段目: 名前が同じ人を紐づけ・自動ミュートのオン/オフ
        const float secondY = 1.15f;
        var byName = CreateButton(GetString("DiscordLinkByName"), AutoLinkColor, new(-2.6f, secondY), 0.6f, 1.2f, () =>
        {
            if (!CheckHost()) return;
            DiscordAutoMute.LinkByName();
        });
        discordObjects.Add(byName.gameObject);
        var enabled = DiscordAutoMute.IsEnabled;
        var toggle = CreateButton(string.Format(GetString("DiscordAutoMuteToggle"), enabled ? "<b>ON</b>" : "OFF"),
            enabled ? AutoLinkColor : DeleteColor, new(0.4f, secondY), 0.6f, 1.2f, () =>
            {
                if (!CheckHost()) return;
                DiscordAutoMute.ToggleEnabled();
            });
        discordObjects.Add(toggle.gameObject);

        // 状態の説明
        var linked = players.Count(p => DiscordAutoMute.Links.ContainsKey(p.id));
        var status = DiscordAutoMute.LastRefresh is { } t
            ? string.Format(GetString("DiscordLinkStatus"), DiscordAutoMute.VcMembers.Count, linked, players.Count, t.ToString("HH:mm:ss"))
            : string.Format(GetString("DiscordLinkStatusNoRefresh"), linked, players.Count);
        if (DiscordAutoMute.BotStatusText is { Length: > 0 } botStatus) status += "\n" + botStatus;
        PanelLabel(status, new(4.9f, 1.15f), 2.2f);
        PanelLabel(GetString("DiscordLinkLegend"), new(1.1f, -4.05f), 1.8f);

        // 左の 2 列にロビーにいる人、右の 2 列に VC にいる人
        float[] lobbyX = [-3.05f, -0.45f];
        float[] vcXs = [2.55f, 5.15f];
        var vcX = (vcXs[0] + vcXs[1]) / 2f;
        const float rowTopY = 0.15f;
        const float rowSpacing = 0.54f;
        const int rowsPerColumn = 8;
        const float rowScale = 0.75f;
        const float rowWidth = 0.85f;

        // 見出し
        const float headerY = 0.62f;
        PanelLabel(GetString("DiscordLinkLobbyHeader"), new((lobbyX[0] + lobbyX[1]) / 2f, headerY), 2.4f);
        PanelLabel(GetString("DiscordLinkVcHeader"), new(vcX, headerY), 2.4f);

        // ロビーにいる人「名前 (色) → Discord の名前」
        if (selectedPlayer is { } sp && !players.Any(p => p.id == sp)) selectedPlayer = null;
        for (int i = 0; i < players.Count && i < rowsPerColumn * lobbyX.Length; i++)
        {
            var (playerId, name) = players[i];
            var x = lobbyX[i / rowsPerColumn];
            var y = rowTopY - rowSpacing * (i % rowsPerColumn);
            DiscordAutoMute.Links.TryGetValue(playerId, out var link);
            var colorId = PlayerCatch.GetPlayerById(playerId)?.Data?.DefaultOutfit?.ColorId;
            var colorName = colorId is { } c ? $" ({Palette.GetColorName(c)})" : "";

            string linkText;
            Color32 color;
            if (link == null)
            {
                linkText = GetString("DiscordLinkNone");
                color = NoLinkColor;
            }
            else if (!DiscordAutoMute.IsInVc(link.UserId) && DiscordAutoMute.LastRefresh != null)
            {
                linkText = $"{link.DisplayName} ({GetString("DiscordLinkNotInVc")})";
                color = NotInVcColor;
            }
            else
            {
                linkText = $"{link.DisplayName} ({GetString(link.Auto ? "DiscordLinkAuto" : "DiscordLinkManual")})";
                color = link.Auto ? AutoLinkColor : ManualLinkColor;
            }
            if (selectedPlayer == playerId) color = SelectedColor;

            var row = CreateButton($"{name}{colorName}\n<size=75%>→ {linkText}</size>", color, new(x, y), rowScale, rowWidth, () =>
            {
                if (!CheckHost()) return;
                SelectPlayer(playerId, name);
            });
            discordObjects.Add(row.gameObject);

            if (link != null)
            {
                var unlink = CreateButton(GetString("DiscordLinkRemove"), DeleteColor, new(x, y), 0.45f, 0.6f, () =>
                {
                    if (!CheckHost()) return;
                    DiscordAutoMute.SetLink(playerId, name, null);
                });
                PlaceInsideLeft(unlink, row);
                discordObjects.Add(unlink.gameObject);
            }
        }

        // VC にいる人「Discord の名前 → 紐づいている人」
        var vc = DiscordAutoMute.VcMembers;
        if (selectedVc != null && !vc.Any(m => m.Id == selectedVc)) selectedVc = null;
        if (vc.Count == 0)
        {
            PanelLabel(GetString(DiscordAutoMute.LastRefresh == null ? "DiscordLinkNeedRefresh" : "DiscordLinkVcEmpty"), new(vcX, rowTopY), 2f);
        }
        // 2 列に入りきらない(16 人をこえる)ときはページに分けて、下のボタンで切り替える
        var perPage = rowsPerColumn * vcXs.Length;
        var vcPages = System.Math.Max(1, (vc.Count + perPage - 1) / perPage);
        vcPage = System.Math.Clamp(vcPage, 0, vcPages - 1);
        for (int i = vcPage * perPage; i < vc.Count && i < (vcPage + 1) * perPage; i++)
        {
            var member = vc[i];
            var index = i % perPage;
            var memberX = vcXs[index / rowsPerColumn];
            var y = rowTopY - rowSpacing * (index % rowsPerColumn);
            var linkedTo = DiscordAutoMute.Links.FirstOrDefault(kv => kv.Value.UserId == member.Id);
            string linkText;
            Color32 color;
            if (linkedTo.Value == null)
            {
                linkText = GetString("DiscordLinkNone");
                color = NoLinkColor;
            }
            else
            {
                var pname = players.FirstOrDefault(p => p.id == linkedTo.Key).name ?? linkedTo.Value.PlayerName;
                linkText = $"{pname} ({GetString(linkedTo.Value.Auto ? "DiscordLinkAuto" : "DiscordLinkManual")})";
                color = linkedTo.Value.Auto ? AutoLinkColor : ManualLinkColor;
            }
            if (selectedVc == member.Id) color = SelectedColor;
            var row = CreateButton($"{member.DisplayName}\n<size=75%>→ {linkText}</size>", color, new(memberX, y), rowScale, rowWidth, () =>
            {
                if (!CheckHost()) return;
                SelectVc(member);
            });
            discordObjects.Add(row.gameObject);
        }
        if (vcPages > 1)
        {
            var pagerY = rowTopY - rowSpacing * rowsPerColumn + 0.1f;
            var prev = CreateButton(GetString("DiscordLinkPrevPage"), NoLinkColor, new(vcX - 1.05f, pagerY), 0.45f, 0.6f, () =>
            {
                vcPage = (vcPage + vcPages - 1) % vcPages;
                BuildDiscordPanel();
            });
            discordObjects.Add(prev.gameObject);
            PanelLabel($"{vcPage + 1}/{vcPages}", new(vcX, pagerY), 1.2f);
            var next = CreateButton(GetString("DiscordLinkNextPage"), NoLinkColor, new(vcX + 1.05f, pagerY), 0.45f, 0.6f, () =>
            {
                vcPage = (vcPage + 1) % vcPages;
                BuildDiscordPanel();
            });
            discordObjects.Add(next.gameObject);
        }
    }
    /// <summary>VC にいる人の一覧で表示しているページ</summary>
    static int vcPage;

    /// <summary>
    /// パネルの文字。元の説明文を複製して作るが、元は隠しているので複製も表示し直す。
    /// 真ん中ぞろえで、position が文字の中心になる
    /// </summary>
    static TextMeshPro PanelLabel(string text, Vector2 position, float fontSize)
    {
        var label = CreateLabel(text, position);
        label.gameObject.SetActive(true);
        label.alignment = TextAlignmentOptions.Center;
        label.enableWordWrapping = false;
        label.overflowMode = TextOverflowModes.Overflow;
        label.fontSizeMin = label.fontSizeMax = label.fontSize = fontSize;
        discordObjects.Add(label.gameObject);
        return label;
    }

    /// <summary>選んでいるロビーの人・VC の人(両方そろったら紐づける)</summary>
    static byte? selectedPlayer;
    static string selectedVc;

    static void SelectPlayer(byte playerId, string name)
    {
        if (selectedVc != null)
        {
            var member = DiscordAutoMute.VcMembers.FirstOrDefault(m => m.Id == selectedVc);
            selectedVc = null;
            selectedPlayer = null;
            if (member != null) DiscordAutoMute.SetLink(playerId, name, member);
            BuildDiscordPanel();
            return;
        }
        selectedPlayer = selectedPlayer == playerId ? null : playerId;
        BuildDiscordPanel();
    }

    static void SelectVc(DiscordAutoMute.VcMember member)
    {
        if (selectedPlayer is { } playerId)
        {
            var name = DiscordAutoMute.LobbyPlayers().FirstOrDefault(p => p.id == playerId).name;
            selectedVc = null;
            selectedPlayer = null;
            if (name != null) DiscordAutoMute.SetLink(playerId, name, member);
            BuildDiscordPanel();
            return;
        }
        selectedVc = selectedVc == member.Id ? null : member.Id;
        BuildDiscordPanel();
    }
}
