using System.Collections.Generic;
using System.Linq;
using TownOfHost.Roles.Core;

namespace TownOfHost
{
    public class RoleAddAddons
    {
        public static Dictionary<CustomRoles, RoleAddAddons> AllData = new();
        public static Dictionary<CustomRoles, CustomRoles> RoleNames = new(); //1人までしか対応していない、
        public CustomRoles Role { get; private set; }
        public int IdStart { get; private set; }
        public bool IsImpostor;
        public OptionItem GiveAddons;
        //ゲッサー
        public OptionItem GiveGuesser;
        public OptionItem CanGuessTime; public OptionItem OwnCanGuessTime;
        public OptionItem ICanGuessVanilla; public OptionItem ICanGuessNakama; public OptionItem ICanGuessTaskDoneSnitch;
        public OptionItem ICanWhiteCrew; public OptionItem AddShotLimit;
        //マネジメント
        public OptionItem GiveManagement;
        public OptionItem ManagementCanSeeComms; public OptionItem PercentGage; public OptionItem ManagementCanSeeMeeting;
        public OptionItem RoughPercentage;
        //ウォッチング
        public OptionItem GiveWatching;
        //シーイング
        public OptionItem GiveSeeing;
        public OptionItem SeeingCanSeeComms;
        //オートプシー
        public OptionItem GiveAutopsy;
        public OptionItem AutopsyCanSeeComms;
        //タイブレーカー
        public OptionItem GiveTiebreaker;
        //プラスポート
        public OptionItem GivePlusVote;
        public OptionItem AdditionalVote;
        //リベンジャー
        public OptionItem GiveRevenger;
        public OptionItem RevengeToImpostor; public OptionItem RevengeToCrewmate;
        public OptionItem RevengeToMadmate; public OptionItem RevengeToNeutral;
        //オープナー
        public OptionItem GiveOpener;
        //アンチテレポーター
        //スピーディング
        public OptionItem GiveSpeeding;
        public OptionItem Speed;
        //ガーディング
        public OptionItem GiveGuarding;
        public OptionItem Guard;
        //イレクター
        public OptionItem GiveElector;
        //ノンレポート
        public OptionItem GiveNonReport;
        public OptionItem OptionNonReportMode; public NonReportMode mode = NonReportMode.nullpo;
        public enum NonReportMode { NotButton, NotReport, NonReportModeAll, nullpo }
        //トランスパレント
        public OptionItem GiveTransparent;
        //ノットヴォウター
        public OptionItem GiveNotvoter;
        //インフォプアー
        public OptionItem GiveInfoPoor;

