using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using AmongUs.GameOptions;

using TownOfHost.Roles.Core;
using static TownOfHost.Translator;
using static TownOfHost.UtilsRoleText;

namespace TownOfHost.Modules;

/// <summary>
/// わかば村: ロビーの設定の「配役設定をウェブフックへ送信」を押すと、
/// 今いる参加者と配役の設定を YouTube の概要欄に貼れる形でウェブフックへ送る。
/// 送り先の URL は TOH_WAKABA_DATA/options.txt の SettingsWebHookUrl を使う
/// (試合の結果などを送る WebHookUrl とは別)。
/// </summary>
public static class WakabaWebhook
{
    static readonly HttpClient httpClient = new();
    /// <summary>Discord の1メッセージの上限(2000文字)より少し短くして分ける</summary>
    const int MaxLength = 1900;

    /// <summary>参加者と配役の設定を送る [ホストのみ]</summary>
    public static void SendGameSettings()
    {
        if (!AmongUsClient.Instance.AmHost || Main.IsAndroid()) return;

        ClientOptionsManager.CheckOptions();
        var url = ClientOptionsManager.SettingsWebhookUrl;
        if (string.IsNullOrWhiteSpace(url) || url == "none")
        {
            Logger.Warn("配役設定の送信先 URL が TOH_WAKABA_DATA/options.txt の SettingsWebHookUrl に設定されていないので送らない", nameof(WakabaWebhook));
            Logger.seeingame(GetString("WebhookNoUrl"));
            return;
        }

        string text;
        try
        {
            text = CreateText();
        }
        catch (Exception ex)
        {
            Logger.Exception(ex, nameof(WakabaWebhook));
            return;
        }
        // 送信を待つとゲームが止まるので、別のスレッドで送る
        _ = Task.Run(() => Post(url, text));
        Logger.seeingame(GetString("WebhookSent"));
    }

    /// <summary>YouTube の概要欄に貼れる文章を作る</summary>
    static string CreateText()
    {
        var sb = new StringBuilder();
        sb.Append("【").Append(Main.ModName).Append(" v").Append(Main.PluginShowVersion).Append("】 ").Append(DateTime.Now.ToString("yyyy/MM/dd HH:mm")).Append('\n');
        sb.Append(GetString("WebhookMap")).Append(": ").Append((MapNames)Main.NormalOptions.MapId).Append('\n');

        var players = PlayerCatch.AllPlayerControls.ToArray();
        sb.Append(GetString("WebhookPlayerCount")).Append(": ").Append(players.Length)
            .Append(" (").Append(GetString("WebhookImpostorCount")).Append(": ").Append(Main.NormalOptions.NumImpostors).Append(")\n");

        sb.Append("\n■").Append(GetString("WebhookPlayers")).Append('\n');
        foreach (var pc in players.OrderBy(pc => pc.PlayerId))
        {
            var name = Main.AllPlayerNames.TryGetValue(pc.PlayerId, out var n) ? n : pc.Data?.PlayerName;
            sb.Append("・").Append(name.RemoveHtmlTags()).Append('\n');
        }

        sb.Append("\n■").Append(GetString("WebhookRoles")).Append('\n');
        if (Options.EnableGM.GetBool()) sb.Append("・").Append(GetRoleName(CustomRoles.GM).RemoveHtmlTags()).Append('\n');

        var roles = EnumHelper.GetAllValues<CustomRoles>()
            .Where(role => role is not (CustomRoles.GM or CustomRoles.NotAssigned or CustomRoles.HASFox or CustomRoles.HASTroll))
            .Where(role => !role.IsVanilla() && role.IsEnable())
            .ToArray();
        void AppendGroup(string title, IEnumerable<CustomRoles> group)
        {
            var list = group.ToArray();
            if (list.Length == 0) return;
            sb.Append("[").Append(title).Append("]\n");
            foreach (var role in list)
            {
                sb.Append("・").Append(role.GetCombinationName(false).RemoveHtmlTags()).Append(" ×").Append(role.GetCount());
                var chance = role.GetChance();
                if (chance < 100) sb.Append(" (").Append(chance).Append("%)");
                sb.Append('\n');
            }
        }
        foreach (var type in new[] { CustomRoleTypes.Impostor, CustomRoleTypes.Madmate, CustomRoleTypes.Crewmate, CustomRoleTypes.Neutral })
            AppendGroup(GetString(type.ToString()).RemoveHtmlTags(), roles.Where(role => !role.IsSubRole() && role.GetCustomRoleTypes() == type));
        AppendGroup(GetString("Addons").RemoveHtmlTags(), roles.Where(role => role.IsSubRole()));

        return sb.ToString().TrimEnd();
    }

    /// <summary>長いときは行の区切りで分けて、順番に送る</summary>
    static async Task Post(string url, string text)
    {
        foreach (var part in Split(text))
        {
            try
            {
                using var content = new FormUrlEncodedContent(new Dictionary<string, string> { { "content", part } });
                using var response = await httpClient.PostAsync(url, content);
                if (!response.IsSuccessStatusCode)
                    Logger.Warn($"ウェブフックの送信に失敗: {(int)response.StatusCode}", nameof(WakabaWebhook));
            }
            catch (Exception ex)
            {
                Logger.Warn($"ウェブフックの送信に失敗: {ex.Message}", nameof(WakabaWebhook));
                return;
            }
        }
    }

    static IEnumerable<string> Split(string text)
    {
        var sb = new StringBuilder();
        foreach (var line in text.Split('\n'))
        {
            if (sb.Length > 0 && sb.Length + line.Length + 1 > MaxLength)
            {
                yield return sb.ToString();
                sb.Clear();
            }
            sb.Append(line.Length > MaxLength ? line[..MaxLength] : line).Append('\n');
        }
        if (sb.Length > 0) yield return sb.ToString();
    }
}
