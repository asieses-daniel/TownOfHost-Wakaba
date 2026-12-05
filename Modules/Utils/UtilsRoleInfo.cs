using static TownOfHost.Utils;
using static TownOfHost.Translator;
using static TownOfHost.UtilsRoleText;
using TownOfHost.Roles.Core;
using System.Text.RegularExpressions;
using System;
using AmongUs.GameOptions;
using TownOfHost.Roles.AddOns.Common;

namespace TownOfHost
{
    class UtilsRoleInfo
    {
        /// <summary>
        /// 複数登録するor特別な奴以外はしなくてよい。
        /// </summary>
        /// <param name="text"></param>
        /// <returns></returns>
        private static string FixRoleNameInput(string text)
        {
            return text.RemoveHtmlTags() switch
            {
                "GM" or "gm" or "ゲームマスター" => GetString("GM"),

                //インポスター
                "ボマー" or "爆弾魔" => GetString("Bomber"),
                "大狼" or "たいろう" or "大老" => GetString("Tairou"),
                "吸血鬼" or "ヴァンパイア" => GetString("Vampire"),
                "魔女" or "ウィッチ" => GetString("Witch"),
                "プロボウラー" or "プロボーラー" => GetString("ProBowler"),
                "一途な狼" or "一途" or "いちず" => GetString("EarnestWolf"),
                "ヴァイパー" or "バイパー" => GetString("Viper"),

                //マッドメイト
                "サイドキックマッドメイト" => GetString("SKMadmate"),

                //クルーメイト
                "ぽんこつ占い師" or "ポンコツ占い師" => GetString("PonkotuTeller"),
                "エンジニア" => GetString("Engineer"),
                "科学者" => GetString("Scientist"),
                "トラッカー" => GetString("Tracker"),
                "ノイズメーカー" => GetString("Noisemaker"),
                "裁判官" or "ジャッジ" => GetString("Judge"),
                "巫女" or "みこ" or "ふじょ" => GetString("ShrineMaiden"),
                "クルー" or "クルーメイト" => GetString("Crewmate"),
                "狼少年" or "オオカミ少年" or "おおかみ少年" => GetString("WolfBoy"),
                "ギャスプ" or "ギャプス" or "ギャスフ" => GetString("Gasp"),//これを許していいのか。

                //第3陣営
                "ラバーズ" or "リア充" or "恋人" => GetString("Lovers"),
                "片思い" or "片想い" => GetString("OneLove"),
                "シュレディンガーの猫" or "シュレ猫" => GetString("SchrodingerCat"),
                "ジャッカルドール" => GetString("Jackaldoll"),
                "きつね" or "ようこ" or "妖狐" => GetString("Fox"),
                "ヴァルチャー" or "バルチャー" => GetString("Vulture"),

                "ドライバーとブレイド" => GetString("Driver"),

                "織姫と彦星" => GetString("Vega"),
                _ => text,
            };
        }
        public static bool GetRoleByInputName(string input, out CustomRoles output, bool includeVanilla = false)
        {
            output = new();
            input = Regex.Replace(input, @"[0-9]+", string.Empty);
            input = Regex.Replace(input, @"\s", string.Empty);
            input = Regex.Replace(input, @"[\x01-\x1F,\x7F]", string.Empty);
            input = input.ToLower().Trim().Replace("是", string.Empty);
            if (input == "" || input == string.Empty) return false;
            input = FixRoleNameInput(input).ToLower();
            foreach (CustomRoles role in Enum.GetValues(typeof(CustomRoles)))
            {
                if (!includeVanilla && role.IsVanilla() && role is not CustomRoles.GuardianAngel and not CustomRoles.SpiritGuide) continue;
                if (input == GuessManager.ChangeNormal2Vanilla(role))
                {
                    output = role;
                    return true;
                }
            }
            return false;
        }
        public static void SetRoleLists()
        {
            //役職選定後に処理する奴。
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                var role = pc.GetCustomRole();
                var roletype = role.GetCustomRoleTypes();
                var OneLovespace = pc.Is(CustomRoles.OneLove) ? ColorString(GetRoleColor(CustomRoles.OneLove), GetString("OneLove") + " ") : "";
                var color = Palette.CrewmateBlue;
                var roleClass = CustomRoleManager.GetByPlayerId(pc.PlayerId);
                switch (roletype)
                {
                    case CustomRoleTypes.Impostor or CustomRoleTypes.Madmate:
                        color = Palette.ImpostorRed;
                        break;
                    case CustomRoleTypes.Neutral:
                        color = GetRoleColor(role);
                        break;
                }
                UtilsGameLog.LastLog[pc.PlayerId] = "<b>" + ColorString(Main.PlayerColors[pc.PlayerId], Main.AllPlayerNames[pc.PlayerId] + "</b>");
                UtilsGameLog.LastLogRole[pc.PlayerId] = $"<b>{OneLovespace}" + ColorString(GetRoleColor(role), GetString($"{role}")) + "</b>";
                PlayerCatch.AllPlayerFirstTypes.Add(pc.PlayerId, roletype);

                //Addons
                var state = pc.GetPlayerState();
                if (pc.Is(CustomRoles.Guarding)) state.HaveGuard[1] += Guarding.HaveGuard;
                //RoleAddons
                if (RoleAddAddons.GetRoleAddon(role, out var data, pc, subrole: [CustomRoles.Guarding]))
                {
                    if (data.GiveGuarding.GetBool()) state.HaveGuard[1] += data.Guard.GetInt();
                }
                if (!Main.AllPlayerKillCooldown.ContainsKey(pc.PlayerId))
                    Main.AllPlayerKillCooldown.Add(pc.PlayerId, Options.DefaultKillCooldown);

                var rolebasetype = pc.GetCustomRole().GetRoleInfo()?.BaseRoleType.Invoke() ?? RoleTypes.GuardianAngel;
                if (rolebasetype is RoleTypes.GuardianAngel)
                {
                    rolebasetype = pc.Data.Role.Role;
                }
                state.NowRoleType = rolebasetype;
            }
        }
    }
}