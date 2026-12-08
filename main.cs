using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AmongUs.GameOptions;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

using TownOfHost.Attributes;
using TownOfHost.Roles.Core;
using TownOfHost.Modules;
using System.IO;

[assembly: AssemblyFileVersionAttribute(TownOfHost.Main.PluginVersion)]
[assembly: AssemblyInformationalVersionAttribute(TownOfHost.Main.PluginVersion)]
namespace TownOfHost
{
    [BepInPlugin(PluginGuid, "Town Of Host-Wakaba", PluginVersion)]
    [BepInIncompatibility("jp.ykundesu.supernewrolesnext")]
    [BepInIncompatibility("jp.ykundesu.supernewroles")]
    [BepInIncompatibility("me.yukieiji.extremeroles")]
    [BepInIncompatibility("jp.dreamingpig.amongus.nebula")]
    [BepInProcess("Among Us.exe")]
    public class Main : BasePlugin
    {
        // == プログラム設定 / Program Config ==
        // modの名前 / Mod Name (Default: Town Of Host)
        public static readonly string ModName = "Town Of Host-Wakaba";
        // modの色 / Mod Color (Default: #00bfff)
        public static readonly string ModColor = "#8fd14f";
        // 公開ルームを許可する / Allow Public Room (Default: true)
        // プライベートフォークのため公開ルームは不可 / Private fork: public rooms are not allowed
        public static readonly bool AllowPublicRoom = false;
        // フォークID / ForkId (Default: OriginalTOH)
        public static readonly string ForkId = "TOH-Wakaba";
        // Discordボタンを表示するか / Show Discord Button (Default: true)
        // 問い合わせはGitHub Issuesのみのため非表示 / Hidden: support is via GitHub Issues only
        public static readonly bool ShowDiscordButton = false;
        // Discordサーバーの招待リンク / Discord Server Invite URL (Default: https://discord.gg/W5ug6hXB9V)
        public static readonly string DiscordInviteUrl = "";
        // このフォークのGitHubリポジトリ(owner/name) / GitHub repository of this fork
        public const string GitHubRepository = "asieses-daniel/TownOfHost-Wakaba";
        public const string GitHubUrl = "https://github.com/" + GitHubRepository;
        // ビルドされるDLLのファイル名(csprojのAssemblyNameと合わせる) / Built DLL name (match AssemblyName in the csproj)
        public const string DllName = "TownOfHost-Wakaba";
        // ==========
        public const string OriginalForkId = "OriginalTOH"; // Don't Change The Value. / この値を変更しないでください。
        // == 認証設定 / Authentication Config ==
        // デバッグキーの認証インスタンス
        public static HashAuth DebugKeyAuth { get; private set; }
        public static HashAuth ExplosionKeyAuth { get; private set; }
        // デバッグキーのハッシュ値
        public const string DebugKeyHash = "8e5f06e453e7d11f78ad96b2ca28ff472e085bdb053189612a0a2e0be7973841";
        // 部屋爆破キーのハッシュ値
        public const string ExplosionKeyHash = "e7d88aaf7ea075752792089196d9441c838e6ff47432a719fad6e17cd50a441e";
        // デバッグキーのソルト
        public const string DebugKeySalt = "59687b";
        // デバッグキーのコンフィグ入力
        public static ConfigEntry<string> DebugKeyInput { get; private set; }
        public static ConfigEntry<string> ExplosionKeyInput { get; private set; }

        // ==========
        //Sorry for many Japanese comments.
        public const string PluginGuid = "com.asieses-daniel.townofhost-wakaba";
        // Town Of Host-Wakaba 独自のバージョン(TOH-Kの番号とは無関係) / Wakaba's own version (unrelated to TOH-K's numbering)
        public const string PluginVersion = "1.0.0";
        public const string PluginShowVersion = "1.0.0";
        public const string ModVersion = PluginVersion;//リリースver用バージョン変更
        // 統計・実績・ログを保存するフォルダ名(TOH-Kとは別にする) / Folder for statistics, achievements and logs (kept apart from TOH-K)
        public const string DataFolderName = "TownOfHost_Wakaba";

