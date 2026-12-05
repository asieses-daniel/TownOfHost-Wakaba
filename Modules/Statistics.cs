using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

using TownOfHost.Roles.Core;
using static TownOfHost.Translator;
using static TownOfHost.PlayerCatch;
using System;

namespace TownOfHost
{
    public class SaveStatistics
    {
        public static bool IsOldVersion = false;//過去バージョンで起動されているかの確認。データが壊れる可能性があるので統計しない。
        private static readonly string PATH = new($"{Application.persistentDataPath}/{Main.DataFolderName}/Statistics.txt");
        public static void SetLogFolder()
        {
            try
            {
                if (!Directory.Exists($"{Application.persistentDataPath}/{Main.DataFolderName}"))
                    Directory.CreateDirectory($"{Application.persistentDataPath}/{Main.DataFolderName}");
            }
            catch { }
        }

        public static void Save()
        {
            try
            {
                SetLogFolder();
                if (File.Exists($"{Application.persistentDataPath}/{Main.DataFolderName}/Statistics.txt"))
                {
                    File.Move($"{Application.persistentDataPath}/{Main.DataFolderName}/Statistics.txt", PATH);
                }
                if (IsOldVersion) return;

                if (Statistics.NowStatistics == null || Statistics.riset)
                {
                    var t = "";
                    t += $"0!";

                    foreach (var role in EnumHelper.GetAllValues<CustomRoles>())
                    {
                        var id = role.GetRoleInfo()?.ConfigId;
                        t += $"{id}$0$0&";
                    }
                    t += "!";
                    foreach (var kill in EnumHelper.GetAllValues<CustomDeathReason>())
                    {
                        t += $"{(int)kill}$0&";
                    }
                    t += "!";
                    foreach (var dei in EnumHelper.GetAllValues<CustomDeathReason>())
                    {
                        t += $"{(int)dei}$0&";
                    }
                    t += "!";
                    t += $"414";
                    t += $"!0!0";
                    t += "!";
                    foreach (var mo in EnumHelper.GetAllValues<CustomGameMode>())
                    {
                        t += $"{(int)mo}$0$0&";
                    }
                    t += $"!{Main.version}";
                    Main.SKey.Value = $"414";
                    Statistics.riset = false;
                    Logger.Info($"や<color>っ<size>ほ<line=ad>～！".RemoveHtmlTags(), "Statistics");
                    File.WriteAllText(PATH, t);

                    Statistics.NowStatistics = Load();
                    return;
                }

                {
                    var t = "";
                    t += $"{Statistics.NowStatistics.gamecount}!";

                    foreach (var role in Statistics.NowStatistics.Rolecount)
                    {
                        var id = role.Key.GetRoleInfo()?.ConfigId ?? -1;
                        if (id == -1 && role.Key is CustomRoles.Amanojaku or CustomRoles.AsistingAngel or CustomRoles.SKMadmate)
                        {
                            switch (role.Key)
                            {
                                case CustomRoles.Amanojaku: id = 19100; break;
                                case CustomRoles.AsistingAngel: id = 22000; break;
                                case CustomRoles.SKMadmate: id = CustomRoles.Madmate.GetRoleInfo().ConfigId; break;
                            }
                        }
                        t += $"{id}${role.Value.Item1}${role.Value.Item2}&";
                    }
                    t += "!";
                    foreach (var kill in Statistics.NowStatistics.Killcount)
                    {
                        t += $"{(int)kill.Key}${kill.Value}&";
                    }
                    t += "!";
                    foreach (var dei in Statistics.NowStatistics.diecount)
                    {
                        t += $"{(int)dei.Key}${dei.Value}&";
                    }
                    t += "!";
                    var a = IRandom.Instance.Next(0, 5000);
                    t += $"{a}";
                    t += $"!{Statistics.NowStatistics.task.Item1}!{Statistics.NowStatistics.task.Item2}";

                    t += "!";
                    foreach (var mode in Statistics.NowStatistics.gamemodecount)
                    {
                        t += $"{(int)mode.Key}${mode.Value.count}${mode.Value.win}&";
                    }
                    t += $"!{Main.version}";

                    File.WriteAllText(PATH, t);
                    Main.SKey.Value = $"{a}";
                }
            }
            catch
            {
                Logger.Error("Saveでエラー！", "Statistics");
            }
        }
        public static Statistics Load()
        {
            try
            {
                SetLogFolder();
                if (File.Exists($"{Application.persistentDataPath}/{Main.DataFolderName}/Statistics.txt"))
                {
                    File.Move($"{Application.persistentDataPath}/{Main.DataFolderName}/Statistics.txt", PATH);
                }
                else
                {
                    File.WriteAllText(PATH, "");
                }
                CustomRoleManager.CustomRoleIds.Add(19100, CustomRoles.Amanojaku);
                CustomRoleManager.CustomRoleIds.Add(22000, CustomRoles.AsistingAngel);

                string Text = File.ReadAllText(PATH);

                if (Text == "")
                {
                    Logger.Info($"からぽ！", "Statistics-Load");
                    Save();
                    return null;
                }
                var age = Text.Split("!");
                if (age.Count() is not 9 and not 7) return null;
                int.TryParse(age[0], out int gamecount);

                Dictionary<CustomRoles, (int win, int loss)> RoleCount = new();
                Dictionary<CustomDeathReason, int> Killcount = new();
                Dictionary<CustomDeathReason, int> diecount = new();
                Dictionary<CustomGameMode, (int count, int win)> gamemodecount = new();

                var rolea = age[1];
                var roleage = rolea.Split("&");
                foreach (var text in roleage)
                {
                    if (text == "") continue;
                    var subage = text.Split("$");

                    if (subage.Count() != 3) { Logger.Error($"roleのsubageが3以外({subage.Count()})", "Statistics"); continue; }
                    if (!int.TryParse(subage[0], out int roleid)) continue;
                    if (!int.TryParse(subage[1], out int win)) continue;
                    if (!int.TryParse(subage[2], out int loss)) continue;
                    if (!CustomRoleManager.CustomRoleIds.TryGetValue(roleid, out var role)) continue;

                    RoleCount.TryAdd(role, (win, loss));
                }
                var killa = age[2];
                var kage = killa.Split("&");
                foreach (var text in kage)
                {
                    if (text == "") continue;
                    var subage = text.Split("$");
                    if (subage.Count() != 2) { Logger.Error($"killのsubageが2以外({subage.Count()})", "Statistics"); continue; }
                    if (!int.TryParse(subage[0], out int dr)) continue;
                    if (!int.TryParse(subage[1], out int count)) continue;

                    CustomDeathReason deathReason = (CustomDeathReason)dr;
                    Killcount.TryAdd(deathReason, count);
                }

                var diea = age[3];
                var dieage = diea.Split("&");
                foreach (var text in dieage)
                {
                    if (text == "") continue;
                    var subage = text.Split("$");
                    if (subage.Count() != 2) { Logger.Error($"dieのsubageが2以外({subage.Count()})", "Statistics"); continue; }
                    if (!int.TryParse(subage[0], out int dr)) continue;
                    if (!int.TryParse(subage[1], out int count)) continue;

                    CustomDeathReason deathReason = (CustomDeathReason)dr;
                    diecount.TryAdd(deathReason, count);
                }
                if (!int.TryParse(age[5], out int task)) task = 0;
                if (!int.TryParse(age[6], out int all)) all = 0;

                var version = Main.version;
                if (age.Count() is not 7)
                {
                    var mode = age[7];
                    var modeage = mode.Split("&");
                    foreach (var text in modeage)
                    {
                        if (text == "") continue;
                        var subage = text.Split("$");
                        if (subage.Count() != 3) { Logger.Error($"modeのsubageが3以外({subage.Count()})", "Statistics"); continue; }
                        if (!int.TryParse(subage[0], out int gamemodenumber)) continue;
                        if (!int.TryParse(subage[1], out int count)) continue;
                        if (!int.TryParse(subage[2], out int win)) continue;

                        // わかば村: 削除したゲームモードの記録は読み込まない
                        if (!Enum.IsDefined(typeof(CustomGameMode), gamemodenumber)) continue;
                        CustomGameMode gamemode = (CustomGameMode)gamemodenumber;
                        gamemodecount.TryAdd(gamemode, (count, win));
                    }
                    version = Version.Parse(age[8]);
                    if (Main.version < version) IsOldVersion = true;
                }
                else
                {
                    foreach (var mo in EnumHelper.GetAllValues<CustomGameMode>())
                    {
                        gamemodecount.TryAdd(mo, (0, 0));
                    }
                }
                return new Statistics(gamecount, RoleCount, Killcount, diecount, (task, all), gamemodecount, version);
            }
            catch
            {
                Logger.Error("Loadでエラーを吐いたのでリセット", "Statistics");
                Statistics.riset = true;
                return null;
            }
        }
    }
    public class Statistics
    {
        public static Statistics NowStatistics = null;
        public static bool riset = false;
        public int gamecount;
        public Dictionary<CustomRoles, (int, int)> Rolecount;
        public Dictionary<CustomDeathReason, int> Killcount;
        public Dictionary<CustomDeathReason, int> diecount;
        public (int, int) task;
        public Dictionary<CustomGameMode, (int count, int win)> gamemodecount;
        public Version version;

