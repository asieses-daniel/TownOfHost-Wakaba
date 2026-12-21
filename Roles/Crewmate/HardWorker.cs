using System.Linq;
using AmongUs.GameOptions;

using TownOfHost.Roles.Core;

namespace TownOfHost.Roles.Crewmate;

/// <summary>
/// TOHW オリジナル: がんばり屋さん
/// 試合開始時に、割り当てられたタスクのうち通常・ロング・ショートを1個ずつ完了済みにする。
/// (タスク自体は他のクルーと同じように割り当てられ、そのうち3個が免除される)
/// </summary>
public sealed class HardWorker : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(HardWorker),
            player => new HardWorker(player),
            CustomRoles.HardWorker,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Crewmate,
            38900,
            null,
            "Hw",
            "#39FEDB",
            (3, 10)
        );
    public HardWorker(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    { }

    enum TaskKind { Common, Long, Short }

    public override void StartGameTasks()
    {
        if (!AmongUsClient.Instance.AmHost || Player == null || ShipStatus.Instance == null) return;

        var ship = ShipStatus.Instance;
        // 通常・ロング・ショートを1個ずつ完了済みにする
        foreach (var kind in new[] { TaskKind.Common, TaskKind.Long, TaskKind.Short })
        {
            var task = Player.myTasks.ToArray()
                .FirstOrDefault(t => t != null && !t.IsComplete && GetKind(ship, t.TaskType) == kind);
            if (task == null) continue;
            Logger.Info($"{Player.Data?.PlayerName}: {kind}タスク {task.TaskType} を免除", "HardWorker");
            Player.RpcCompleteTask(task.Id);
        }
    }

    /// <summary>タスクの種類が通常・ロング・ショートのどれかを、マップのタスク一覧から調べる</summary>
    static TaskKind? GetKind(ShipStatus ship, TaskTypes type)
    {
        if (ship.CommonTasks.Any(t => t.TaskType == type)) return TaskKind.Common;
        if (ship.LongTasks.Any(t => t.TaskType == type)) return TaskKind.Long;
        if (ship.ShortTasks.Any(t => t.TaskType == type)) return TaskKind.Short;
        return null;
    }
}