        //ウォーター
        public OptionItem GiveWater;
        //クラムシー
        public OptionItem GiveClumsy;
        //スラッカー
        public OptionItem GiveSlacker;
        //ムーン
        public OptionItem GiveMoon;
        //ライティング
        public OptionItem GiveLighting;
        // サングラス
        public OptionItem GiveSunglasses;
        public OptionItem SunglassesVisionmagnification;
        public RoleAddAddons(int idStart, TabGroup tab, CustomRoles role, CustomRoles RoleName = CustomRoles.NotAssigned, bool NeutralKiller = false, bool MadMate = false, bool DefaaultOn = false)
        {
            this.IsImpostor = role.IsImpostor();
            this.IdStart = idStart;
            this.Role = role;
            var rolename = RoleName == CustomRoles.NotAssigned ? role : RoleName;
            Dictionary<string, string> replacementDic = new() { { "%role%", Utils.ColorString(UtilsRoleText.GetRoleColor(rolename), UtilsRoleText.GetRoleName(rolename)) } };
            GiveAddons = BooleanOptionItem.Create(idStart++, "addaddons", DefaaultOn || NeutralKiller, tab, false).SetParent(Options.CustomRoleSpawnChances[role]).SetParentRole(role)
                    .SetValueFormat(OptionFormat.None).SetParentRole(role);
            GiveAddons.ReplacementDictionary = replacementDic;
            GiveGuesser = BooleanOptionItem.Create(idStart++, "GiveGuesser", false, tab, false).SetParent(GiveAddons).SetParentRole(role).SetHidden(true);
            CanGuessTime = IntegerOptionItem.Create(idStart++, "CanGuessTime", new(1, 15, 1), 3, tab, false).SetParent(GiveGuesser).SetParentRole(role).SetHidden(true)
                .SetValueFormat(OptionFormat.Players);
            AddShotLimit = BooleanOptionItem.Create(idStart++, "AddShotLimit", false, tab, false).SetParent(GiveGuesser).SetParentRole(role).SetHidden(true);
            OwnCanGuessTime = IntegerOptionItem.Create(idStart++, "OwnCanGuessTime", new(1, 15, 1), 1, tab, false).SetParent(GiveGuesser).SetParentRole(role).SetHidden(true)
                    .SetValueFormat(OptionFormat.Players);
            ICanGuessVanilla = BooleanOptionItem.Create(idStart++, "CanGuessVanilla", true, tab, false).SetParent(GiveGuesser).SetParentRole(role).SetHidden(true);
            ICanGuessNakama = BooleanOptionItem.Create(idStart++, "CanGuessNakama", true, tab, false).SetParent(GiveGuesser).SetParentRole(role).SetHidden(true);
            ICanGuessTaskDoneSnitch = BooleanOptionItem.Create(idStart++, "CanGuessTaskDoneSnitch", false, tab, false).SetParent(GiveGuesser).SetParentRole(role).SetHidden(true);
            ICanWhiteCrew = BooleanOptionItem.Create(idStart++, "CanWhiteCrew", false, tab, false).SetParent(GiveGuesser).SetParentRole(role).SetHidden(true);
            GiveWatching = BooleanOptionItem.Create(idStart++, "GiveWatching", false, tab, false).SetParent(GiveAddons).SetParentRole(role);
            GivePlusVote = BooleanOptionItem.Create(idStart++, "GivePlusVote", false, tab, false).SetParent(GiveAddons).SetParentRole(role);
            AdditionalVote = IntegerOptionItem.Create(idStart++, "MayorAdditionalVote", new(1, 99, 1), 1, tab, false).SetParentRole(role).SetValueFormat(OptionFormat.Votes).SetParent(GivePlusVote);
            GiveTiebreaker = BooleanOptionItem.Create(idStart++, "GiveTiebreaker", false, tab, false).SetParent(GiveAddons).SetParentRole(role);
            GiveAutopsy = BooleanOptionItem.Create(idStart++, "GiveAutopsy", false, tab, false).SetParent(GiveAddons).SetParentRole(role);
            AutopsyCanSeeComms = BooleanOptionItem.Create(idStart++, "CanUseActiveComms", true, tab, false).SetParent(GiveAutopsy).SetParentRole(role);
            GiveRevenger = BooleanOptionItem.Create(idStart++, "GiveRevenger", false, tab, false).SetParent(GiveAddons).SetParentRole(role);
            RevengeToImpostor = BooleanOptionItem.Create(idStart++, "NekoKabochaImpostorsGetRevenged", true, tab, false).SetParentRole(role).SetParent(GiveRevenger);
            RevengeToCrewmate = BooleanOptionItem.Create(idStart++, "RevengeToCrewmate", true, tab, false).SetParent(GiveRevenger).SetParentRole(role);
            RevengeToMadmate = BooleanOptionItem.Create(idStart++, "NekoKabochaMadmatesGetRevenged", true, tab, false).SetParent(GiveRevenger).SetParentRole(role);
            RevengeToNeutral = BooleanOptionItem.Create(idStart++, "RevengeToNeutral", true, tab, false).SetParent(GiveRevenger).SetParentRole(role);
            GiveSpeeding = BooleanOptionItem.Create(idStart++, "GiveSpeeding", false, tab, false).SetParent(GiveAddons).SetParentRole(role);
            Speed = FloatOptionItem.Create(idStart++, "AddSpeed", new(0.5f, 10f, 0.25f), 2f, tab, false).SetParent(GiveSpeeding).SetParentRole(role);
            GiveGuarding = BooleanOptionItem.Create(idStart++, "GiveGuarding", false, tab, false).SetParent(GiveAddons).SetParentRole(role);
            Guard = IntegerOptionItem.Create(idStart++, "AddGuardCount", new(1, 10, 1), 1, tab, false).SetParent(GiveGuarding).SetParentRole(role);
            GiveManagement = BooleanOptionItem.Create(idStart++, "GiveManagement", false, tab, false).SetParent(GiveAddons).SetParentRole(role);
            PercentGage = BooleanOptionItem.Create(idStart++, "PercentGage", false, tab, false).SetParent(GiveManagement).SetParentRole(role);
            RoughPercentage = BooleanOptionItem.Create(idStart++, "RoughPercentage", false, tab, false).SetParent(PercentGage).SetParentRole(role);
            ManagementCanSeeComms = BooleanOptionItem.Create(idStart++, "CanUseActiveComms", false, tab, false).SetParent(GiveManagement).SetParentRole(role);
            ManagementCanSeeMeeting = BooleanOptionItem.Create(idStart++, "CanseeMeeting", false, tab, false).SetParent(GiveManagement).SetParentRole(role);
            GiveSeeing = BooleanOptionItem.Create(idStart++, "GiveSeeing", false, tab, false).SetParent(GiveAddons).SetParentRole(role);
            SeeingCanSeeComms = BooleanOptionItem.Create(idStart++, "CanUseActiveComms", true, tab, false).SetParent(GiveSeeing).SetParentRole(role);
            GiveOpener = BooleanOptionItem.Create(idStart++, "GiveOpener", false, tab, false).SetParent(GiveAddons).SetParentRole(role);
            if (!IsImpostor)
            {
                GiveLighting = BooleanOptionItem.Create(idStart++, "GiveLighting", NeutralKiller, tab, false).SetParentRole(role).SetParent(GiveAddons);
                GiveMoon = BooleanOptionItem.Create(idStart++, "GiveMoon", NeutralKiller || MadMate, tab, false).SetParentRole(role).SetParent(GiveAddons);
            }
            //デバフ
            GiveNotvoter = BooleanOptionItem.Create(idStart++, "GiveNotvoter", false, tab, false).SetParentRole(role).SetParent(GiveAddons);
            GiveElector = BooleanOptionItem.Create(idStart++, "GiveElector", false, tab, false).SetParentRole(role).SetParent(GiveAddons);
            GiveInfoPoor = BooleanOptionItem.Create(idStart++, "GiveInfoPoor", false, tab, false).SetParentRole(role).SetParent(GiveAddons);
            GiveNonReport = BooleanOptionItem.Create(idStart++, "GiveNonReport", false, tab, false).SetParentRole(role).SetParent(GiveAddons);
            OptionNonReportMode = StringOptionItem.Create(idStart++, "ConverMode", EnumHelper.GetAllNames<NonReportMode>().Where(name => name is not "nullpo").ToArray(), 0, tab, false).SetParentRole(role).SetParent(GiveNonReport);
            GiveTransparent = BooleanOptionItem.Create(idStart++, "GiveTransparent", false, tab, false).SetParentRole(role).SetParent(GiveAddons);
            GiveWater = BooleanOptionItem.Create(idStart++, "GiveWater", MadMate, tab, false).SetParentRole(role).SetParent(GiveAddons);
            GiveClumsy = BooleanOptionItem.Create(idStart++, "GiveClumsy", MadMate, tab, false).SetParentRole(role).SetParent(GiveAddons);
            GiveSlacker = BooleanOptionItem.Create(idStart++, "GiveSlacker", false, tab, false).SetParentRole(role).SetParent(GiveAddons);
            GiveSunglasses = BooleanOptionItem.Create(idStart++, "GiveSunglasses", false, tab, false).SetParentRole(role).SetParent(GiveAddons);
            SunglassesVisionmagnification = FloatOptionItem.Create(idStart++, "SunglassesVisionmagnification", new(1f, 100f, 1f), 75, tab, false).SetParent(GiveSunglasses).SetParentRole(role).SetValueFormat(OptionFormat.Percent)
                    .SetTooltip(() => string.Format(Translator.GetString("SunglassesVisionmagnification_Info"), Main.NormalOptions.CrewLightMod, Main.NormalOptions.CrewLightMod * SunglassesVisionmagnification.GetFloat() * 0.01f, Main.NormalOptions.ImpostorLightMod, Main.NormalOptions.ImpostorLightMod * SunglassesVisionmagnification.GetFloat() * 0.01f));

            role = RoleName == CustomRoles.NotAssigned ? role : RoleName;

            if (!AllData.ContainsKey(role)) AllData.Add(role, this);
            else Logger.Warn("重複したCustomRolesを対象とするRoleAddAddonsが作成されました", "RoleAddAddons");
        }
        public static RoleAddAddons Create(SimpleRoleInfo roleInfo, int idOffset, CustomRoles rolename = CustomRoles.NotAssigned, bool NeutralKiller = false, bool MadMate = false, bool DefaaultOn = false)
        {
            return new RoleAddAddons(roleInfo.ConfigId + idOffset, roleInfo.Tab, roleInfo.RoleName, rolename, NeutralKiller, MadMate, DefaaultOn);
        }
        public static RoleAddAddons Create(int idStart, TabGroup tab, CustomRoles role)
        {
            return new RoleAddAddons(idStart, tab, role);
        }
        /// <summary>
        /// 役職付与の属性<br/>
        /// ストルナーとかが重いため必要な分だけ取り出す<br/>
        /// GiveAddonがfalseの場合、全てデフォルト値になるのでチェックは基本不要
        /// </summary>
        /// <param name="role">役職</param>
        /// <param name="data">返すデータ</param>
        /// <param name="player">付与されているプレイヤー</param>
        /// <param name="subrole">必要な役職</param>
        /// <returns></returns>
        public static bool GetRoleAddon(CustomRoles role, out RoleAddAddons data, PlayerControl player = null, params CustomRoles[] subrole)
        {
            var haveaddon = false;
            AllData.TryGetValue(CustomRoles.NotAssigned, out var nulldata);
            data = nulldata;

            if (AllData.TryGetValue(role, out data) && data?.GiveAddons.GetBool() == true)
                haveaddon = true;
            if (data is not null) data.mode = haveaddon ? (NonReportMode)data.OptionNonReportMode.GetValue() : NonReportMode.nullpo;

            //持ってなかったりするならぬるぽの奴に変える
            if (data is null || !haveaddon)
            {
                data = nulldata;
                haveaddon = false;
            }

            return haveaddon;
        }
    }
}