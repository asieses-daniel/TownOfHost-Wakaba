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
/// 普通のベント移動(矢印での移動)はできない。ベントの中にいると、設定した秒数ごとに番号が次のベントへ移動する
/// (最後の番号の次は最初の番号に戻る)。<br/>
/// ベントウォーカーが配役設定されていれば、実際に配られたか・生きているかにかかわらず、
/// 会議のたびに全員へ移動するベントの順番を「→」でつないで知らせる。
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
        MoveInterval = OptionMoveInterval.GetFloat();
        MoveTimer = 0f;
    }

    /// <summary>
    /// 移動順のお知らせに使う、マップごとのベントの場所の名前(キーはベントの番号)。
    /// 表がないマップは、ベントのある部屋の名前を使う
    /// </summary>
    static readonly Dictionary<MapNames, string[]> VentNames = new()
    {
        [MapNames.Skeld] = ["管理室", "通路", "カフェテリア", "電気室", "上部エンジン", "セキュリティルーム", "医務室",
            "ウェポンルーム", "原子炉(下)", "下部エンジン", "シールドルーム", "原子炉(上)", "ナビゲーション(上)", "ナビゲーション(下)"],
        [MapNames.Polus] = ["電気室", "電気室の南の外", "酸素ルーム", "通信室", "オフィス", "管理室", "研究室(トイレ)",
            "研究室の南の外", "保管庫", "研究室側の建物の外(北東)", "電気室側の建物の外(北西)", "管理室の南西の外"],
        [MapNames.Airship] = ["金庫室", "コックピット", "展望デッキ", "エンジンルーム", "キッチン", "メインホール(右下)",
            "メインホール(右上)", "昇降機(右)", "昇降機(左)", "シャワー室", "アーカイブ", "貨物室"],
        [MapNames.Fungle] = ["通信室", "キッチン", "展望台", "保管庫", "ジャングル(研究室のそば)", "ジャングル(原子炉のそば)",
            "ジャングル(研究室の東)", "ジャングル(南東)", "スプラッシュゾーン", "会議室"],
    };

    static OptionItem OptionKillCooldown;
    static OptionItem OptionMoveInterval;
    enum OptionName
    {
        VentWalkerWarpWaitTime,
    }
    static float KillCooldown;
    static float MoveInterval;

    /// <summary>今のベントに来てからの時間 [ホストのみ]</summary>
    float MoveTimer;
    /// <summary>最後に移した位置と時刻。移動の瞬間にベントから出たときの置き直しに使う [ホストのみ]</summary>
    Vector2? LastMovePosition;
    float LastMoveTime;
    /// <summary>移動の直後にベントから出たら、移動先へ置き直す時間(秒)</summary>
    const float ExitFixWindow = 1f;
    /// <summary>
    /// 位置を移す通信の番号をどれだけ先へ進めるか。
    /// 本人の画面は、自分がすでに送った番号より古い位置の移動を無視するので、十分に先へ進めておく
    /// </summary>
    const ushort SnapSequenceStep = 100;

    static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, OptionBaseCoolTime, 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        // 設定の保存先を変えないよう、項目名(キー)は前の「ワープまでの待ち時間」のまま使う
        OptionMoveInterval = FloatOptionItem.Create(RoleInfo, 11, OptionName.VentWalkerWarpWaitTime, new(1f, 30f, 0.5f), 3f, false)
            .SetValueFormat(OptionFormat.Seconds);
    }

    float IKiller.CalculateKillCooldown() => KillCooldown;

    /// <summary>矢印でのベント移動はできない(矢印を出さない)</summary>
    public override bool CanVentMoving(PlayerPhysics physics, int ventId) => false;

    public override bool OnEnterVent(PlayerPhysics physics, int ventId)
    {
        MoveTimer = 0f;
        return true;
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask) return;

        // 移動の瞬間にベントから出ると、本人の画面とほかの人の画面で位置が食い違うことがあるので、移動先へ置き直してそろえる
        if (LastMovePosition is Vector2 movePosition)
        {
            if (Time.time - LastMoveTime > ExitFixWindow) LastMovePosition = null;
            else if (!Player.inVent)
            {
                LastMovePosition = null;
                if (Player.IsAlive() && !GameStates.CalledMeeting && !GameStates.IsMeeting)
                {
                    Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()}: 移動の直後にベントから出たので、移動先へ置き直す", "VentWalker");
                    SnapTo(movePosition);
                }
            }
        }

        // 会議が呼ばれてから始まるまでの間に動かすと、Modなしの人の画面が暗転することがあるので止める
        if (GameStates.CalledMeeting || GameStates.IsMeeting || !Player.IsAlive() || !Player.inVent)
        {
            MoveTimer = 0f;
            return;
        }

        MoveTimer += Time.fixedDeltaTime;
        if (MoveTimer < MoveInterval) return;
        MoveTimer = 0f;

        if (!VentilationSystemUpdateSystemPatch.NowVentId.TryGetValue(Player.PlayerId, out var nowId)) return;
        var to = NextVent(nowId);
        if (to == null) return;
        MoveTo(nowId, to);
    }

    /// <summary>全ベントを番号順に並べたもの</summary>
    static Vent[] OrderedVents() => ShipStatus.Instance.AllVents.OrderBy(vent => vent.Id).ToArray();

    /// <summary>番号が次のベント(最後の番号の次は最初の番号)</summary>
    static Vent NextVent(int nowId)
    {
        var vents = OrderedVents();
        if (vents.Length <= 1) return null;
        return vents.FirstOrDefault(vent => vent.Id > nowId) ?? vents[0];
    }

    /// <summary>
    /// ベントの中にいるまま、位置だけ次のベントへ移す(モグラと同じやり方)。
    /// 矢印は出さない役職なので、Modのありなしにかかわらず同じ処理でよい
    /// </summary>
    void MoveTo(int fromId, Vent to)
    {
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()}: ベント{fromId} → ベント{to.Id} へ移動", "VentWalker");
        VentilationSystemUpdateSystemPatch.NowVentId[Player.PlayerId] = (byte)to.Id;

        var position = (Vector2)to.transform.position - Player.Collider.offset;
        SnapTo(position);
        LastMovePosition = position;
        LastMoveTime = Time.time;
    }

    /// <summary>
    /// 全員の画面で同じ位置へ移す [ホストのみ]。
    /// 通信の番号を十分に先へ進めて、本人の画面でも無視されないようにする
    /// </summary>
    void SnapTo(Vector2 position)
    {
        var netTransform = Player.NetTransform;
        var sequenceId = (ushort)(netTransform.lastSequenceId + SnapSequenceStep);
        netTransform.SnapTo(position, sequenceId);
        var writer = AmongUsClient.Instance.StartRpcImmediately(netTransform.NetId, (byte)RpcCalls.SnapTo, SendOption.Reliable);
        NetHelpers.WriteVector2(position, writer);
        writer.Write(sequenceId);
        AmongUsClient.Instance.FinishRpcImmediately(writer);
    }

    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        MoveTimer = 0f;
        LastMovePosition = null;
    }

    /// <summary>
    /// 会議のはじめに、ベントウォーカーが移動するベントの順番を全員へ知らせる [ホストのみ]。
    /// 配役設定されていれば、実際に配られたか・生きているかにかかわらず送る
    /// </summary>
    public static void SendMoveOrder()
    {
        if (!AmongUsClient.Instance.AmHost || !CustomRoles.VentWalker.IsEnable() || ShipStatus.Instance == null) return;
        var vents = OrderedVents();
        if (vents.Length == 0) return;

        var names = vents.Select(VentName).ToList();
        names.Add(GetString("VentWalkerOrderLoop"));
        var text = string.Join(" → ", names);
        var title = Utils.ColorString(Palette.ImpostorRed, GetString("VentWalkerOrderTitle"));
        Utils.SendMessage(text, title: title);
        MeetingHudPatch.StartPatch.meetingsends.Add((byte.MaxValue, title, text));
    }

    /// <summary>ベントの場所の名前</summary>
    static string VentName(Vent vent)
    {
        if (Main.UseingJapanese && VentNames.TryGetValue((MapNames)Main.NormalOptions.MapId, out var names)
            && vent.Id >= 0 && vent.Id < names.Length)
        {
            return names[vent.Id];
        }
        return ((Vector2)vent.transform.position).GetShipRoomName();
    }
}
