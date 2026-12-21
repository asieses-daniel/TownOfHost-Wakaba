using AmongUs.GameOptions;

using TownOfHost.Roles.Core;

namespace TownOfHost.Roles.Crewmate;

/// <summary>
/// TOHW オリジナル: デジタルデトックス
/// アドミン・バイタル・カメラ(ドアログ含む)を使えない。
/// そのかわり、停電の影響を受けない(ムーンと同じ仕組み)。
/// 通信妨害中も、自分のタスク数が隠れない。
/// 機器を使えないのは DisableDevice、停電は PlayerGameOptionsSender、タスク数は UtilsRoleText で判定している。
/// </summary>
public sealed class AnalogVillager : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(AnalogVillager),
            player => new AnalogVillager(player),
            CustomRoles.AnalogVillager,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Crewmate,
            40700,
            null,
            "av",
            "#8b6b4a",
            (3, 21)
        );
    public AnalogVillager(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    { }
}
