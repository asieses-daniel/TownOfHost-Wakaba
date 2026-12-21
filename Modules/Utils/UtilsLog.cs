using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Data;
using System.Diagnostics;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

using TownOfHost.Roles.Core;
using static TownOfHost.Utils;
using static TownOfHost.Translator;
using static TownOfHost.PlayerCatch;
using static TownOfHost.UtilsRoleText;

namespace TownOfHost
{
    #region  OutputLog
    public static class UtilsOutputLog
    {
        public static DirectoryInfo GetLogFolder(bool auto = false)
        {
            var folder = Directory.CreateDirectory($"{Application.persistentDataPath}/{Main.DataFolderName}/Logs");
            if (auto)
            {
                folder = Directory.CreateDirectory($"{folder.FullName}/AutoLogs");
            }
            return folder;
        }
        public static void DumpLog()
        {
            if (Main.IsAndroid()) return;
            if (Main.GameCount == 0 && !GameStates.IsNotJoined)
            {
                var logger = Logger.Handler("DumpLog");
                logger.Info("------------基本設定------------");
                var tmp = GameOptionsManager.Instance.CurrentGameOptions.ToHudString(GameData.Instance ? GameData.Instance.PlayerCount : 10).Split("\r\n").Skip(1).SkipLast(12);
                foreach (var t in tmp) logger.Info(t);
                logger.Info("------------詳細設定------------");
                foreach (var o in OptionItem.AllOptions.Where(o => o is not ObjectOptionitem))
                    if (!o.IsHiddenOn(Options.CurrentGameMode) && (o.Parent == null ? !o.GetString().Equals("0%") : o.Parent.InfoGetBool()) && o.IsEnabled.Invoke())
                        logger.Info($"{(o.Parent == null ? o.Name.PadRightV2(40) : $"┗ {o.Name}".PadRightV2(41))}:{o.GetTextString().RemoveSN().RemoveHtmlTags()}");
            }
            var logs = GetLogFolder();
            var filename = CopyLog(logs.FullName);
            OpenDirectory(filename);
            if (PlayerControl.LocalPlayer != null)
                SendMessage(GetString("Message.LogsSavedInLogsFolder"));
        }
        public static void SaveNowLog()
        {
            if (Main.IsAndroid()) return;
            var logs = GetLogFolder(true);
            // 3日以上前のログを削除 /* 元は7だけど、7も保存しててもなので...*/
            logs.EnumerateFiles().Where(f => f.CreationTime < DateTime.Now.AddDays(-3)).ToList().ForEach(f => f.Delete());
            CopyLog(logs.FullName);
        }
        public static string CopyLog(string path)
        {
            if (Main.IsAndroid()) return "";
            string t = DateTime.Now.ToString("yyyy-MM-dd_HH.mm.ss");
            string subver = CredentialsPatch.Subver.RemoveHtmlTags();
            if (subver != "") subver = $"({subver})";
            string fileName = $"{path}/{Main.DataFolderName}-v{Main.PluginVersion}{subver}-{t}.log";
            FileInfo file = new(@$"{Environment.CurrentDirectory}/BepInEx/LogOutput.log");
            var logFile = file.CopyTo(fileName);
            return logFile.FullName;
        }
        public static void OpenLogFolder()
        {
            if (Main.IsAndroid()) return;
            var logs = GetLogFolder(true);
            OpenDirectory(logs.FullName);
        }
        public static void OpenDirectory(string path)
        {
            Process.Start("Explorer.exe", $"/select,{path}");
        }
    }
    #endregion
    #region  GameLog
    public static class UtilsGameLog
    {
        /// <summary>
        /// AfterMeetingTaskが呼ばれた時に更新される。<br/>
        /// ゲーム開始時は1。
        /// </summary>
        public static int day;
        public static Dictionary<byte, string> LastLog = new();
        public static Dictionary<byte, string> LastLogRole = new();
        public static Dictionary<byte, string> LastLogPro = new();
        public static Dictionary<byte, string> LastLogSubRole = new();
        public static Dictionary<byte, string> LastLogLoveRole = new();
        public static string GetLogtext(byte pc)
        {
            var longestNameByteCount = Main.AllPlayerNames?.Values?.Select(name => name.GetByteCount())?.OrderByDescending(byteCount => byteCount)?.FirstOrDefault() ?? 10;

            var name = LastLog.TryGetValue(pc, out var log) ? log : "??";
            var pro = LastLogPro.TryGetValue(pc, out var prog) ? prog : "(??)";
            var role = LastLogRole.TryGetValue(pc, out var rolelog) ? rolelog : "???";
            var addon = "??";
            addon = LastLogLoveRole.TryGetValue(pc, out var m) ? m : "";

            return name + pro + "：" + GetVitalText(pc, true, false) + " " + role + addon;
        }
        public static string SummaryTexts(byte id)
        {
            try
            {
                var builder = new StringBuilder();
                // 全プレイヤー中最長の名前の長さからプレイヤー名の後の水平位置を計算する
                // 1em ≒ 半角2文字
                // 空白は0.5emとする
                // SJISではアルファベットは1バイト，日本語は基本的に2バイト
                var longestNameByteCount = Main.AllPlayerNames.Values.Select(name => name.GetByteCount()).OrderByDescending(byteCount => byteCount).FirstOrDefault();
                //最大11.5emとする(★+日本語10文字分+半角空白)
                var pos = Math.Min(((float)longestNameByteCount / 2) + 1.5f /* ★+末尾の半角空白 */ , 11.5f);
                builder.Append(ColorString(Main.PlayerColors[id], Main.AllPlayerNames[id]));
                builder.AppendFormat("<pos={0}em>", pos).Append(GetProgressText(id, ShowManegementText: false, gamelog: true)).Append("</pos>");
                // "(00/00) " = 4em
                pos += 6f;
                builder.AppendFormat("<pos={0}em>", pos).Append(GetVitalText(id, true)).Append("</pos>");
                // "Lover's Suicide " = 8em
                // "回線切断 " = 4.5em
                pos += DestroyableSingleton<TranslationController>.Instance.currentLanguage.languageID == SupportedLangs.English ? 8.5f : 5f;
                builder.AppendFormat("<pos={0}em>", pos);
                var role = GetTrueRoleName(id);
                if (LastLogRole.ContainsKey(id))
                    role = LastLogRole[id];
                role = Regex.Replace(role, "<b>", "");
                role = Regex.Replace(role, "</b>", "");
                builder.Append(role);
                builder.Append(LastLogSubRole.TryGetValue(id, out var m) ? m : GetSubRolesText(id, mark: true));
                builder.Append("</pos>");
                return builder.ToString();
            }
            catch (Exception ex)
            {
                Logger.Error($"{ex}", "SummaryTexts");
                return "???";
            }
        }
        /// <summary> WinnerTextを生成します </summary>
        /// <returns>CustomWinnerText,CustomWinnerColor,WinText,barColor,winColorの順に返します</returns>
        public static (string, string, string, Color, Color) GetWinnerText(string WinText = "", Color barColor = new Color(), Color winColor = new Color(), List<byte> winnerList = null)
        {
            string CustomWinnerText = "";
            StringBuilder AdditionalWinnerText = new(32);
            var CustomWinnerColor = GetRoleColorCode(CustomRoles.Crewmate);

            winnerList ??= Main.winnerList;

            if ((int)CustomWinnerHolder.WinnerTeam < 1000)
            {
                var winnerRole = (CustomRoles)CustomWinnerHolder.WinnerTeam;
                if (winnerRole >= 0)
                {
                    CustomWinnerText = GetRoleName(winnerRole);
                    CustomWinnerColor = GetRoleColorCode(winnerRole);
                    if (winnerRole.IsNeutral())
                    {
                        barColor = GetRoleColor(winnerRole);
                    }
                }
            }
            if (AmongUsClient.Instance.AmHost && PlayerState.GetByPlayerId(0).MainRole == CustomRoles.GM)
            {
                WinText = "Game Over";
                winColor =
                barColor = GetRoleColor(CustomRoles.GM);
            }
            switch (CustomWinnerHolder.WinnerTeam)
            {
                //通常勝利
                case CustomWinner.Crewmate:
                    barColor = Palette.CrewmateBlue;
                    CustomWinnerColor = GetRoleColorCode(CustomRoles.Crewmate);
                    break;
                //特殊勝利
                case CustomWinner.Lovers: barColor = GetRoleColor(CustomRoles.Lovers); break;
                case CustomWinner.PureLovers: barColor = GetRoleColor(CustomRoles.PureLovers); break;
                case CustomWinner.TaskPlayerB:
                    if (winnerList.Count is 0) break;
                    if (winnerList.Count == 1)
                        if (TaskBattle.IsRTAMode)
                        {
                            WinText = "Game Over";
                            CustomWinnerText = $"{GetString("TaskBattle_Time")}: {HudManagerPatch.GetTaskBattleTimer().Replace(" : ", "：")}<size=0>";
                        }
                        else
                        { CustomWinnerText = Main.AllPlayerNames[winnerList[0]] + $"({HudManagerPatch.GetTaskBattleTimerNonRta().Replace(" : ", "：")})"; }
                    else
                    {
                        foreach (var (team, players) in TaskBattle.TaskBattleTeams)
                        {
                            if (players.Contains(winnerList[0]))
                            {
                                CustomWinnerText = string.Format(GetString("Team2"), team);
                                break;
                            }
                        }
                    }
                    break;
                //廃村処理
                case CustomWinner.Draw:
                    WinText = GetString("ForceEnd");
                    winColor = Color.white;
                    barColor = Color.gray;
                    CustomWinnerText = GetString("ForceEndText");
                    CustomWinnerColor = StringHelper.ColorCode(Color.gray);
                    break;
                //全滅
                case CustomWinner.None:
                    WinText = "";
                    winColor = Color.black;
                    barColor = Color.gray;
                    CustomWinnerText = GetString("EveryoneDied");
                    CustomWinnerColor = StringHelper.ColorCode(Color.gray);
                    break;
            }

            foreach (var role in CustomWinnerHolder.AdditionalWinnerRoles)
            {
                AdditionalWinnerText.Append('＆').Append(ColorString(GetRoleColor(role), GetRoleName(role)));
            }
            if (CustomWinnerHolder.WinnerTeam is not CustomWinner.Draw and not CustomWinner.None and not CustomWinner.OneLove)
            {
                CustomWinnerText = $"<{CustomWinnerColor}>{CustomWinnerText}{AdditionalWinnerText}{GetString("Win")}</color>";
            }
            else
            {
                CustomWinnerText = $"<{CustomWinnerColor}>{CustomWinnerText}";
            }

            return (CustomWinnerText, CustomWinnerColor, WinText, barColor, winColor);
        }
        public static StringBuilder GetRTAText(List<byte> winnerList = null)
        {
            var AddCommon = TaskBattle.NumCommonTasks.GetInt();
            var AddLong = TaskBattle.NumLongTasks.GetInt();
            var AddShort = TaskBattle.NumShortTasks.GetInt();
            if (!TaskBattle.TaskAddMode.GetBool())
                (AddCommon, AddLong, AddShort) = (0, 0, 0);
            StringBuilder sb = new();
            winnerList ??= Main.winnerList;

            if (!(CustomWinnerHolder.WinnerTeam is CustomWinner.None or CustomWinner.Draw))
                sb.Append($"{GetString("TaskPlayerB")}:\n　{Main.AllPlayerNames.GetValueOrDefault(TaskBattle.RTAPlayerId, "?")}");

            sb.Append($"\n{GetString("TaskCount")}:")
            .Append($"\n　{GetString(StringNames.GameCommonTasks)}: {Main.NormalOptions.NumCommonTasks}{$"{(AddCommon > 0 ? $"+ {AddCommon} * {TaskBattle.MaxAddCount.GetInt()}" : "")}"}")
            .Append($"\n　{GetString(StringNames.GameLongTasks)}: {Main.NormalOptions.NumLongTasks}{$"{(AddLong > 0 ? $"+ {AddLong} * {TaskBattle.MaxAddCount.GetInt()}" : "")}"}")
            .Append($"\n　{GetString(StringNames.GameShortTasks)}: {Main.NormalOptions.NumShortTasks}{$"{(AddShort > 0 ? $"+ {AddShort} * {TaskBattle.MaxAddCount.GetInt()}" : "")}"}")
            .Append($"\n{GetString("TaskBattle_Time")}: {HudManagerPatch.GetTaskBattleTimer()}")
            .Append($"\n{GetString(StringNames.GameMapName)}: {(MapNames)Main.NormalOptions.MapId}")
            .Append($"\n{GetString(StringNames.GamePlayerSpeed)} : {Main.NormalOptions.PlayerSpeedMod}")
            .Append($"\nSpawn:{TaskBattle.roomname}")
            .Append(Options.DisableTasks.GetBool() ? $"\n・{GetString("DisableTasks")}" : "")
            .Append(Options.UploadDataIsLongTask.GetBool() ? $"\n・{GetString("UploadDataIsLongTask")}" : "")
            .Append($"\n{GetString("Vent")}: " + GetString(TaskBattle.TaskBattleCanVent.GetBool() ? "On" : "Off"));//マップの設定なども記載しなければならない
            if (TaskBattle.TaskBattleCanVent.GetBool())
                sb.Append($"\n　クールダウン:{TaskBattle.TaskBattleVentCooldown.GetFloat()}");
            if (TaskBattle.AllMapMode.GetBool())
            {
                foreach (var mapdata in TaskBattle.Maptimer)
                {
                    var timer = mapdata.Value;
                    int hours = (int)timer / 3600;
                    int minutes = (int)timer % 3600 / 60;
                    int seconds = (int)timer % 60;
                    int milliseconds = (int)(timer % 1 * 1000);

                    sb.Append($"\n{(MapNames)mapdata.Key}  => " + (hours > 0
                            ? string.Format("{0:00} : {1:00} : {2:00}.{3:000}", hours, minutes, seconds, milliseconds)
                            : string.Format("{0:00} : {1:00}.{2:000}", minutes, seconds, milliseconds)));
                }
            }
            return sb;
        }
        public static void ShowLastResult(byte PlayerId = byte.MaxValue, bool IsMonochrome = false)
        {
            if (AmongUsClient.Instance.IsGameStarted)
            {
                SendMessage(GetString("CantUse.lastresult"), PlayerId);
                return;
            }
            var sb = new StringBuilder();

            var winnerColor = ((CustomRoles)CustomWinnerHolder.WinnerTeam).GetRoleInfo()?.RoleColor ?? GetRoleColor((CustomRoles)CustomWinnerHolder.WinnerTeam);

            sb.Append("""<align="center">""");
            sb.Append(GetString("LastResult")).Append("</size>");
            sb.Append('\n').Append("<size=80%>").Append(SetEverythingUpPatch.LastWinsText.RemoveSizeTags());
            sb.Append("</align>");

            sb.Append("<size=65%>\n");
            List<byte> cloneRoles = new(PlayerState.AllPlayerStates.Keys);

            foreach (var pc in cloneRoles) if (GetPlayerById(pc) == null) continue;

            var count = 0;
            foreach (var id in Main.winnerList)
            {
                sb.Append($"\n★ ").Append(GetLogtext(id));
                cloneRoles.Remove(id);
                count++;
            }
            foreach (var id in cloneRoles)
            {
                sb.Append($"\n　 ").Append(GetLogtext(id));
                count++;
            }
            sb.Append("</color>   ~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~\n");
            sb.Append(string.Format(GetString("Result.Task"), Main.Alltask));
            var text = sb.ToString().RemoveDeltext("<b>").RemoveDeltext("</b>");
            if (Options.ExChatMonochrome.GetBool() || IsMonochrome) text = text.RemoveColorTags();
            SendMessage(text, PlayerId, checkl: true, setsize: true);
        }
        public static void ShowKillLog(byte PlayerId = byte.MaxValue, bool IsMonochrome = false)
        {
            if (GameStates.IsInGame)
            {
                SendMessage(GetString("CantUse.killlog"), PlayerId);
                return;
            }
            var mes = new StringBuilder();
            mes.Append($"{GetString("GameLog")}\n{gamelog}");
            var last = GameLog.Values.LastOrDefault();
            foreach (var log in GameLog)
            {
                mes.Append(log.Value);

                if ((last ?? "??") == log.Value)
                {
                    var meg = GetString($"{(CustomRoles)CustomWinnerHolder.WinnerTeam}") + GetString("Team") + GetString("Win");
                    var winnerColor = ((CustomRoles)CustomWinnerHolder.WinnerTeam).GetRoleInfo()?.RoleColor ?? GetRoleColor((CustomRoles)CustomWinnerHolder.WinnerTeam);

                    switch (CustomWinnerHolder.WinnerTeam)
                    {
                        case CustomWinner.Draw: meg = GetString("ForceEnd"); break;
                        case CustomWinner.None: meg = GetString("EveryoneDied"); break;
                    }

                    var Star = "★";
                    var send = mes.ToString() + "\n\n" + $"{Star}{meg}{Star}".Color(winnerColor);

                    if (Options.ExChatMonochrome.GetBool() || IsMonochrome) send = send.RemoveColorTags();
                    SendMessage(send.RemoveDeltext("<b>").RemoveDeltext("</b>"), PlayerId, checkl: true, setsize: true);
                    break;
                }
            }
        }
        public static void Reset()
        {
            Main.showkillbutton = false;
            day = 1;
            Main.ShowRoleIntro = true;
            Main.IsActiveSabotage = false;
            Main.SabotageActivetimer = 0;
            Main.ForcedGameEndColl = 0;
            Main.GameCount++;
            Main.CanUseAbility = false;
            GameLog = new();
            TodayLog = "";
            var startgametext = string.Format(GetString("log.Start"), Main.GameCount);
            AddGameLogsub($"<size=60%>{DateTime.Now:HH.mm.ss} [Start]{startgametext}\n" + string.Format(GetString("Message.Day").RemoveDeltext("【").RemoveDeltext("】"), day).Color(Palette.Orange));
        }
        public static void WriteGameLog()
        {
            if (!GameLog.TryAdd(day, TodayLog))
            {
                Logger.Info("なんかTryAddが失敗に終わったよ!", "WriteGameLog");
            }
            else if (GameLog.TryGetValue(day, out var Oldlog))
            {
                if (Oldlog != TodayLog)
                {
                    GameLog[day] = Oldlog + TodayLog;
                }
            }
            TodayLog = "";
        }
        public static string gamelog;
        static string TodayLog;
        public static Dictionary<int, string> GameLog = new();
        public static void AddGameLog(string Name, string Meg) => TodayLog += $"\n[{Name}]　" + Meg;
        public static void AddGameLogsub(string Meg) => TodayLog += Meg;
    }
    #endregion
    #region WebHook
    public static class UtilsWebHook
    {
        /// <summary>
        /// TOHW: 試合結果を文字にする(勝った陣営と、終了時の役職一覧)。ウェブフックで画像と一緒に送る
        /// </summary>
        public static string ResultText()
        {
            string Plain(string t) => (t ?? "").RemoveHtmlTags().Trim();
            // 等幅で見たときの幅(全角 = 2、半角 = 1)
            int Width(string t) => t.Sum(ch => ch < 0x100 || (ch >= 0xff61 && ch <= 0xff9f) ? 1 : 2);
            // 幅がそろうよう、後ろを空白で埋める(全角の空白で埋め、1 つ余ったら半角の空白)
            string Pad(string t, int width)
            {
                var rest = width - Width(t);
                if (rest <= 0) return t;
                return t + new string('　', rest / 2) + (rest % 2 == 1 ? " " : "");
            }

            var sb = new StringBuilder();
            // 【試合結果】エアシップ　2026/12/20 21:30
            var map = GetString("WebhookMap." + (MapNames)Main.NormalOptions.MapId);
            sb.Append('【').Append(GetString("LastResult")).Append('】').Append(map).Append('　')
              .Append(DateTime.Now.ToString("yyyy/MM/dd HH:mm")).Append('\n');
            // インポスター陣営の勝利：勝利者1、勝利者2
            var winners = Main.winnerList.Distinct()
                .Select(id => Main.AllPlayerNames.TryGetValue(id, out var n) ? n : "???");
            sb.Append(Plain(SetEverythingUpPatch.LastWinsText));
            var winnerNames = string.Join("、", winners);
            if (winnerNames.Length > 0) sb.Append('：').Append(winnerNames);
            sb.Append('\n');

            // 1 人ぶんの列: 名前・タスク・役職・生死
            var rows = new Dictionary<byte, (string name, string progress, string role, string vital)>();
            foreach (var id in PlayerState.AllPlayerStates.Keys)
            {
                var name = Main.AllPlayerNames.TryGetValue(id, out var n) ? n : "???";
                var progress = Plain(GetProgressText(id, ShowManegementText: false, gamelog: true)).Trim('(', ')', '（', '）', ' ');
                var role = UtilsGameLog.LastLogRole.TryGetValue(id, out var r) ? r : GetTrueRoleName(id);
                var sub = UtilsGameLog.LastLogSubRole.TryGetValue(id, out var m) ? m : GetSubRolesText(id, mark: true);
                rows[id] = (name, progress.Length > 0 ? $"（{progress}）" : "", Plain(role + sub), Plain(GetVitalText(id, true)));
            }
            var nameWidth = rows.Values.Select(r => Width(r.name)).DefaultIfEmpty(0).Max() + 2;
            var progressWidth = rows.Values.Select(r => Width(r.progress)).DefaultIfEmpty(0).Max();
            var roleWidth = rows.Values.Select(r => Width(r.role)).DefaultIfEmpty(0).Max() + 2;
            string Line(byte id)
            {
                var r = rows[id];
                return "　" + Pad(r.name, nameWidth) + Pad(r.progress, progressWidth) + Pad(r.role, roleWidth) + r.vital;
            }

            var groups = PlayerState.AllPlayerStates
                .OrderBy(kv => kv.Key)
                .GroupBy(kv => kv.Value.MainRole.GetCustomRoleTypes())
                .ToDictionary(g => g.Key, g => g.Select(kv => kv.Key).ToList());
            List<byte> Of(CustomRoleTypes type) => groups.TryGetValue(type, out var l) ? l : new();

            sb.Append('\n').Append("■ ").Append(GetString("TeamCrewmate")).Append('\n');
            foreach (var id in Of(CustomRoleTypes.Crewmate)) sb.Append(Line(id)).Append('\n');
            sb.Append('\n').Append("■ ").Append(GetString("TeamImpostor")).Append('\n');
            foreach (var id in Of(CustomRoleTypes.Impostor)) sb.Append(Line(id)).Append('\n');
            // マッドもインポスター陣営の中に、インポスターの後ろに並べる
            foreach (var id in Of(CustomRoleTypes.Madmate)) sb.Append(Line(id)).Append('\n');
            sb.Append('\n').Append("■ ").Append(GetString("WebhookResultNeutral")).Append('\n');
            foreach (var id in Of(CustomRoleTypes.Neutral)) sb.Append(Line(id)).Append('\n');

            var text = sb.ToString().TrimEnd();
            // Discord の1メッセージの上限(2000文字)に収める
            if (text.Length > 1990) text = text[..1990];
            return "```\n" + text + "\n```";
        }