        public Statistics(int gamecount, Dictionary<CustomRoles, (int, int)> Rolecount, Dictionary<CustomDeathReason, int> Killcount, Dictionary<CustomDeathReason, int> diecount, (int, int) task
        , Dictionary<CustomGameMode, (int count, int win)> gamemodecount, Version version)
        {
            this.gamecount = gamecount;
            this.Rolecount = Rolecount;
            this.Killcount = Killcount;
            this.diecount = diecount;
            this.task = task;
            this.gamemodecount = gamemodecount;
            this.version = version;
        }

        public static string CheckAdd(bool InLoby)
        {
            if (SaveStatistics.IsOldVersion) return GetString("StatisticsError.Oldversion");
            if (CustomWinnerHolder.WinnerTeam == CustomWinner.Default && !InLoby) return GetString("StatisticsError.forceend");
#if DEBUG
            if (DebugModeManager.EnableDebugMode.GetBool() || DebugModeManager.EnableTOHkDebugMode.GetBool()) return GetString("StatisticsError.Debug");
#endif
            if (GameStates.IsLocalGame) return GetString("StatisticsError.Local");
            if (UtilsGameLog.LastLogRole.Count <= 4 && !InLoby) return GetString("StatisticsError.insufficient");
            if (InLoby && AllPlayerControls.Count() <= 4) return GetString("StatisticsError.insufficient") + GetString("LobbyError.insufficient");

            return "";
        }

