using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;

using TownOfHost.Roles;
using TownOfHost.Roles.Core;

namespace TownOfHost.Modules;

/// <summary>
/// わかば村: 役職割り当てのアルゴリズム「固定」。
/// 役職ごとに、その役職を誰に配役するかを指定できる。
/// 役職が出現するかどうかは今までどおり出現率で決まり、出現したときだけ指定した人に配役する。
/// 指定した役職が出現しなかった人や、指定のない人には、ほかの役職がランダムで配役される。
/// </summary>
public static class FixedRoleAssign
{
    /// <summary>役職割り当てのアルゴリズムの選択肢のうち「固定」の番号</summary>
    public const int AlgorithmId = 5;
    /// <summary>idの始まり(1_005_000 + 役職の番号)</summary>
    const int IdStart = 1_005_000;

    static readonly Dictionary<CustomRoles, OptionItem> PlayerOptions = new();

    /// <summary>この試合で、役職ごとに決まった人</summary>
    static readonly Dictionary<CustomRoles, byte> Planned = new();
    /// <summary>この試合で、役職が決まっている人(ランダムの配役からは外す)</summary>
    static readonly Dictionary<byte, CustomRoles> Reserved = new();

    public static bool IsEnabled => Options.RoleAssigningAlgorithm.GetValue() == AlgorithmId;

    /// <summary>役職割り当てのアルゴリズムの下に、役職ごとの「誰に配役するか」を作る</summary>
    public static void SetupOptions(OptionItem parent)
    {
        PlayerOptions.Clear();
        foreach (var role in CustomRoleManager.AllRolesInfo.Keys.OrderBy(r => (int)r))
        {
            if (!role.IsMainRole() || role.IsVanilla()) continue;
            var r = role;
            // 役職の番号(enum)は役職を追加・削除するとずれるので、役職ごとに固定の ConfigId から ID を作る
            var opt = new PlayerSelectOptionItem(IdStart + CustomRoleManager.AllRolesInfo[role].ConfigId, $"FixedAssign.{role}", TabGroup.MainSettings);
            opt.SetParent(parent)
                .SetOptionName(() => Utils.ColorString(UtilsRoleText.GetRoleColor(r), UtilsRoleText.GetRoleName(r)))
                // 「固定」を選んでいて、その役職が出現する設定のときだけ表示する
                .SetEnabled(() => IsEnabled && r.IsEnable());
            PlayerOptions[role] = opt;
        }
    }

    /// <summary>
    /// 試合開始時、出現が決まった役職について誰に配役するかを決める。
    /// RoleAssignManager.SelectAssignRolesのあとに呼ぶ。
    /// </summary>
    public static void Plan()
    {
        Planned.Clear();
        Reserved.Clear();
        if (!IsEnabled) return;
        if (!GameModeManager.IsStandardClass()) return;

        foreach (var (role, opt) in PlayerOptions)
        {
            var value = opt.GetInt();
            if (value <= 0) continue;
            if (!role.IsPresent()) continue;

            var playerId = (byte)(value - 1);
            var player = PlayerCatch.GetPlayerById(playerId);
            if (player == null)
            {
                Logger.Info($"{role}: 指定した人(ID{playerId})がいないため、ランダムで配役", "FixedRoleAssign");
                continue;
            }
            if (Options.EnableGM.GetBool() && player.PlayerId == PlayerControl.LocalPlayer.PlayerId) continue;
            if (Reserved.TryGetValue(playerId, out var other))
            {
                Logger.Info($"{role}: {player.Data.GetLogPlayerName()} は {other} に決まっているため、ランダムで配役", "FixedRoleAssign");
                continue;
            }
            Planned[role] = playerId;
            Reserved[playerId] = role;
            Logger.Info($"{role} => {player.Data.GetLogPlayerName()} に固定", "FixedRoleAssign");
        }
    }

    /// <summary>試合開始の処理が終わったら片付ける</summary>
    public static void Clear()
    {
        Planned.Clear();
        Reserved.Clear();
    }

