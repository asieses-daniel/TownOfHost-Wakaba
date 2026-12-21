using System.Linq;
using AmongUs.GameOptions;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

using TownOfHost.Roles.Core;

namespace TownOfHost.Roles.Crewmate;

/// <summary>
/// TOHW オリジナル: 電気設備士
/// 割り当てられるタスクがすべて配線タスクになる。
/// (タスクの数は通常どおり。配線タスクがないマップでは普通に割り当てる)
/// </summary>
public sealed class Electrician : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Electrician),
            player => new Electrician(player),
            CustomRoles.Electrician,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Crewmate,
            39400,
            null,
            "El",
            "#F2C12E",
            (3, 15)
        );
    public Electrician(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    { }

    /// <summary>
    /// 配線タスクだけのタスクIDを作る。[ホストのみ]
    /// </summary>
    /// <param name="count">割り当てるタスクの数</param>
    /// <returns>配線タスクがないマップならfalse</returns>
    public static bool TryGetWiringTasks(int count, out Il2CppStructArray<byte> taskIds)
    {
        taskIds = null;
        var wiring = ShipStatus.Instance?.CommonTasks.FirstOrDefault(task => task.TaskType == TaskTypes.FixWiring);
        if (wiring == null) return false;

        if (count < 1) count = 1;
        taskIds = new Il2CppStructArray<byte>(count);
        for (var i = 0; i < count; i++)
        {
            taskIds[i] = (byte)wiring.Index;
        }
        return true;
    }
}