        /// 配布するデバッグ版なのであればtrue。リリース時にはfalseにすること。
        public static bool DebugVersion = false;

        // サポートされている最低のAmongUsバージョン(Readmeも変える)
        public static readonly string LowestSupportedVersion = "2026.9.29";
        // このバージョンのみで公開ルームを無効にする場合
        public static readonly bool IsPublicAvailableOnThisVersion = false;
        public Harmony Harmony { get; } = new Harmony(PluginGuid);
        public static Version version = Version.Parse(PluginVersion);
        public static BepInEx.Logging.ManualLogSource Logger;
        public static bool hasArgumentException = false;
        public static string ExceptionMessage;
        public static bool ExceptionMessageIsShown = false;
        public static string credentialsText;
        public static NormalGameOptionsV12 NormalOptions => GameOptionsManager.Instance.currentNormalGameOptions;
        //Client Options
        public static ConfigEntry<string> HideName { get; private set; }
        public static ConfigEntry<string> HideColor { get; private set; }
        public static ConfigEntry<bool> ForceJapanese { get; private set; }
        public static ConfigEntry<bool> JapaneseRoleName { get; private set; }
        public static ConfigEntry<float> MessageWait { get; private set; }
        public static ConfigEntry<bool> ShowResults { get; private set; }
        public static ConfigEntry<bool> Hiderecommendedsettings { get; private set; }
        public static ConfigEntry<bool> UseWebHook { get; private set; }
        public static ConfigEntry<bool> UseYomiage { get; private set; }
        public static ConfigEntry<bool> CustomName { get; private set; }
        public static ConfigEntry<bool> ShowGameSettingsTMP { get; private set; }
        public static ConfigEntry<bool> CustomSprite { get; private set; }
        public static ConfigEntry<bool> HideSomeFriendCodes { get; private set; }
        public static ConfigEntry<bool> AutoSaveScreenShot { get; private set; }
        public static ConfigEntry<bool> PreloadMapAssets { get; private set; }
        public static ConfigEntry<float> MapTheme { get; private set; }
        public static ConfigEntry<bool> ViewPingDetails { get; private set; }
        public static ConfigEntry<bool> DebugChatopen { get; private set; }
        public static ConfigEntry<bool> DebugSendAmout { get; private set; }
        public static ConfigEntry<bool> DebugTours { get; private set; }
        public static ConfigEntry<bool> ShowDistance { get; private set; }
        public static ConfigEntry<bool> FpsLimitRemoval { get; private set; }
        public static Dictionary<byte, PlayerVersion> playerVersion = new();
        //Preset Name Options
        public static ConfigEntry<string> Preset1 { get; private set; }
        public static ConfigEntry<string> Preset2 { get; private set; }
        public static ConfigEntry<string> Preset3 { get; private set; }
        public static ConfigEntry<string> Preset4 { get; private set; }
        public static ConfigEntry<string> Preset5 { get; private set; }
        public static ConfigEntry<string> Preset6 { get; private set; }
        public static ConfigEntry<string> Preset7 { get; private set; }
        public static ConfigEntry<string> SKey { get; private set; }
        public static ConfigEntry<string> JoinWord { get; private set; }
        public static ConfigEntry<string> RemoveWord { get; private set; }
        //Other Configs
        public static ConfigEntry<float> LastKillCooldown { get; private set; }
        public static ConfigEntry<float> LastShapeshifterCooldown { get; private set; }
        public static ConfigEntry<bool> LastKickModClient { get; private set; }
        public static bool UseingJapanese => ForceJapanese.Value || TranslationController.Instance.currentLanguage.languageID is SupportedLangs.Japanese;
        public static OptionBackupData RealOptionsData;
        public static Dictionary<byte, string> AllPlayerNames = new();
        public static Dictionary<(byte, byte), string> LastNotifyNames;
        public static Dictionary<byte, Color32> PlayerColors = new();
        public static Dictionary<byte, CustomDeathReason> AfterMeetingDeathPlayers = new();
        public static List<byte> meetingdeadlist = new();
        public static Dictionary<CustomRoles, string> roleColors;
        public static Dictionary<byte, List<uint>> AllPlayerTask = new();
        public static List<byte> winnerList;
        public static List<int> clientIdList;
        public static List<byte> DisableTaskPlayerList;
        public static List<(string, byte, string)> MessagesToSend;
        public static int MegCount;
        public static Dictionary<byte, float> AllPlayerKillCooldown = new();
        public static bool HnSFlag = false;
        public static bool showkillbutton = false;
        public static bool AssignSameRoles = false;
        public static string Alltask;
        public static byte LastSab;
        public static SystemTypes SabotageType;
        public static bool IsActiveSabotage;
        public static float SabotageActivetimer;
        public static (float DiscussionTime, float VotingTime) MeetingTime;
        public static int GameCount = 0;
        public static bool SetRoleOverride = true;
        /// <summary>ラグを考慮した奴。アジア、カスタム、ローカルは200ms(0.2s),他は400ms(0.4s)</summary>
        public static float LagTime = 0.2f;
        public static int ForcedGameEndColl;
        public static bool ShowRoleIntro;
        public static bool DontGameSet;
        public static bool CanUseAbility;
        public static CustomRoles HostRole = CustomRoles.NotAssigned;

