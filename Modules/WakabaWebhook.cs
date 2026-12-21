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
/// TOHW: ロビーの設定の「配役設定をウェブフックへ送信」を押すと、
/// 今いる参加者と配役の設定を、YouTube の概要欄にそのまま貼れる形(視聴者向けの説明つき)でウェブフックへ送る。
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

    const string Line = "━━━━━━━━━━━━━━━━━━━━";
    static readonly string[] MapNamesEn = ["The Skeld", "MIRA HQ", "Polus", "dlekS ehT", "Airship", "The Fungle"];

    /// <summary>
    /// YouTube の概要欄にそのまま貼れる文章を作る。<br/>
    /// 配信を見に来た人(MODを知らない人も)向けに、遊び方・ルール・参加者・登場する役職とその説明を載せる。<br/>
    /// 概要欄には「&lt;」「&gt;」が使えないので、全角に置き換える
    /// </summary>
    static string CreateText()
    {
        var sb = new StringBuilder();
        var players = PlayerCatch.AllPlayerControls.ToArray();
        var opt = Main.NormalOptions;

        sb.Append(Line).Append('\n');
        sb.Append("🚀 Among Us MOD配信「").Append(Main.ModName).Append("」\n");
        sb.Append(Line).Append('\n');
        sb.Append("Among Us に MOD「").Append(Main.ModName).Append("」(v").Append(Main.PluginShowVersion).Append(")を入れて遊んでいます。\n");
        sb.Append("いつものクルーメイト・インポスターに加えて、特別な能力を持った役職が登場します。\n");
        sb.Append("誰がどの役職なのか、いっしょに推理しながら楽しんでください！\n");
        sb.Append("※役職は試合ごとにランダムで配られます。出現率が100%未満の役職は、出ないこともあります。\n");

        sb.Append("\n■ 基本ルール\n");
        var mapId = opt.MapId;
        sb.Append("・マップ：").Append(mapId < MapNamesEn.Length ? MapNamesEn[mapId] : ((MapNames)mapId).ToString()).Append(RandomSpawnText()).Append('\n');
        sb.Append("・人数：").Append(players.Length).Append("人(うちインポスター ").Append(opt.NumImpostors).Append("人)\n");
        sb.Append("・キルクール：").Append(opt.KillCooldown).Append("秒\n");
        sb.Append("・緊急会議：1人").Append(opt.NumEmergencyMeetings).Append("回まで\n");
        sb.Append("・会議：").Append(opt.DiscussionTime + opt.VotingTime).Append("秒\n");
        sb.Append("・タスク：通常 ").Append(opt.NumCommonTasks).Append(" / ロング ").Append(opt.NumLongTasks).Append(" / ショート ").Append(opt.NumShortTasks).Append('\n');

        // 設定で参加者の一覧を載せないこともできる
        if (Options.WebhookShowPlayers.GetBool())
        {
            sb.Append("\n■ 参加者(").Append(players.Length).Append("人)\n");
            sb.Append("※敬称略\n");
            foreach (var pc in players.OrderBy(pc => pc.PlayerId))
            {
                var name = Main.AllPlayerNames.TryGetValue(pc.PlayerId, out var n) ? n : pc.Data?.PlayerName;
                sb.Append("・").Append(Clean(name)).Append('\n');
            }
        }

        sb.Append("\n■ 登場する役職\n");
        if (Options.EnableGM.GetBool())
            sb.Append("・").Append(Clean(GetRoleName(CustomRoles.GM))).Append("：ゲームには参加せず、見守る進行役\n");

        var roles = EnumHelper.GetAllValues<CustomRoles>()
            .Where(role => role is not (CustomRoles.GM or CustomRoles.NotAssigned))
            .Where(role => !role.IsVanilla() && role.IsEnable())
            .ToArray();
        void AppendGroup(string title, string howToWin, IEnumerable<CustomRoles> group)
        {
            var list = group.ToArray();
            if (list.Length == 0) return;
            sb.Append("\n【").Append(title).Append("】\n");
            if (howToWin != "") sb.Append("　").Append(howToWin).Append('\n');
            foreach (var role in list)
            {
                // 役職どうしの間は1行あけて読みやすくする
                if (role != list[0]) sb.Append('\n');
                sb.Append("・").Append(Clean(role.GetCombinationName(false))).Append(" ×").Append(role.GetCount());
                var chance = role.GetChance();
                if (chance < 100) sb.Append("(出現率").Append(chance).Append("%)");
                sb.Append('\n');
                var (summary, abilities) = Description(role);
                if (summary != "") sb.Append("　└ ").Append(summary).Append('\n');
                if (abilities.Count > 0)
                {
                    sb.Append("　▼ 能力\n");
                    foreach (var ability in abilities) sb.Append("　　・").Append(ability).Append('\n');
                }
                var settings = new StringBuilder();
                if (Options.CustomRoleSpawnChances.TryGetValue(role, out var spawnOption)) AppendRoleOptions(settings, spawnOption, 0);
                if (settings.Length > 0) sb.Append("　▼ 設定\n").Append(settings);
            }
        }
        IEnumerable<CustomRoles> RolesOf(CustomRoleTypes type) => roles.Where(role => !role.IsSubRole() && role.GetCustomRoleTypes() == type);
        AppendGroup("インポスター陣営", "クルーを減らしてクルーと同じ人数になるか、サボタージュを成功させれば勝ち", RolesOf(CustomRoleTypes.Impostor));
        AppendGroup("マッドメイト", "インポスターの味方をするクルー。インポスターが勝てば勝ち", RolesOf(CustomRoleTypes.Madmate));
        AppendGroup("クルー陣営", "タスクを全部終わらせるか、インポスターを全員追放すれば勝ち", RolesOf(CustomRoleTypes.Crewmate));
        AppendGroup("第三陣営", "クルーともインポスターとも違う、自分だけの勝ち方を目指す", RolesOf(CustomRoleTypes.Neutral));
        AppendGroup("属性", "役職とは別に、追加でつく効果", roles.Where(role => role.IsSubRole()));

        sb.Append('\n').Append(Line).Append('\n');
        // 配信の概要欄に載せるので、「死」の字は使わず「○」で伏せる
        return sb.ToString().Replace("死", "○").TrimEnd();
    }

    /// <summary>
    /// ランダムスポーンが入っていれば「（ランダムスポーン：カフェテリア・武器庫）」のように、
    /// どの場所に湧くかを返す。入っていなければ ""
    /// </summary>
    static string RandomSpawnText()
    {
        if (!RandomSpawn.IsRandomSpawn()) return "";
        if (RandomSpawn.CheckCustomSpawn()) return "（ランダムスポーン：独自に決めた場所）";

        OptionItem mapOption = Main.NormalOptions.MapId switch
        {
            0 => Options.RandomSpawnSkeld,
            1 => Options.RandomSpawnMira,
            2 => Options.RandomSpawnPolus,
            4 => Options.RandomSpawnAirship,
            5 => Options.RandomSpawnFungle,
            _ => null
        };
        var rooms = mapOption?.Children
            .Where(room => room.GetBool())
            .Select(room => Clean(room.GetName(true)).RemoveSN().Trim())
            .Where(name => name != "")
            .ToArray() ?? [];
        return rooms.Length > 0 ? $"（ランダムスポーン：{string.Join("・", rooms)}）" : "（ランダムスポーン）";
    }

    /// <summary>
    /// 役職ごとの設定(クールダウン・使える回数など)を「　　◦ 名前：値」で並べる。<br/>
    /// オンになっている設定の下の設定は、1段ずつ下げて出す
    /// </summary>
    static void AppendRoleOptions(StringBuilder sb, OptionItem option, int depth)
    {
        foreach (var child in option.Children)
        {
            if ((child as ObjectOptionitem)?.IsHedderObject is true) continue;
            if (!child.IsEnabled()) continue;
            if (child.Name is "Maximum" or "FixedRole" or "%roleTypes%Maximum") continue;
            // 属性を配る設定は、オフのときは出さない
            if (child.Name.StartsWith("Give") && !child.GetBool()) continue;

            var name = Clean(child.GetName(true)).RemoveSN().Trim();
            var value = Clean(child.GetTextString()).RemoveSN().Trim();
            if (name == "") continue;
            sb.Append(new string('　', depth + 2)).Append("◦ ").Append(name).Append("：").Append(value).Append('\n');
            if (child.GetBool()) AppendRoleOptions(sb, child, depth + 1);
        }
    }

    /// <summary>
    /// 役職の説明を、最初の1文(どんな役職か)と、そのあとの能力の説明に分ける。<br/>
    /// 「～は設定できる。」の行は「▼ 設定」と重なるので出さない
    /// </summary>
    static (string Summary, List<string> Abilities) Description(CustomRoles role)
    {
        var key = $"{role}InfoLong";
        var text = GetString(key);
        var abilities = new List<string>();
        if (string.IsNullOrWhiteSpace(text) || text.Contains(key)) return ("", abilities);

        text = UseModButtonName(role, text);
        var lines = new List<string>();
        // 「\n」の文字のままのことがあるので、改行にそろえてから分ける
        foreach (var raw in text.Replace("\\n", "\n").Split('\n'))
        {
            var line = Clean(raw).Trim();
            // 「(属性):」のような見出しだけの行は飛ばす
            if (line == "" || (line.StartsWith("(") && (line.EndsWith(":") || line.EndsWith(")")))) continue;
            // 「、」で終わる行は文の途中で折り返しているので、次の行とつなげる
            if (lines.Count > 0 && lines[^1].EndsWith("、")) lines[^1] += line;
            else lines.Add(line);
        }
        if (lines.Count == 0) return ("", abilities);

        foreach (var line in lines.Skip(1))
        {
            if (line.EndsWith("設定できる。") || line.EndsWith("設定できる")) continue;
            abilities.Add(line);
        }
        return (lines[0], abilities);
    }

    /// <summary>
    /// MOD を入れている人の画面ではボタンの名前が変わっているので、説明の中のボタンを
    /// 「飲み会ボタン（ファントムボタン）」のように、MOD での名前(元のボタン)の形に書き換える
    /// </summary>
    static string UseModButtonName(CustomRoles role, string text)
    {
        var label = ModButtonName(role);
        if (label == "") return text;
        if (!label.EndsWith("ボタン")) label += "ボタン";
        // 「ワンクリック」はファントムボタンのことなので、どれも「ファントムボタン」にそろえてから書き換える
        return text
            .Replace("ファントムボタン(ワンクリック)", "ファントムボタン")
            .Replace("ワンクリックボタン", "ファントムボタン")
            .Replace("シェイプシフトボタン", $"{label}（シェイプシフトボタン）")
            .Replace("ファントムボタン", $"{label}（ファントムボタン）");
    }

    /// <summary>
    /// 役職が MOD で付けている能力ボタンの名前。付けていなければ ""。<br/>
    /// ロビーでは役職の実体がないので、コンストラクタを通さずに作った入れ物から名前だけ聞く
    /// </summary>
    static string ModButtonName(CustomRoles role)
    {
        var type = role.GetRoleInfo()?.ClassType;
        if (type == null) return "";
        var method = type.GetMethod(nameof(RoleBase.GetAbilityButtonText), Type.EmptyTypes);
        if (method == null || method.DeclaringType == typeof(RoleBase)) return "";
        try
        {
            var instance = (RoleBase)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
            var label = Clean(instance.GetAbilityButtonText()).Trim();
            return label is "" or "Invalid" ? "" : label;
        }
        catch
        {
            return "";
        }
    }

    /// <summary>色などのタグを消し、概要欄で使えない「&lt;」「&gt;」を全角にする</summary>
    static string Clean(string text)
        => (text ?? "").RemoveHtmlTags().Replace("<", "＜").Replace(">", "＞");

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