        /// <summary>
        /// 集計用の試合結果(JSON)。result.json として添付し、Discord の bot で読み取れるよう、決まった形・英語のキーで送る。<br/>
        /// 形: {"type":"tohw-result","v":1,"version":..,"date":..,"map":..,"winner":..,
        ///      "players":[{"name":..,"team":"Crewmate|Impostor|Madmate|Neutral","role":..,"roleName":..,
        ///                  "win":true,"alive":true,"death":..,"deathOrder":1,"deathDay":1,"deathSec":..,"killer":..,"tasks":[済み,全部]}]}
        /// </summary>
        public static string ResultJson()
        {
            var players = PlayerState.AllPlayerStates.OrderBy(kv => kv.Key).Select(kv =>
            {
                var id = kv.Key;
                var state = kv.Value;
                var role = state.MainRole;
                var task = state.taskState;
                var p = new Dictionary<string, object>
                {
                    ["name"] = Main.AllPlayerNames.TryGetValue(id, out var n) ? n : "???",
                    ["team"] = role.GetCustomRoleTypes().ToString(),
                    ["role"] = role.ToString(),
                    ["roleName"] = GetRoleName(role).RemoveHtmlTags(),
                    ["win"] = Main.winnerList.Contains(id),
                    ["alive"] = !state.IsDead,
                };
                if (state.IsDead)
                {
                    p["death"] = state.DeathReason.ToString();
                    // 何番目に死んだか(1 = 最初)・何日目か・試合開始から何秒後か・誰に殺されたか
                    if (state.DeathOrder > 0)
                    {
                        p["deathOrder"] = state.DeathOrder;
                        p["deathDay"] = state.DeathDay;
                        p["deathSec"] = state.DeathSeconds;
                    }
                    var killerId = state.RealKiller.killerid;
                    if (killerId != byte.MaxValue && killerId != id && Main.AllPlayerNames.TryGetValue(killerId, out var killerName))
                        p["killer"] = killerName;
                }
                if (task != null && task.hasTasks) p["tasks"] = new[] { task.CompletedTasksCount, task.AllTasksCount };
                return p;
            }).ToList();
            var data = new Dictionary<string, object>
            {
                ["type"] = "tohw-result",
                ["v"] = 1,
                ["version"] = Main.PluginShowVersion,
                ["date"] = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:sszzz"),
                ["map"] = ((MapNames)Main.NormalOptions.MapId).ToString(),
                ["winner"] = CustomWinnerHolder.WinnerTeam.ToString(),
                ["players"] = players,
            };
            // 添付ファイル(result.json)として送るので、長さの上限はない。読みやすいよう改行を入れる
            return System.Text.Json.JsonSerializer.Serialize(data, new System.Text.Json.JsonSerializerOptions
            {
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                WriteIndented = true,
            });
        }
    }
}
    #endregion