        /// <summary>
        /// 基本的に速度の代入は禁止.スピードは増減で対応してください.
        /// </summary>
        public static Dictionary<byte, float> AllPlayerSpeed = new();
        public const float MinSpeed = 0.0001f;
        public static Dictionary<byte, bool> CheckShapeshift = new();
        public static Dictionary<byte, byte> ShapeshiftTarget = new();
        public static Dictionary<byte, CustomDeathReason> HostKill = new();
        public static bool VisibleTasksCount;
        public static string nickName = "";
        public static string lobbyname = "";
        public static float DefaultCrewmateVision;
        public static float DefaultImpostorVision;
        public static bool DebugAntiblackout = true;

        public const float RoleTextSize = 2f;
        public static Main Instance;
        static string DataRootPath
            => string.IsNullOrEmpty(BepInEx.Paths.BepInExRootPath) ? Application.persistentDataPath : BepInEx.Paths.BepInExRootPath;
        // わかば村: データの保存先は TOH_WAKABA_DATA (TOH-K の TOHK_DATA とは分ける)
        public static string BaseDirectory
            => Path.GetFullPath(Path.Combine(DataRootPath, "../TOH_WAKABA_DATA"));
        /// <summary>以前の保存先(TOHK_DATA)</summary>
        static string OldBaseDirectory
            => Path.GetFullPath(Path.Combine(DataRootPath, "../TOHK_DATA"));