        public static void Update()
        {
            var check = CheckAdd(false);
            if (check is not "")
            {
                Logger.Info(check, "Statistics");
                return;
            }

            var pc = PlayerControl.LocalPlayer;
            var role = pc.GetCustomRole();
            var mystate = PlayerState.GetByPlayerId(0);
            var rc = NowStatistics.Rolecount;
            var kc = NowStatistics.Killcount;
            var dc = NowStatistics.diecount;
            bool Iswinner = false;

            if (Main.winnerList.Contains(pc.PlayerId))
            {
                Iswinner = true;
            }

            if (Options.CurrentGameMode is not CustomGameMode.Standard) goto pyoon;

            {
                if (!rc.TryGetValue(role, out var data)) goto pyoon;
                var i1 = data.Item1;
                var i2 = data.Item2;

                if (pc.Is(CustomRoles.AsistingAngel))
                {
                    if (!rc.TryGetValue(CustomRoles.AsistingAngel, out var asidata)) goto pyoon;
                    i1 = asidata.Item1;
                    i2 = asidata.Item2;
                    rc[CustomRoles.AsistingAngel] = (i1 + 1, i2 + (Iswinner ? 1 : 0));
                }
                else if (pc.Is(CustomRoles.Amanojaku))
                {
                    if (!rc.TryGetValue(CustomRoles.Amanojaku, out var asidata)) goto pyoon;
                    i1 = asidata.Item1;
                    i2 = asidata.Item2;
                    rc[CustomRoles.Amanojaku] = (i1 + 1, i2 + (Iswinner ? 1 : 0));
                }
                if (Iswinner)
                {
                    i2 += 1;
                }
                rc[role] = (i1 + 1, i2);
            }
            goto pyoon;

        pyoon:
            var task = NowStatistics.task;
            if (Options.CurrentGameMode is CustomGameMode.Standard)
            {
                if (!pc.IsAlive())
                {
                    if (dc.TryGetValue(mystate.DeathReason, out var count))
                    {
                        dc[mystate.DeathReason] = count + 1;
                    }
                }
                foreach (var diedata in Main.HostKill)
                {
                    if (kc.TryAdd(diedata.Value, 1) is false)
                    {
                        kc[diedata.Value] = kc[diedata.Value] + 1;
                    }
                }

                if (pc.Is(CustomRoleTypes.Crewmate) && role.GetRoleInfo()?.IsDesyncImpostor == false)
                {
                    var state = pc.GetPlayerTaskState();

                    task = (task.Item1 + state.CompletedTasksCount, task.Item2 + (state.IsTaskFinished ? 1 : 0));
                }
            }
            var newgamemodecount = NowStatistics.gamemodecount;
            var modecount = NowStatistics.gamemodecount.TryGetValue(Options.CurrentGameMode, out var gamedata) ? gamedata : (0, 0);
            var newcount = (modecount.Item1 + 1, modecount.Item2 + (Iswinner ? 1 : 0));
            if (!newgamemodecount.TryAdd(Options.CurrentGameMode, newcount))
            {
                newgamemodecount[Options.CurrentGameMode] = newcount;
            }

            NowStatistics = new Statistics(NowStatistics.gamecount + 1, rc, kc, dc, task, newgamemodecount, Main.version);

            SaveStatistics.Save();
        }
    }
}