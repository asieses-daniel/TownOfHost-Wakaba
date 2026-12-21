using AmongUs.GameOptions;

using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Crewmate;

/// <summary>
/// TOHW オリジナル: 割り切り職人
/// 配電盤のスイッチをひとつあげるだけで、停電がすべて直る。
/// そのかわり、コミュニケーションのサボタージュは直せない。
/// </summary>
public sealed class Pragmatist : RoleBase, ISystemTypeUpdateHook
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Pragmatist),
            player => new Pragmatist(player),
            CustomRoles.Pragmatist,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Crewmate,
            39900,
            null,
            "Pg",
            "#ED53B9",
            (3, 19)
        );
    public Pragmatist(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    { }

    bool ISystemTypeUpdateHook.UpdateSwitchSystem(SwitchSystem switchSystem, byte amount)
    {
        if (amount.HasBit(SwitchSystem.DamageSystem)) return true;
        // 停電中でなければ普通にスイッチを動かす
        if (switchSystem.ActualSwitches == switchSystem.ExpectedSwitches) return true;

        // 今から動かすスイッチ以外をすべて正解にしておく(動かすと全部そろって直る)
        var fixbit = 1 << amount;
        switchSystem.ActualSwitches = (byte)(switchSystem.ExpectedSwitches ^ fixbit);
        Logger.Info($"{Player.Data.GetLogPlayerName()} がスイッチをひとつあげて停電を直した", "Pragmatist");
        return true;
    }

    // コミュニケーションのサボタージュは直せない
    bool ISystemTypeUpdateHook.UpdateHudOverrideSystem(HudOverrideSystemType hudOverrideSystem, byte amount) => false;
    bool ISystemTypeUpdateHook.UpdateHqHudSystem(HqHudSystemType hqHudSystemType, byte amount) => false;
}