        /// <summary>
        /// わかば村: TOH_WAKABA_DATA がまだなく、以前の TOHK_DATA があれば、中身を TOH_WAKABA_DATA へコピーする。
        /// (TOH-K も使っている人がいるので、TOHK_DATA は消さずに残す)
        /// </summary>
        static void CopyOldDataDirectory()
        {
            try
            {
                if (Directory.Exists(BaseDirectory) || !Directory.Exists(OldBaseDirectory)) return;
                foreach (var dir in Directory.GetDirectories(OldBaseDirectory, "*", SearchOption.AllDirectories))
                    Directory.CreateDirectory(dir.Replace(OldBaseDirectory, BaseDirectory));
                foreach (var file in Directory.GetFiles(OldBaseDirectory, "*", SearchOption.AllDirectories))
                {
                    var dest = file.Replace(OldBaseDirectory, BaseDirectory);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    File.Copy(file, dest, false);
                }
                TownOfHost.Logger.Info("TOHK_DATA を TOH_WAKABA_DATA へコピーしました", "DataDirectory");
            }
            catch (Exception ex)
            {
                TownOfHost.Logger.Exception(ex, "DataDirectory");
            }
        }
        public override void Load()
        {
            GameCount = 0;
            Instance = this;
            CopyOldDataDirectory();

            //Client Options
            HideName = Config.Bind("Client Options", "Hide Game Code Name", ModName);
            HideColor = Config.Bind("Client Options", "Hide Game Code Color", $"{ModColor}");
            ForceJapanese = Config.Bind("Client Options", "Force Japanese", false);
            JapaneseRoleName = Config.Bind("Client Options", "Japanese Role Name", true);
            ShowResults = Config.Bind("Result", "Show Results", true);
            Hiderecommendedsettings = Config.Bind("Client Options", "Hide recommended settings", false);
            UseWebHook = Config.Bind("Client Options", "UseWebHook", false);
            UseYomiage = Config.Bind("Client Options", "UseYomiage", false);
            CustomName = Config.Bind("Client Options", "CustomName", true);
            ShowGameSettingsTMP = Config.Bind("Client Options", "Show GameSettings", true);
            CustomSprite = Config.Bind("Client Options", "CustomSprite", true);
            HideSomeFriendCodes = Config.Bind("Client Options", "Hide Some Friend Codes", false);
            AutoSaveScreenShot = Config.Bind("Client Options", "Auto Save Autro ScreenShot", false);
            PreloadMapAssets = Config.Bind("Client Options", "Preload Map Assets", false);
            MapTheme = Config.Bind("Client Options", "MapTheme", AmongUs.Data.Settings.AudioSettingsData.DEFAULT_MUSIC_VOLUME);
            ViewPingDetails = Config.Bind("Client Options", "View Ping Details", false);
            DebugChatopen = Config.Bind("Client Options", "Debug Chat open", false);
            DebugSendAmout = Config.Bind("Client Options", "Debug Send Amout", false);
            DebugTours = Config.Bind("Client Options", "DebugTours", false);
            ShowDistance = Config.Bind("Client Options", "Show Distance", false);
            FpsLimitRemoval = Config.Bind("Client Options", "Fps Limit Removal", false);
            JoinWord = Config.Bind("StreamMenu", "JoinWord", "");
            RemoveWord = Config.Bind("StreamMenu", "RemoveWord", "");
            DebugKeyInput = Config.Bind("Authentication", "Debug Key", "");
            ExplosionKeyInput = Config.Bind("Authentication", "Explosion Key", "");

            Logger = BepInEx.Logging.Logger.CreateLogSource("TownOfHost-Wakaba");
            TownOfHost.Logger.Enable();
            TownOfHost.Logger.Disable("NotifyRoles");
            TownOfHost.Logger.Disable("SendRPC");
            TownOfHost.Logger.Disable("ReceiveRPC");
            TownOfHost.Logger.Disable("SwitchSystem");
            TownOfHost.Logger.Disable("CustomRpcSender");
            TownOfHost.Logger.Disable("CoroutinPatcher");

            try
            {
                System.Console.OutputEncoding = System.Text.Encoding.UTF8;
            }
            catch
            {
                TownOfHost.Logger.Error("System.Console.OutputEncodingの変更に失敗", "Main");
            }

            // 認証関連-初期化
            DebugKeyAuth = new HashAuth(DebugKeyHash, DebugKeySalt);
            ExplosionKeyAuth = new HashAuth(ExplosionKeyHash, DebugKeySalt);

            // 認証関連-認証
            DebugModeManager.Auth(DebugKeyAuth, DebugKeyInput.Value);

            winnerList = new();
            VisibleTasksCount = false;
            MessagesToSend = new List<(string, byte, string)>();

            Preset1 = Config.Bind("Preset Name Options", "Preset1", "Preset_1");
            Preset2 = Config.Bind("Preset Name Options", "Preset2", "Preset_2");
            Preset3 = Config.Bind("Preset Name Options", "Preset3", "Preset_3");
            Preset4 = Config.Bind("Preset Name Options", "Preset4", "Preset_4");
            Preset5 = Config.Bind("Preset Name Options", "Preset5", "Preset_5");
            Preset6 = Config.Bind("Preset Name Options", "Preset6", "Preset_6");
            Preset7 = Config.Bind("Preset Name Options", "Preset7", "Preset_7");
            SKey = Config.Bind("Other", "countdata", "141c2e1c");
            MessageWait = Config.Bind("Other", "MessageWait", 1f);
            LastKillCooldown = Config.Bind("Other", "LastKillCooldown", (float)30);
            LastShapeshifterCooldown = Config.Bind("Other", "LastShapeshifterCooldown", (float)30);
            LastKickModClient = Config.Bind("Other", "LastKickModClientValue", false);

            PluginModuleInitializerAttribute.InitializeAll(true);
            Blacklist.FetchBlacklist();

            IRandom.SetInstance(new NetRandomWrapper());

            hasArgumentException = false;
            ExceptionMessage = "";

            try
            {
                AddondataInfo.SetRoleColor();

                var type = typeof(RoleBase);
                var roleClassArray =
                CustomRoleManager.AllRolesClassType = Assembly.GetAssembly(type)
                    .GetTypes()
                    .Where(x => x.IsSubclassOf(type)).ToArray();

                foreach (var roleClassType in roleClassArray)
                    roleClassType.GetField("RoleInfo")?.GetValue(type);
            }
            catch (ArgumentException ex)
            {
                TownOfHost.Logger.Error("エラー:Dictionaryの値の重複を検出しました", "LoadDictionary");
                TownOfHost.Logger.Exception(ex, "LoadDictionary");
                hasArgumentException = true;
                ExceptionMessage = ex.Message;
                ExceptionMessageIsShown = false;
            }
            TownOfHost.Logger.Info($"{Application.version}", "AmongUs Version");
            TownOfHost.Logger.Info($"{ModName} v.{PluginVersion}", "ModPluginVersion");
            var handler = TownOfHost.Logger.Handler("GitVersion");
            handler.Info($"{nameof(ThisAssembly.Git.Branch)}: {ThisAssembly.Git.Branch}");
            handler.Info($"{nameof(ThisAssembly.Git.BaseTag)}: {ThisAssembly.Git.BaseTag}");
            handler.Info($"{nameof(ThisAssembly.Git.Commit)}: {ThisAssembly.Git.Commit}");
            handler.Info($"{nameof(ThisAssembly.Git.Commits)}: {ThisAssembly.Git.Commits}");
            handler.Info($"{nameof(ThisAssembly.Git.IsDirty)}: {ThisAssembly.Git.IsDirty}");
            handler.Info($"{nameof(ThisAssembly.Git.Sha)}: {ThisAssembly.Git.Sha}");
            handler.Info($"{nameof(ThisAssembly.Git.Tag)}: {ThisAssembly.Git.Tag}");

            ClassInjector.RegisterTypeInIl2Cpp<ErrorText>();

            Harmony.PatchAll(Assembly.GetExecutingAssembly());
            Application.quitting += new Action(UtilsOutputLog.SaveNowLog);
            Application.quitting += new Action(SaveStatistics.Save);
            Statistics.NowStatistics = SaveStatistics.Load();
        }

