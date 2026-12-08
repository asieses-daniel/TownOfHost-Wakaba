using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using UnityEngine;

using TownOfHost.Patches.ISystemType;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Impostor;

/// <summary>
/// わかば村オリジナル: ベントウォーカー<br/>
/// 普通のベント移動ができる。ベントの中で設定した秒数のあいだ移動しなかったら、決まったベントへワープする。<br/>
/// エアシップ・ポーラス・スケルド・ファングルは <see cref="MapWarps"/> の表のとおり(表にないベントではワープしない)。
/// ほかのマップは、今いるベントとつながっていない(矢印でたどり着けない)ベントのうち、番号が次のベントへワープする。<br/>
/// ワープした先のベントでも、普通に移動できる。
/// </summary>
public sealed class VentWalker : RoleBase, IImpostor
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(VentWalker),
            player => new VentWalker(player),
            CustomRoles.VentWalker,
            () => RoleTypes.Impostor,
            CustomRoleTypes.Impostor,
            40000,
            SetupOptionItem,
            "Vw",
            OptionSort: (8, 7)
        );
    public VentWalker(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        KillCooldown = OptionKillCooldown.GetFloat();
        WarpWaitTime = OptionWarpWaitTime.GetFloat();
        IdleTimer = 0f;
    }

    /// <summary>
    /// マップごとのワープ先(ベントの番号)。キーは今いるベント、値はワープ先。<br/>
    /// 表があるマップでは、表にないベントではワープしない。表がないマップは <see cref="NextUnconnectedVent"/>
    /// </summary>
    static readonly Dictionary<MapNames, Dictionary<int, int>> MapWarps = new()
    {
        // エアシップ: 0 金庫室 / 1 コックピット / 2 展望デッキ / 3 エンジンルーム / 4 キッチン / 5 メインホール(右下) /
        // 6 メインホール(右上) / 7 昇降機(右) / 8 昇降機(左) / 9 シャワー室 / 10 アーカイブ / 11 貨物室
        [MapNames.Airship] = new()
        {
            [0] = 8,   // 金庫室 → 昇降機(左)
            [1] = 3,   // コックピット → エンジンルーム
            [2] = 4,   // 展望デッキ → キッチン
            [3] = 1,   // エンジンルーム → コックピット
            [4] = 2,   // キッチン → 展望デッキ
            [5] = 6,   // メインホール(右下) → メインホール(右上)
            [6] = 5,   // メインホール(右上) → メインホール(右下)
            [7] = 10,  // 昇降機(右) → アーカイブ
            [8] = 0,   // 昇降機(左) → 金庫室
            [10] = 7,  // アーカイブ → 昇降機(右)
        },
        // ポーラス: 0 電気室 / 1 電気室の南の外 / 2 酸素ルーム / 3 通信室 / 4 オフィス / 5 管理室 / 6 研究室(トイレ) /
        // 7 研究室の南の外 / 8 保管庫 / 9 研究室側の建物の外(北東) / 10 電気室側の建物の外(北西) / 11 管理室の南西の外
        [MapNames.Polus] = new()
        {
            [0] = 10,  // 電気室 → 電気室側の建物の外(北西)
            [10] = 0,  // 電気室側の建物の外(北西) → 電気室
            [1] = 3,   // 電気室の南の外 → 通信室
            [3] = 1,   // 通信室 → 電気室の南の外
            [4] = 5,   // オフィス → 管理室
            [5] = 4,   // 管理室 → オフィス
            [8] = 9,   // 保管庫 → 研究室側の建物の外(北東)
            [9] = 8,   // 研究室側の建物の外(北東) → 保管庫
        },
        // スケルド: 0 管理室 / 1 通路 / 2 カフェテリア / 3 電気室 / 4 上部エンジン / 5 セキュリティルーム / 6 医務室 /
        // 7 ウェポンルーム / 8 原子炉(下) / 9 下部エンジン / 10 シールドルーム / 11 原子炉(上) / 12 ナビゲーション(上) / 13 ナビゲーション(下)
        [MapNames.Skeld] = new()
        {
            [2] = 7,   // カフェテリア → ウェポンルーム
            [7] = 2,   // ウェポンルーム → カフェテリア
            [0] = 3,   // 管理室 → 電気室
            [3] = 0,   // 電気室 → 管理室
            [5] = 9,   // セキュリティルーム → 下部エンジン
            [9] = 5,   // 下部エンジン → セキュリティルーム
            [8] = 11,  // 原子炉(下) → 原子炉(上)
            [11] = 8,  // 原子炉(上) → 原子炉(下)
            [12] = 13, // ナビゲーション(上) → ナビゲーション(下)
            [13] = 12, // ナビゲーション(下) → ナビゲーション(上)
        },
        // ファングル: 0 通信室 / 1 キッチン / 2 展望台 / 3 保管庫 / 4 ジャングル(研究室のそば) / 5 ジャングル(原子炉のそば) /
        // 6 ジャングル(研究室の東) / 7 ジャングル(南東) / 8 スプラッシュゾーン / 9 会議室
        [MapNames.Fungle] = new()
        {
            [1] = 8,   // キッチン → スプラッシュゾーン
            [8] = 1,   // スプラッシュゾーン → キッチン
            [6] = 4,   // ジャングル(研究室の東) → ジャングル(研究室のそば)
            [4] = 6,   // ジャングル(研究室のそば) → ジャングル(研究室の東)
            [3] = 2,   // 保管庫 → 展望台
            [2] = 3,   // 展望台 → 保管庫
            [7] = 5,   // ジャングル(南東) → ジャングル(原子炉のそば)
            [5] = 7,   // ジャングル(原子炉のそば) → ジャングル(南東)
        },
    };

    static OptionItem OptionKillCooldown;
    static OptionItem OptionWarpWaitTime;
    enum OptionName
    {
        VentWalkerWarpWaitTime,
    }
    static float KillCooldown;
    static float WarpWaitTime;

    /// <summary>ベントの中で移動しないでいる時間</summary>
    float IdleTimer;

    static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, OptionBaseCoolTime, 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionWarpWaitTime = FloatOptionItem.Create(RoleInfo, 11, OptionName.VentWalkerWarpWaitTime, new(1f, 30f, 0.5f), 3f, false)
            .SetValueFormat(OptionFormat.Seconds);
    }

    float IKiller.CalculateKillCooldown() => KillCooldown;

    public override bool OnEnterVent(PlayerPhysics physics, int ventId)
    {
        IdleTimer = 0f;
        return true;
    }

    /// <summary>ベントに入ったとき・ベントを移動したときは、待ち時間を最初から数え直す</summary>
    public override void OnVentilationSystemUpdate(PlayerControl user, VentilationSystem.Operation operation, int ventId)
    {
        if (user.PlayerId != Player.PlayerId) return;
        if (operation is VentilationSystem.Operation.Enter or VentilationSystem.Operation.Move) IdleTimer = 0f;
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask) return;
        if (!Player.IsAlive() || !Player.inVent)
        {
            IdleTimer = 0f;
            return;
        }

        IdleTimer += Time.fixedDeltaTime;
        if (IdleTimer < WarpWaitTime) return;
        IdleTimer = 0f;

        if (!VentilationSystemUpdateSystemPatch.NowVentId.TryGetValue(Player.PlayerId, out var nowId)) return;
        var from = ShipStatus.Instance.AllVents.FirstOrDefault(vent => vent.Id == nowId);
        var to = WarpTarget(from);
        if (from == null || to == null) return;
        Warp(from, to);
    }

    /// <summary>ワープ先。表があるマップは表のとおり、ほかのマップはつながっていない次の番号のベント</summary>
    static Vent WarpTarget(Vent from)
    {
        if (from == null) return null;
        if (!MapWarps.TryGetValue((MapNames)Main.NormalOptions.MapId, out var warps)) return NextUnconnectedVent(from);
        if (!warps.TryGetValue(from.Id, out var toId)) return null;
        return ShipStatus.Instance.AllVents.FirstOrDefault(vent => vent.Id == toId);
    }

    /// <summary>
    /// 今いるベントから矢印でたどり着けるベントを除いて、番号が次のベントを返す(最後まで行ったら最初に戻る)。
    /// すべてつながっていれば null
    /// </summary>
    static Vent NextUnconnectedVent(Vent from)
    {
        if (from == null) return null;

        // 矢印でたどり着けるベントをすべて集める
        var connected = new HashSet<int> { from.Id };
        var queue = new Queue<Vent>();
        queue.Enqueue(from);
        while (queue.Count > 0)
        {
            foreach (var nearby in queue.Dequeue().NearbyVents)
            {
                if (nearby == null || !connected.Add(nearby.Id)) continue;
                queue.Enqueue(nearby);
            }
        }

        var candidates = ShipStatus.Instance.AllVents
            .Where(vent => !connected.Contains(vent.Id))
            .OrderBy(vent => vent.Id)
            .ToArray();
        if (candidates.Length == 0) return null;
        return candidates.FirstOrDefault(vent => vent.Id > from.Id) ?? candidates[0];
    }

    void Warp(Vent from, Vent to)
    {
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()}: ベント{from.Id} → ベント{to.Id} へワープ", "VentWalker");
        VentilationSystemUpdateSystemPatch.NowVentId[Player.PlayerId] = (byte)to.Id;

        if (Player.PlayerId == PlayerControl.LocalPlayer.PlayerId)
        {
            // ホスト本人: 画面上でベントの矢印を押したときと同じ処理で移す
            if (!from.TryMoveToVent(to, out var error))
                Logger.Warn($"ワープできなかった: {error}", "VentWalker");
            return;
        }

        // ほかの人: 位置を移してから、その人の画面でだけ「前のベントから出て、ワープ先のベントに入る」を行わせる。
        // こうしないと、その人の画面ではワープ先のベントの矢印が出ない
        // ベントの矢印で移動したときと同じ位置(ベントの位置から当たり判定の分ずらす)に置く
        Player.RpcSnapToForced((Vector2)to.transform.position - Player.Collider.offset);
        var clientId = Player.GetClientId();
        var sender = CustomRpcSender.Create("VentWalker Warp", SendOption.Reliable);
        sender.AutoStartRpc(Player.MyPhysics.NetId, RpcCalls.BootFromVent, clientId)
            .Write(from.Id).EndRpc();
        sender.AutoStartRpc(Player.MyPhysics.NetId, RpcCalls.EnterVent, clientId)
            .Write(to.Id).EndRpc();
        sender.EndMessage();
        sender.SendMessage();
    }
}
