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
/// TOHW オリジナル: ベントウォーカー<br/>
/// 普通のベント移動(矢印での移動)はできない。ベントの中にいると、設定した秒数ごとに、ベントのつながりに沿って次のベントへ移動する
/// (つながりをたどり終えたら次のつながりへ移り、すべてめぐったら最初に戻る)。<br/>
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
        KillCooldownInVent = OptionKillCooldownInVent.GetBool();
        MoveTimer = 0f;
        CooldownEstimate = float.MaxValue;
        WasInVent = false;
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
    static OptionItem OptionKillCooldownInVent;
    enum OptionName
    {
        VentWalkerWarpWaitTime,
        VentWalkerKillCooldownInVent,
    }
    static float KillCooldown;
    static float MoveInterval;
    static bool KillCooldownInVent;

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
        OptionKillCooldownInVent = BooleanOptionItem.Create(RoleInfo, 12, OptionName.VentWalkerKillCooldownInVent, false, false);
    }

    float IKiller.CalculateKillCooldown() => KillCooldown;

    #region ベントの中でもキルクールを進める
    // Among Us では、ベントの中にいるあいだキルクールが止まる(本人の画面が数えている)。
    // 設定が ON なら、ホストが本人の画面のキルクールを見積もっておき、ベントから出たときに
    // 「入ったときの残り − ベントにいた時間」に直す(ホスト・Mod あり・Mod なしとも同じ)。

    /// <summary>本人の画面のキルクールの残りの見積もり(ベントの中では止まる) [ホストのみ]</summary>
    float CooldownEstimate;
    /// <summary>前のフレームでベントの中にいたか [ホストのみ]</summary>
    bool WasInVent;
    /// <summary>ベントに入ったときのキルクールの残り [ホストのみ]</summary>
    float CooldownAtEnter;
    /// <summary>ベントに入った時刻(キルクール用) [ホストのみ]</summary>
    float VentEnterTimeForCooldown;

    /// <summary>実際のキルクール(SetKillCooldown の直後は一時的に2倍の値が入るので、設定値を上限にする)</summary>
    float CurrentKillCooldown
        => Main.AllPlayerKillCooldown.TryGetValue(Player.PlayerId, out var cooldown)
            ? Mathf.Min(cooldown, KillCooldown)
            : KillCooldown;

    /// <summary>ホストがこのプレイヤーのキルクールを設定したときに呼ばれる(ゲーム開始時の10秒など)</summary>
    public void OnSetKillCooldown(float cooldown)
        => CooldownEstimate = Mathf.Min(cooldown, KillCooldown);

    public override void StartGameTasks()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        // ゲーム開始時のキルクール設定がまだ来ていなければ、バニラと同じ10秒にしておく
        if (CooldownEstimate == float.MaxValue) CooldownEstimate = 10f;
    }

    public override void AfterMeetingTasks()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        CooldownEstimate = CurrentKillCooldown;
        WasInVent = false;
    }

    void IKiller.OnMurderPlayerAsKiller(MurderInfo info)
    {
        if (!AmongUsClient.Instance.AmHost || !Is(info.AttemptKiller)) return;
        CooldownEstimate = CurrentKillCooldown;
    }

    void IKiller.OnCheckMurderDontKill(MurderInfo info)
    {
        if (!AmongUsClient.Instance.AmHost || !Is(info.AttemptKiller)) return;
        // ガードされてもキルクールは消費する
        CooldownEstimate = CurrentKillCooldown;
    }

    /// <summary>キルクールの見積もりを進め、ベントから出たときにベントにいた分を減らす [ホストのみ]</summary>
    void UpdateCooldownInVent()
    {
        if (!KillCooldownInVent || CooldownEstimate == float.MaxValue) return;
        if (GameStates.CalledMeeting || GameStates.IsMeeting || !Player.IsAlive())
        {
            WasInVent = false;
            return;
        }

        var inVent = Player.inVent;
        if (inVent && !WasInVent)
        {
            CooldownAtEnter = CooldownEstimate;
            VentEnterTimeForCooldown = Time.time;
        }
        else if (!inVent && WasInVent)
        {
            var stayed = Time.time - VentEnterTimeForCooldown;
            // 入ったときにクールが残っていて、少しでもベントにいたら、本人の画面のクールを進めた値に直す
            if (CooldownAtEnter > 0f && stayed >= 0.5f)
            {
                var remaining = Mathf.Max(0f, CooldownAtEnter - stayed);
                Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()}: ベントに{stayed:0.0}秒いたので、キルクールを{CooldownAtEnter:0.0}→{remaining:0.0}秒にする", "VentWalker");
                CooldownEstimate = remaining;
                Player.SetKillCooldown(remaining);
            }
        }
        WasInVent = inVent;

        // ベントの外では、本人の画面と同じようにクールが減る
        if (!inVent && CooldownEstimate > 0f) CooldownEstimate -= Time.fixedDeltaTime;
    }
    #endregion

    /// <summary>矢印でのベント移動はできない(矢印を出さない)</summary>
    public override bool CanVentMoving(PlayerPhysics physics, int ventId) => false;


    public override bool OnEnterVent(PlayerPhysics physics, int ventId)
    {
        MoveTimer = 0f;
        EnterTime = Time.time;
        loggedStop = false;
        if (AmongUsClient.Instance.AmHost) SetDisplayVent(ventId, false);
        return true;
    }

    /// <summary>最後にベントに入った時刻 [ホストのみ]</summary>
    float EnterTime;
    /// <summary>Mod なしの本人の画面から、最後に「ベントに入った」が届いた時刻 [ホストのみ]</summary>
    float LastClientEnterTime = -1f;
    bool loggedStop;
    /// <summary>
    /// 入った直後は、矢印を消すためにホストが本人をいったん出して入れ直す(出た・入ったの知らせが来る)ので、ずれとみなさない時間(秒)
    /// </summary>
    const float EnterGraceTime = 0.6f;

    /// <summary>
    /// Mod なしの本人の画面とホストの記録のずれを見つけて直す [ホストのみ]。<br/>
    /// Mod なしの人の画面は、ベントに入った・出たをホストに知らせてくる(ベントの仕組みの更新)。
    /// ホストの記録と食い違っていたら、ホストの記録(=ほかの人の画面)に合わせる
    /// </summary>
    public override void OnVentilationSystemUpdate(PlayerControl user, VentilationSystem.Operation operation, int ventId)
    {
        if (!AmongUsClient.Instance.AmHost || user != Player || Player.AmOwner || Player.IsModClient()) return;
        if (!GameStates.IsInTask || GameStates.CalledMeeting || GameStates.IsMeeting || !Player.IsAlive()) return;
        var hostInVent = CoEnterVentPatch.VentPlayers.ContainsKey(Player.PlayerId);
        if (operation == VentilationSystem.Operation.Enter) LastClientEnterTime = Time.time;

        if (operation == VentilationSystem.Operation.Enter && !hostInVent)
        {
            // ホストでは外にいるのに、本人の画面ではベントの中にいる(出たあとに、移動の「ベントに入る」が届いたなど)。
            // 少し待ってもまだ食い違っていたら、本人だけベントから出して、そのベントの前に立たせる
            _ = new LateTask(() =>
            {
                if (Player == null || !Player.IsAlive() || CoEnterVentPatch.VentPlayers.ContainsKey(Player.PlayerId)) return;
                if (!GameStates.IsInTask || GameStates.CalledMeeting || GameStates.IsMeeting) return;
                var vent = ShipStatus.Instance?.AllVents.FirstOrDefault(v => v != null && v.Id == ventId);
                if (vent == null) return;
                Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()}: ホストでは外にいるのに本人の画面ではベント{ventId}の中にいるので、本人をベントから出す", "VentWalker");
                var writer = AmongUsClient.Instance.StartRpcImmediately(Player.MyPhysics.NetId, (byte)RpcCalls.BootFromVent, SendOption.Reliable, Player.GetClientId());
                writer.WritePacked(ventId);
                AmongUsClient.Instance.FinishRpcImmediately(writer);
                SnapTo(VentStandPosition(vent) + StandFixFor(vent.Id));
            }, 0.3f, "VentWalker FixInVent", true);
            return;
        }

        if (operation == VentilationSystem.Operation.Exit && hostInVent && Time.time - EnterTime > EnterGraceTime)
        {
            var exitReportTime = Time.time;
            // 本人の画面では出たのに、ホストではまだベントの中(ベントから出る知らせが届いていない)。
            // そのままだと移動の「ベントに入る」でまた中に戻してしまうので、ホストとほかの人の画面でもベントから出す
            _ = new LateTask(() =>
            {
                if (Player == null || !Player.IsAlive() || !CoEnterVentPatch.VentPlayers.ContainsKey(Player.PlayerId)) return;
                if (!GameStates.IsInTask || GameStates.CalledMeeting || GameStates.IsMeeting) return;
                // 「出た」のあとに「入った」も届いていれば、本人はまたベントの中にいる(入った直後の入れ直しが遅れて届いたなど)ので、何もしない
                if (LastClientEnterTime >= exitReportTime) return;
                Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()}: 本人の画面ではベント{ventId}から出たのにホストでは中にいるので、ほかの人の画面でも出す", "VentWalker");
                MoveTimer = 0f;
                // ホストの画面(出る処理でベントの記録も消える)
                Player.MyPhysics.BootFromVent(ventId);
                // 本人とホスト以外の画面
                foreach (var pc in PlayerCatch.AllPlayerControls)
                {
                    if (pc == null || pc == Player || pc.AmOwner) continue;
                    var writer = AmongUsClient.Instance.StartRpcImmediately(Player.MyPhysics.NetId, (byte)RpcCalls.BootFromVent, SendOption.Reliable, pc.GetClientId());
                    writer.WritePacked(ventId);
                    AmongUsClient.Instance.FinishRpcImmediately(writer);
                }
            }, 0.3f, "VentWalker FixOutVent", true);
        }
    }

    /// <summary>本人の画面に出す「次に移るベント」の基準にする、今いるベントの番号(ベントの外では -1)</summary>
    int displayVentId = -1;
    /// <summary>
    /// ベントの外で、すぐそばにあるベントの番号(なければ -1)。
    /// Mod なしの人はベントの中だと自分の名前が見えないので、入る前に「このベントに入ると次はどこへ移るか」を見せる
    /// </summary>
    int nearVentId = -1;
    /// <summary>
    /// 今いるベントを本人の画面の表示用に記録し、本人へ届ける [ホストのみ]。
    /// MOD を入れた本人には役職の RPC で、Mod なしの本人には名前の下の文字で届く
    /// </summary>
    void SetDisplayVent(int ventId, bool moved)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        displayVentId = ventId;
        if (Player.AmOwner)
        {
            if (moved) Modules.VentMoveHelper.SetLocalCurrentVent(Player, ventId, showArrows: false);
        }
        else SendDisplayState(moved);
        UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);
    }
    /// <summary>すぐそばのベントを記録し、本人へ届ける [ホストのみ]</summary>
    void SetNearVent(int ventId)
    {
        if (!AmongUsClient.Instance.AmHost || nearVentId == ventId) return;
        nearVentId = ventId;
        if (!Player.AmOwner) SendDisplayState(false);
        UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);
    }
    void SendDisplayState(bool moved)
    {
        if (!Player.IsModClient()) return;
        using var sender = CreateSender();
        sender.Writer.Write(displayVentId);
        sender.Writer.Write(moved);
        sender.Writer.Write(nearVentId);
    }
    /// <summary>すぐそば(ベントを使える距離)にあるベントの番号。なければ -1</summary>
    int FindNearVent()
    {
        var pos = Player.GetTruePosition();
        foreach (var vent in ShipStatus.Instance.AllVents)
        {
            if (vent != null && Vector2.Distance(pos, vent.transform.position) <= vent.UsableDistance) return vent.Id;
        }
        return -1;
    }

    /// <summary>
    /// ベントのすぐそばに立っているあいだ、本人の画面に「そのベントに入ったら次とその次に移るベント」を出す。<br/>
    /// Mod なしの人はベントの中だと自分の名前(ここに出す文字)が見えないので、ホスト・Mod ありの人も同じく、ベントの外でだけ出す
    /// </summary>
    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (isForMeeting || seer != Player || seen != Player || ShipStatus.Instance == null) return "";
        if (Player.inVent || nearVentId < 0) return "";
        var next = NextVent(nearVentId);
        if (next == null) return "";
        var afterNext = NextVent(next.Id);
        var text = Utils.ColorString(Palette.ImpostorRed, string.Format(GetString("VentWalkerNextVents"), VentName(next), afterNext == null ? "-" : VentName(afterNext)));
        return isForHud ? $"<size=130%>{text}</size>" : $"<size=100%>{text}</size>";
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask) return;

        FixHostInVent();
        CheckStandFix();
        UpdateCooldownInVent();

        // ベントから出たら、次のベントの表示を消す
        if (displayVentId >= 0 && !Player.inVent) SetDisplayVent(-1, false);
        // ベントの外では、すぐそばのベントを見る(入る前に次の移動先を見せる)
        SetNearVent(!Player.inVent && Player.IsAlive() && !GameStates.CalledMeeting && !GameStates.IsMeeting ? FindNearVent() : -1);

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
        // ベントから出る操作が始まったら(出る動きの途中でまだ inVent のままでも)動かさない。
        // 出ている途中に移すと、本人の画面へ送る「ベントに入る」で、出たはずの人がまたベントに入ってしまう
        var exiting = !CoEnterVentPatch.VentPlayers.ContainsKey(Player.PlayerId);
        if (GameStates.CalledMeeting || GameStates.IsMeeting || !Player.IsAlive() || !Player.inVent || exiting)
        {
            // 止まっている理由を1回だけログに出す(ベントの中にいるはずなのに動かないときの調査用)
            if (Player.inVent && exiting && !loggedStop && Time.time - EnterTime > 1f)
            {
                loggedStop = true;
                Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()}: ホストの画面ではベントの中だが、ベントに入った記録がないので動かさない", "VentWalker");
            }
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

    /// <summary>
    /// ベントごとの、立つ位置の直し(ゲームが歩いていく位置との差) [ホストのみ]。<br/>
    /// Mod なしの人の画面は「ベントに入る」を受け取ると決まった位置まで歩くので、移したあとに落ち着いた位置との差を覚えて、次からその位置へ移す。
    /// まだそのベントの差を知らなければ、最後に分かった差を使う
    /// </summary>
    static readonly Dictionary<int, Vector2> standFixes = new();
    static Vector2? lastStandFix;
    #region 立つ位置の直しの保存
    // 滑る量はベントの場所ごとに決まっていて機種には関係ないので、PC などで覚えた量をファイルに残し、次の試合以降にも使う。
    // Switch はベントの中で位置をホストへ送らない(歩いた量を覚えられない)ので、ほかの人で覚えた量を使う

    /// <summary>保存先(TOH_WAKABA_DATA/VentWalkerStandFix.txt)。1行に「マップの番号,ベントの番号,x,y」</summary>
    static string StandFixFile => System.IO.Path.Combine(Main.BaseDirectory, "VentWalkerStandFix.txt");
    static readonly System.Globalization.CultureInfo Invariant = System.Globalization.CultureInfo.InvariantCulture;

    static Dictionary<(int Map, int Vent), Vector2> ReadStandFixFile()
    {
        var all = new Dictionary<(int, int), Vector2>();
        try
        {
            if (!System.IO.File.Exists(StandFixFile)) return all;
            foreach (var line in System.IO.File.ReadAllLines(StandFixFile))
            {
                var parts = line.Split(',');
                if (parts.Length != 4) continue;
                if (int.TryParse(parts[0], out var map) && int.TryParse(parts[1], out var vent)
                    && float.TryParse(parts[2], System.Globalization.NumberStyles.Float, Invariant, out var x)
                    && float.TryParse(parts[3], System.Globalization.NumberStyles.Float, Invariant, out var y))
                    all[(map, vent)] = new Vector2(x, y);
            }
        }
        catch (System.Exception ex)
        {
            Logger.Warn($"立つ位置の直しを読めませんでした: {ex.Message}", "VentWalker");
        }
        return all;
    }

    /// <summary>今のマップの、保存してある立つ位置の直しを読み込む</summary>
    static void LoadStandFixes()
    {
        var map = (int)Main.NormalOptions.MapId;
        var count = 0;
        foreach (var ((m, vent), fix) in ReadStandFixFile())
        {
            if (m != map) continue;
            standFixes[vent] = fix;
            count++;
        }
        if (count > 0) Logger.Info($"保存してある立つ位置の直しを {count} か所読み込んだ(マップ {map})", "VentWalker");
    }

    /// <summary>覚えた立つ位置の直しをファイルに書く(同じマップ・ベントの値は置き換える)</summary>
    static void SaveStandFix(int ventId, Vector2 fix)
    {
        try
        {
            var all = ReadStandFixFile();
            all[((int)Main.NormalOptions.MapId, ventId)] = fix;
            var lines = all.OrderBy(kv => kv.Key.Map).ThenBy(kv => kv.Key.Vent)
                .Select(kv => string.Format(Invariant, "{0},{1},{2:F3},{3:F3}", kv.Key.Map, kv.Key.Vent, kv.Value.x, kv.Value.y));
            System.IO.File.WriteAllLines(StandFixFile, lines);
        }
        catch (System.Exception ex)
        {
            Logger.Warn($"立つ位置の直しを保存できませんでした: {ex.Message}", "VentWalker");
        }
    }
    #endregion

    /// <summary>調査用: 立つ位置を覚えなかったことをログに出したベント</summary>
    static readonly HashSet<int> loggedNoFix = new();
    static Vector2 StandFix(int ventId)
        => standFixes.TryGetValue(ventId, out var fix) ? fix : lastStandFix ?? Vector2.zero;
    /// <summary>
    /// この人を移すときに使う立つ位置の直し。歩くのは Mod なしの人の画面だけなので、ホスト本人と MOD を入れた人には使わない
    /// </summary>
    Vector2 StandFixFor(int ventId)
        => Player.AmOwner || Player.IsModClient() ? Vector2.zero : StandFix(ventId);
    /// <summary>移したあとに、落ち着いた位置を確かめるベント(-1: なし) [ホストのみ]</summary>
    int PendingFixVentId = -1;
    Vector2 PendingFixPosition;
    float PendingFixTime;
    /// <summary>移してから落ち着いた位置を確かめるまでの時間(秒)。次の移動より前にする</summary>
    float FixCheckDelay => Mathf.Min(1f, MoveInterval * 0.7f);

    /// <summary>
    /// ホストの画面の「ベントの中にいる」をそろえる [ホストのみ]。<br/>
    /// キルの直後にベントに入ると、ホストの画面ではキルの動きが「ベントに入る」動きを途中で止めてしまい、
    /// ベントの中にいるのに「中にいない」のままになる(移動が止まり、入り直すまで動かない)。
    /// ベントに入った記録があって、出た記録がないのに「中にいない」が続いていたら、中にいることにする
    /// </summary>
    void FixHostInVent()
    {
        if (Player.inVent || Player.walkingToVent || !Player.IsAlive()) return;
        if (!CoEnterVentPatch.VentPlayers.ContainsKey(Player.PlayerId)) return;
        if (GameStates.CalledMeeting || GameStates.IsMeeting || Time.time - EnterTime < 1f) return;
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()}: ベントに入ったのにホストの画面では中にいないままなので、中にいることにする", "VentWalker");
        Player.inVent = true;
        Player.Visible = false;
    }

    /// <summary>移したあとに本人が歩いた分を、立つ位置の直しとして覚える [ホストのみ]</summary>
    void CheckStandFix()
    {
        if (PendingFixVentId < 0 || Time.time - PendingFixTime < FixCheckDelay) return;
        var ventId = PendingFixVentId;
        PendingFixVentId = -1;
        if (!Player.inVent) return;
        var moved = (Vector2)Player.transform.position - PendingFixPosition;
        // 少しも歩いていない・遠すぎる(別の理由で動いた)ときは覚えない
        if (moved.magnitude < 0.02f || moved.magnitude > 1.5f)
        {
            // 調査用: 覚えなかったときも、ベントごとに1回だけ動いた量をログに出す(機種によって歩き方が違うか調べる)
            if (loggedNoFix.Add(ventId))
                Logger.Info($"ベント{ventId}: 本人の画面で ({moved.x:F2}, {moved.y:F2}) 動いた(覚えない)", "VentWalker");
            return;
        }
        var fix = StandFix(ventId) + moved;
        standFixes[ventId] = fix;
        lastStandFix = fix;
        SaveStandFix(ventId, fix);
        Logger.Info($"ベント{ventId}: 本人の画面で ({moved.x:F2}, {moved.y:F2}) 歩いたので、次からは立つ位置を ({fix.x:F2}, {fix.y:F2}) ずらす", "VentWalker");
    }

    static Vent[] route;

    static ShipStatus routeShip;
    /// <summary>
    /// 移動する順番。ベントの矢印のつながりに沿って並べる。<br/>
    /// つながっているベントのまとまりごとに、端(つながりの少ないベント、同じなら番号の小さいほう)からたどり、
    /// 分かれ道では番号の小さいほうを先にたどる。まとまりは、いちばん小さい番号の順に並べる。
    /// ホストもクライアントも同じマップから同じ順番を作る
    /// </summary>
    static Vent[] Route()
    {
        if (route != null && routeShip == ShipStatus.Instance) return route;
        var all = ShipStatus.Instance.AllVents.Where(vent => vent != null).OrderBy(vent => vent.Id).ToList();
        // つながりは片方向のこともあるので、両方向にしておく
        var links = all.ToDictionary(vent => vent.Id, _ => new HashSet<int>());
        foreach (var vent in all)
        {
            foreach (var other in new[] { vent.Left, vent.Right, vent.Center })
            {
                if (other == null || other.Id == vent.Id || !links.ContainsKey(other.Id)) continue;
                links[vent.Id].Add(other.Id);
                links[other.Id].Add(vent.Id);
            }
        }
        var byId = all.ToDictionary(vent => vent.Id);
        var visited = new HashSet<int>();
        var list = new List<Vent>();
        foreach (var vent in all)
        {
            if (visited.Contains(vent.Id)) continue;
            // まとまりを集める
            var group = new List<int>();
            var queue = new Queue<int>();
            var seen = new HashSet<int> { vent.Id };
            queue.Enqueue(vent.Id);
            while (queue.Count > 0)
            {
                var id = queue.Dequeue();
                group.Add(id);
                foreach (var next in links[id]) if (seen.Add(next)) queue.Enqueue(next);
            }
            // 端からたどる
            var start = group.OrderBy(id => links[id].Count).ThenBy(id => id).First();
            var stack = new Stack<int>();
            stack.Push(start);
            while (stack.Count > 0)
            {
                var id = stack.Pop();
                if (!visited.Add(id)) continue;
                list.Add(byId[id]);
                foreach (var next in links[id].OrderByDescending(n => n)) if (!visited.Contains(next)) stack.Push(next);
            }
        }
        route = list.ToArray();
        routeShip = ShipStatus.Instance;
        standFixes.Clear();
        lastStandFix = null;
        loggedNoFix.Clear();
        LoadStandFixes();
        return route;
    }

    /// <summary>移動する順番で次のベント(最後の次は最初)</summary>
    static Vent NextVent(int nowId)
    {
        var vents = Route();
        if (vents.Length <= 1) return null;
        var index = System.Array.FindIndex(vents, vent => vent.Id == nowId);
        return vents[(index + 1) % vents.Length];
    }

    /// <summary>
    /// ベントに立つ位置。ゲームがベントに入るときに歩いていく位置(ベントの位置 + ベントごとのずらし - 当たり判定のずれ)と同じにする。
    /// ずれていると、Mod なしの人の画面で、移動のたびにその位置まで歩こうとして、壁に引っかかると画面が勝手に動き続ける
    /// </summary>
    Vector2 VentStandPosition(Vent vent)
        => (Vector2)vent.transform.position + (Vector2)vent.Offset - Player.Collider.offset;

    /// <summary>
    /// ベントの中にいるまま、位置だけ次のベントへ移す(モグラと同じやり方)。
    /// Mod なしの人には、本人の画面の「今いるベント」も移動先に変える
    /// </summary>
    void MoveTo(int fromId, Vent to)
    {
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()}: ベント{fromId} → ベント{to.Id} へ移動", "VentWalker");
        VentilationSystemUpdateSystemPatch.NowVentId[Player.PlayerId] = (byte)to.Id;

        var position = VentStandPosition(to) + StandFixFor(to.Id);
        // Mod なしの人の画面では「今いるベント」が移動前のままなので、離れたベントにいるとみなされてすぐ外に出されてしまう。
        // 本人の画面にだけ「移動先のベントに入る」を送り、今いるベントを移動先にする(ほかの人には送らないので、姿は見えない)
        // 先に位置を移してから送る。逆だと、本人の画面がベントに入る動きで今の場所から移動先まで歩こうとして、
        // 壁に当たって動けなくなる(画面だけが勝手に動く)
        SnapTo(position);
        if (!Player.AmOwner && !Player.IsModClient())
        {
            var sender = CustomRpcSender.Create("VentWalker Move", SendOption.Reliable);
            sender.AutoStartRpc(Player.MyPhysics.NetId, RpcCalls.EnterVent, Player.GetClientId())
                .Write(w => w.WritePacked(to.Id)).EndRpc();
            sender.EndMessage();
            sender.SendMessage();
            // 本人の画面が歩いて落ち着いた位置を、あとで確かめる
            PendingFixVentId = to.Id;
            PendingFixPosition = position;
            PendingFixTime = Time.time;
        }
        LastMovePosition = position;
        LastMoveTime = Time.time;
        // ホスト本人と MOD を入れた本人の画面でも「今いるベント」を移動先にし、次のベントの表示も進める
        SetDisplayVent(to.Id, true);
    }
    public override void ReceiveRPC(MessageReader reader)
    {
        displayVentId = reader.ReadInt32();
        var moved = reader.ReadBoolean();
        nearVentId = reader.ReadInt32();
        if (moved && displayVentId >= 0) Modules.VentMoveHelper.SetLocalCurrentVent(Player, displayVentId, showArrows: false);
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
        displayVentId = -1;
        nearVentId = -1;
        WasInVent = false;
    }

    /// <summary>
    /// 会議のはじめに、ベントウォーカーが移動するベントの順番を全員へ知らせる [ホストのみ]。
    /// 配役設定されていれば、実際に配られたか・生きているかにかかわらず送る
    /// </summary>
    public static void SendMoveOrder()
    {
        if (!AmongUsClient.Instance.AmHost || !CustomRoles.VentWalker.IsEnable() || ShipStatus.Instance == null) return;
        var vents = Route();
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