        public static bool IsCs()
        {
            if (ServerManager.Instance == null) return false;
            var sn = ServerManager.Instance.CurrentRegion.TranslateName;
            if (sn is StringNames.ServerNA or StringNames.ServerEU or StringNames.ServerAS or StringNames.ServerSA)
                return false;
            else return true;
        }
        public static bool IsAndroid()//参考元、SNR
        {
            //Android対応は参加者限定で一旦様子見たいなぁって思ってます。
            //
            try
            {
                return Constants.GetPlatformType() == Platforms.Android;
            }
            catch (Exception e)
            {
                TownOfHost.Logger.Error(e.Message, "IsAndroidError");
                return false;
            }
        }
        public static bool IsPublicRoomAllowed(bool AllowCS = true)
        {
            if (!VersionChecker.IsSupported)
                return false;
            if (ModUpdater.BlockPublicRoom != null && ModUpdater.BlockPublicRoom.Value == true)
                return false;
            if (IsCs())
                return AllowCS;

            return AllowPublicRoom && IsPublicAvailableOnThisVersion;
        }
        public static bool IsroleAssigned
            => !SetRoleOverride || SelectRolesPatch.roleAssigned;
    }
    public enum CustomDeathReason
    {
        Kill,
        Vote,
        Suicide,
        Spell,
        FollowingSuicide,
        Bite,
        Bombed,
        Misfire,
        Torched,
        Sniped,
        Revenge,
        Counter,
        Execution,
        Infected,
        Grim,
        Disconnected,
        Fall,
        Magic,
        Guess,
        TeleportKill,
        Trap,
        NotGather,
        Hit,
        Suffocation,
        Drunk,
        etc = -1
    }
    //WinData
    public enum CustomWinner
    {
        Draw = -1,
        Default = -2,
        None = -3,
        Impostor = CustomRoles.Impostor,
        Crewmate = CustomRoles.Crewmate,
        Jester = CustomRoles.Jester,
        PlagueDoctor = CustomRoles.PlagueDoctor,
        Terrorist = CustomRoles.Terrorist,
        Lovers = CustomRoles.Lovers,
        RedLovers = CustomRoles.RedLovers,
        YellowLovers = CustomRoles.YellowLovers,
        BlueLovers = CustomRoles.BlueLovers,
        GreenLovers = CustomRoles.GreenLovers,
        WhiteLovers = CustomRoles.WhiteLovers,
        PurpleLovers = CustomRoles.PurpleLovers,
        MadonnaLovers = CustomRoles.MadonnaLovers,
        PureLovers = CustomRoles.PureLovers,
        OneLove = CustomRoles.OneLove,
        Executioner = CustomRoles.Executioner,
        Arsonist = CustomRoles.Arsonist,
        Egoist = CustomRoles.Egoist,
        Jackal = CustomRoles.Jackal,
        Remotekiller = CustomRoles.Remotekiller,
        Chef = CustomRoles.Chef,
        Monochromer = CustomRoles.Monochromer,
        GrimReaper = CustomRoles.GrimReaper,
        CountKiller = CustomRoles.CountKiller,
        Workaholic = CustomRoles.Workaholic,
        MassMedia = CustomRoles.MassMedia,
        SantaClaus = CustomRoles.SantaClaus,
        DoppelGanger = CustomRoles.DoppelGanger,
        Vulture = CustomRoles.Vulture,
        CurseMaker = CustomRoles.CurseMaker,
        Fox = CustomRoles.Fox,
        PhantomThief = CustomRoles.PhantomThief,
        MilkyWay = CustomRoles.Vega,
        MadBetrayer = CustomRoles.MadBetrayer,
        Strawdoll = CustomRoles.Strawdoll,
        Missioneer = CustomRoles.Missioneer,

        TaskPlayerB = CustomRoles.TaskPlayerB,
    }
    public enum SuffixModes
    {
        None = 0,
        TOH,
        Streaming,
        Recording,
        RoomHost,
        OriginalName,
        Timer
    }
    public enum VoteMode
    {
        Default,
        Suicide,
        SelfVote,
        Skip
    }

    public enum TieMode
    {
        Default,
        All,
        Random
    }

    public enum CombinationRoles
    {
        None,
        AssassinandMerlin,
        DriverandBraid,
        FoolandNue,
        VegaandAltair
    }
}