    /// <summary>役職を直接配る(Desync)役職か。SelectRolesPatchの条件と同じ</summary>
    public static bool IsDesyncRole(CustomRoles role)
    {
        var info = CustomRoleManager.GetRoleInfo(role);
        return (info?.IsDesyncImpostor ?? false) || role.IsMadmate() || (role.IsNeutral());
    }

    /// <summary>
    /// バニラの役職(インポスター・エンジニアなど)を元にする役職を、決まった人へ先に配る。
    /// バニラの割り当てから外し、その人にはもとになるバニラの役職を先に付けておく。
    /// </summary>
    public static void PreAssignBaseRoles(List<PlayerControl> allPlayers)
    {
        foreach (var (role, playerId) in Planned)
        {
            if (IsDesyncRole(role)) continue;
            var player = allPlayers.FirstOrDefault(p => p.PlayerId == playerId);
            if (player == null) continue;

            allPlayers.Remove(player);
            player.RpcSetRole(role.GetRoleTypes(), Main.SetRoleOverride && GameModeManager.IsStandardClass());
            // バニラの割り当ての対象から外す(試合開始後に戻る)
            player.Data.IsDead = true;
            Logger.Info($"{player.Data.GetLogPlayerName()} に {role.GetRoleTypes()} を先に付ける({role})", "FixedRoleAssign");
        }
    }

    /// <summary>先に配った人数(バニラの役職ごと)。バニラに配ってもらう人数から引く</summary>
    public static int PreAssignedCount(CustomRoles role)
        => Planned.ContainsKey(role) && !IsDesyncRole(role) ? 1 : 0;

    /// <summary>先に配った人のうち、インポスター陣営のバニラ役職の人数</summary>
    public static int PreAssignedImpostorCount()
        => Planned.Keys.Count(role => !IsDesyncRole(role) && role.GetRoleTypes() is RoleTypes.Impostor or RoleTypes.Shapeshifter or RoleTypes.Phantom or RoleTypes.Viper);

    /// <summary>
    /// 役職を配る人を選ぶ。決まった人がいればその人、いなければほかの役職に決まっている人を除いてランダム。
    /// 固定がないときは今までどおりのランダム。
    /// </summary>
    public static PlayerControl PickPlayer(CustomRoles role, List<PlayerControl> players, IRandom rand)
    {
        if (Reserved.Count == 0) return players[rand.Next(0, players.Count)];

        if (Planned.TryGetValue(role, out var fixedId))
        {
            var fixedPlayer = players.FirstOrDefault(p => p.PlayerId == fixedId);
            if (fixedPlayer != null)
            {
                // 同じ役職が複数いるときは、2人目からランダム
                Planned.Remove(role);
                return fixedPlayer;
            }
        }
        // ほかの役職に決まっている人は選ばない
        var candidates = players.Where(p => !Reserved.TryGetValue(p.PlayerId, out var reservedRole) || reservedRole == role).ToList();
        if (candidates.Count == 0) return null;
        return candidates[rand.Next(0, candidates.Count)];
    }
}

/// <summary>
/// わかば村: プレイヤーを選ぶ設定。0はランダム、1以降は「PlayerId + 1」の人。
/// 表示はその人の名前になる。
/// </summary>
public class PlayerSelectOptionItem : IntegerOptionItem
{
    public PlayerSelectOptionItem(int id, string name, TabGroup tab)
    : base(id, name, 0, tab, false, new IntegerValueRule(0, 15, 1))
    { }

    string GetPlayerText()
    {
        var value = GetInt();
        if (value <= 0) return Translator.GetString("FixedAssign.Random");
        var playerId = (byte)(value - 1);
        var info = GameData.Instance?.GetPlayerById(playerId);
        if (info != null && !info.Disconnected && info.PlayerName is { } name && name != "")
            return Utils.ColorString(Palette.PlayerColors[info.DefaultOutfit.ColorId], name);
        return string.Format(Translator.GetString("FixedAssign.Absent"), playerId);
    }
    public override string GetString() => GetPlayerText();
    public override string GetValueString(bool coloroff) => GetPlayerText();
    public override string GetTextString() => GetPlayerText();
}
