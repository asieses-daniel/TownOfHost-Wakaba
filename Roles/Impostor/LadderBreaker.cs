using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using AmongUs.GameOptions;
using Hazel;
using UnityEngine;

using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Impostor;

/// <summary>
/// TOHW オリジナル: はしご外し
/// ファントムボタン(ワンクリック)で、自分のいちばん近くにあるはしご(ファングルではジップラインも)を外す。
/// 決めた秒数のあいだにそのはしごを使った人は、誰でも(本人も)使い終わったところで転落死する。
/// 外した時点でそのはしごを使っている途中の人も、使い終わったところで転落死する。
/// はしごを使ったか・使い終わったかはホストが分かるので、ホスト・Mod あり・Mod なしで同じ動きになる。
/// はしごがないマップ(エアシップ・ファングル以外)では、普通のインポスターになる。
/// </summary>
public sealed class LadderBreaker : RoleBase, IImpostor, IUsePhantomButton
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(LadderBreaker),
            player => new LadderBreaker(player),
            CustomRoles.LadderBreaker,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            40800,
            SetupOptionItem,
            "lb",
            "#ff1919",
            OptionSort: (8, 8)
        );
    public LadderBreaker(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        KillCooldown = OptionKillCooldown.GetFloat();
        AbilityCooldown = OptionAbilityCooldown.GetFloat();
        Duration = OptionDuration.GetFloat();
        RemainingUses = OptionUseLimit.GetInt();
        ResetState();
        Climbing.Clear();
        Riding.Clear();
        PendingFalls.Clear();
        CustomRoleManager.LowerOthers.Add(GetLowerTextOthers);
    }

    static OptionItem OptionKillCooldown;
    static OptionItem OptionAbilityCooldown;
    static OptionItem OptionDuration;
    static OptionItem OptionUseLimit;
    enum OptionName
    {
        LadderBreakerUseLimit,
        LadderBreakerCooldown,
        LadderBreakerDuration,
    }
    static float KillCooldown;
    static float AbilityCooldown;
    static float Duration;

    static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, OptionBaseCoolTime, 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionAbilityCooldown = FloatOptionItem.Create(RoleInfo, 11, OptionName.LadderBreakerCooldown, OptionBaseCoolTime, 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionDuration = FloatOptionItem.Create(RoleInfo, 12, OptionName.LadderBreakerDuration, new(5f, 60f, 1f), 15f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionUseLimit = IntegerOptionItem.Create(RoleInfo, 13, OptionName.LadderBreakerUseLimit, new(1, 15, 1), 3, false)
            .SetValueFormat(OptionFormat.Times);
    }

    /// <summary>残り回数</summary>
    int RemainingUses;

    /// <summary>はしごがあるマップ(エアシップ・ファングル)か</summary>
    static bool MapHasLadders => (MapNames)Main.NormalOptions.MapId is MapNames.Airship or MapNames.Fungle;
    static bool IsFungle => (MapNames)Main.NormalOptions.MapId is MapNames.Fungle;

    /// <summary>外している時間の終わり(Time.time)</summary>
    static float BlockUntil;
    /// <summary>外しているはしごの Id(上と下の2つ) [ホストのみ]</summary>
    static readonly HashSet<byte> RemovedLadders = new();
    /// <summary>外しているはしごの下の端(転落した人を移す場所) [ホストのみ]</summary>
    static Vector2 RemovedBottom;
    /// <summary>外しているジップライン [ホストのみ]</summary>
    static ZiplineBehaviour RemovedZipline;
    /// <summary>外しているのがジップラインか(表示用。Mod を入れた人にも送る)</summary>
    static bool RemovedIsZipline;
    /// <summary>いま、はしご(かジップライン)を外しているか</summary>
    public static bool IsActive => BlockUntil > Time.time && GameStates.IsInTask && !GameStates.CalledMeeting;
    static float Remaining => Mathf.Max(0f, BlockUntil - Time.time);
    static float notifyTimer;

    /// <summary>はしごを使っている途中の人: 使ったはしごの Id、転落するか [ホストのみ]</summary>
    /// <summary>はしごを使っている途中の人 [ホストのみ] (doomed: 外されたはしごなので、真ん中に来たら落ちる)</summary>
    static readonly Dictionary<byte, (Ladder source, float since, bool doomed)> Climbing = new();
    /// <summary>
    /// 落ちることが決まった人 [ホストのみ]<br/>
    /// 全員の画面ではしごの動きが終わるのを待ってから、下の端へ移し、そのあとで死なせる。
    /// はしごの動きの途中で移したり死なせたりすると、ほかの人の画面で死体がはしごの途中にできたり、幽霊が揺れたりするため。
    /// </summary>
    static readonly Dictionary<byte, (Vector2 bottom, float since, float offLadderAt, float snappedAt)> PendingFalls = new();
    /// <summary>
    /// ジップラインに乗っている人: 乗ったジップライン、降りる時刻、転落するか、鉱山の上に来るころの時刻、落ちる演出を出したか [ホストのみ]
    /// </summary>
    static readonly Dictionary<byte, (ZiplineBehaviour zipline, float endAt, bool fall, float midAt, bool shown)> Riding = new();
    /// <summary>ジップラインから落ちた人を移す場所(ファングルの鉱山)</summary>
    static readonly Vector2 MinePosition = new(12.5f, 9.6f);

    static void ResetState()
    {
        BlockUntil = 0f;
        RemovedLadders.Clear();
        RemovedZipline = null;
        RemovedIsZipline = false;
        notifyTimer = 0f;
    }

    float IKiller.CalculateKillCooldown() => KillCooldown;
    public override void ApplyGameOptions(IGameOptions opt) => AURoleOptions.PhantomCooldown = AbilityCooldown;
    bool IUsePhantomButton.IsPhantomRole => MapHasLadders && RemainingUses > 0;
    bool IUsePhantomButton.IsresetAfterKill => false;
    public override bool CanUseAbilityButton() => MapHasLadders && RemainingUses > 0;
    public override string GetProgressText(bool comms = false, bool GameLog = false)
        => MapHasLadders ? Utils.ColorString(RemainingUses > 0 ? RoleInfo.RoleColor : Color.gray, $"({RemainingUses})") : "";

    void IUsePhantomButton.OnClick(ref bool AdjustKillCooldown, ref bool? ResetCooldown)
    {
        AdjustKillCooldown = true;
        ResetCooldown = false;
        if (!MapHasLadders || RemainingUses <= 0 || GameStates.CalledMeeting || IsActive) return;

        // 自分の視界に入っているはしご(ファングルではジップラインも)のうち、いちばん近いものを探す
        Vector2 myPos = Player.GetTruePosition();
        var vision = ShipStatus.Instance != null ? ShipStatus.Instance.CalculateLightRadius(Player.Data) : 1f;
        bool Blocked(Vector2 point) => PhysicsHelpers.AnythingBetween(myPos, point, Constants.ShadowMask, false);
        bool Visible(Vector2 point)
        {
            var d = Vector2.Distance(myPos, point);
            if (d > vision) return false;
            // はしごの絵や端は壁ぎわにあり、点そのものが壁の影に入っていることがあるので、
            // すぐそばにいるとき・少しこちらに寄せた点が見えるときも、見えているとみなす
            if (d <= 1.5f || !Blocked(point)) return true;
            return !Blocked(point + (myPos - point).normalized * Mathf.Min(0.8f, d * 0.5f));
        }

        Ladder nearestLadder = null;
        var ladderDistance = float.MaxValue;
        foreach (var ladder in Object.FindObjectsOfType<Ladder>())
        {
            if (ladder == null) continue;
            foreach (var point in LadderPoints(ladder))
            {
                if (!Visible(point)) continue;
                var d = Vector2.Distance(myPos, point);
                if (d < ladderDistance)
                {
                    ladderDistance = d;
                    nearestLadder = ladder;
                }
            }
        }
        ZiplineBehaviour nearestZipline = null;
        var ziplineDistance = float.MaxValue;
        if (IsFungle)
        {
            foreach (var zipline in Object.FindObjectsOfType<ZiplineBehaviour>())
            {
                if (zipline == null) continue;
                foreach (var point in ZiplinePoints(zipline))
                {
                    if (!Visible(point)) continue;
                    var d = Vector2.Distance(myPos, point);
                    if (d < ziplineDistance)
                    {
                        ziplineDistance = d;
                        nearestZipline = zipline;
                    }
                }
            }
        }

        var useZipline = nearestZipline != null && ziplineDistance < ladderDistance;
        if (!useZipline && nearestLadder == null)
        {
            Logger.Info($"視界にはしごがない(視界 {vision:0.0})", "LadderBreaker");
            return;
        }

        RemainingUses--;
        ResetState();
        BlockUntil = Time.time + Duration;
        if (useZipline)
        {
            RemovedZipline = nearestZipline;
            RemovedIsZipline = true;
            // いま乗っている人も転落する
            foreach (var (id, ride) in Riding.ToArray())
                if (ride.zipline == nearestZipline) Riding[id] = (ride.zipline, ride.endAt, true, ride.midAt, ride.shown);
        }
        else
        {
            RemovedLadders.Add(nearestLadder.Id);
            RemovedBottom = BottomOf(nearestLadder);
            if (nearestLadder.Destination != null) RemovedLadders.Add(nearestLadder.Destination.Id);
            // いま使っている途中の人も、真ん中(外れたところ)に来たら落ちる。もう真ん中を過ぎていたら、その場で落ちる
            foreach (var (id, climb) in Climbing.ToArray())
                if (IsRemovedLadder(climb.source)) Climbing[id] = (climb.source, climb.since, true);
        }
        ResetCooldown = true;
        Logger.Info($"{Player.Data.GetLogPlayerName()} が {(useZipline ? "ジップライン" : $"はしご {string.Join(",", RemovedLadders)}")} を {Duration} 秒のあいだ外した", "LadderBreaker");
        UtilsGameLog.AddGameLog("LadderBreaker", string.Format(GetString(useZipline ? "LadderBreakerZipline.log" : "LadderBreaker.log"), UtilsName.GetPlayerColor(Player, true)));
        SendRPC();
        UtilsNotifyRoles.NotifyRoles();
    }

    static bool IsRemovedLadder(Ladder ladder) =>
        IsActive && !RemovedIsZipline && ladder != null
        && (RemovedLadders.Contains(ladder.Id) || (ladder.Destination != null && RemovedLadders.Contains(ladder.Destination.Id)));

    /// <summary>はしごの下の端と上の端の位置</summary>
    static (Vector2 bottom, Vector2 top) LadderEnds(Ladder ladder)
    {
        Vector2 a = ladder.transform.position;
        if (ladder.Destination == null) return (a, a);
        Vector2 b = ladder.Destination.transform.position;
        return a.y <= b.y ? (a, b) : (b, a);
    }

    /// <summary>はしごの下の端の位置(上と下の2つのうち、低いほう)</summary>
    static Vector2 BottomOf(Ladder ladder)
    {
        Vector2 a = ladder.transform.position;
        if (ladder.Destination == null) return a;
        Vector2 b = ladder.Destination.transform.position;
        return a.y <= b.y ? a : b;
    }

    /// <summary>はしごの見える場所(両端と、そのあいだ、はしごの絵の上・真ん中・下)</summary>
    static IEnumerable<Vector2> LadderPoints(Ladder ladder)
    {
        Vector2 a = ladder.transform.position;
        yield return a;
        if (ladder.Destination != null)
        {
            Vector2 b = ladder.Destination.transform.position;
            yield return b;
            for (var i = 1; i < 6; i++) yield return Vector2.Lerp(a, b, i / 6f);
        }
        if (ladder.Image != null)
        {
            var b = ladder.Image.bounds;
            yield return b.center;
            yield return new Vector2(b.center.x, b.min.y);
            yield return new Vector2(b.center.x, b.max.y);
        }
    }

    static IEnumerable<Vector2> ZiplinePoints(ZiplineBehaviour zipline)
    {
        if (zipline.handleTop != null) yield return zipline.handleTop.position;
        if (zipline.handleBottom != null) yield return zipline.handleBottom.position;
        if (zipline.handleTop != null && zipline.handleBottom != null)
            for (var i = 1; i < 6; i++) yield return Vector2.Lerp(zipline.handleTop.position, zipline.handleBottom.position, i / 6f);
        if (zipline.landingPositionTop != null) yield return zipline.landingPositionTop.position;
        if (zipline.landingPositionBottom != null) yield return zipline.landingPositionBottom.position;
    }

    void SendRPC()
    {
        using var sender = CreateSender();
        sender.Writer.Write((byte)0);
        sender.Writer.Write(Remaining);
        sender.Writer.Write(RemainingUses);
        sender.Writer.Write(RemovedIsZipline);
    }
    public override void ReceiveRPC(MessageReader reader)
    {
        var kind = reader.ReadByte();
        if (kind is 1 or 2)
        {
            // 転落の演出(1: はしご、2: ジップライン)
            var victimId = reader.ReadByte();
            var ladderId = reader.ReadByte();
            var start = NetHelpers.ReadVector2(reader);
            var bottom = NetHelpers.ReadVector2(reader);
            PlayFallEffect(victimId, ladderId, start, bottom, kind == 2);
            return;
        }
        var remaining = reader.ReadSingle();
        BlockUntil = remaining > 0f ? Time.time + remaining : 0f;
        RemainingUses = reader.ReadInt32();
        RemovedIsZipline = reader.ReadBoolean();
    }

    /// <summary>はしごを使い始めたとき(LadderPatch から) [ホストのみ]</summary>
    public static void OnClimbLadder(PlayerPhysics physics, Ladder source)
    {
        if (!AmongUsClient.Instance.AmHost || source == null) return;
        var pc = physics.myPlayer;
        if (pc == null || !pc.IsAlive()) return;
        // 外されたはしごなら、真ん中(外れたところ)に来たときに落ちる。外されていなくても、途中で外されたときのために覚えておく
        Climbing[pc.PlayerId] = (source, Time.time, IsRemovedLadder(source));
        if (Climbing[pc.PlayerId].doomed) Logger.Info($"{pc.Data.GetLogPlayerName()} が外されたはしごを使った", "LadderBreaker");
    }

    /// <summary>ジップラインに乗ったとき(ジップラインを使ってよいと決めたとき) [ホストのみ]</summary>
    public static void OnUseZipline(PlayerControl pc, ZiplineBehaviour zipline, bool fromTop)
    {
        if (!AmongUsClient.Instance.AmHost || pc == null || zipline == null || !pc.IsAlive()) return;
        // 乗ってから降りるまでの時間(歩いて取っ手まで行く分などを少し足す)
        var travel = (fromTop ? zipline.downTravelTime : zipline.upTravelTime) + 1.5f;
        var fall = IsActive && RemovedZipline == zipline;
        // 鉱山の上に来るころの時刻(位置が届かないときに使う)。上から乗ると綱の上の端から進む
        var tMine = ZiplineParam(zipline, MinePosition);
        var aboveMineAt = Time.time + 1f + (travel - 1.5f) * (fromTop ? tMine : 1f - tMine);
        Riding[pc.PlayerId] = (zipline, Time.time + travel, fall, aboveMineAt, false);
        if (fall) Logger.Info($"{pc.Data.GetLogPlayerName()} が外されたジップラインに乗ったので、降りるときに転落する", "LadderBreaker");
    }

    /// <summary>毎フレーム、全員ごとに呼ばれる [ホストのみ]</summary>
    public static void FixedUpdatePlayer(PlayerControl player)
    {
        if (player.AmOwner) TickNotify();

        if (PendingFalls.TryGetValue(player.PlayerId, out var pending))
        {
            var now = Time.time;
            if (!player.IsAlive())
            {
                PendingFalls.Remove(player.PlayerId);
            }
            else if (GameStates.CalledMeeting || now - pending.since > 10f)
            {
                // 会議が始まるなど、待っていられないときは、その場で死なせる
                PendingFalls.Remove(player.PlayerId);
                Fall(player);
            }
            else if (pending.offLadderAt < 0f)
            {
                if (!player.onLadder) PendingFalls[player.PlayerId] = (pending.bottom, pending.since, now, -1f);
            }
            else if (pending.snappedAt < 0f)
            {
                // ほかの人の画面のはしごの動きも終わるよう、少し待ってから下の端へ移す
                if (now - pending.offLadderAt >= 0.6f)
                {
                    SnapToBottom(player, pending.bottom);
                    PendingFalls[player.PlayerId] = (pending.bottom, pending.since, pending.offLadderAt, now);
                }
            }
            else if (now - pending.snappedAt >= 0.25f)
            {
                // 移した位置が全員に届いてから死なせる(死体が下の端にできる)
                PendingFalls.Remove(player.PlayerId);
                Fall(player);
            }
        }

        if (Climbing.TryGetValue(player.PlayerId, out var climb))
        {
            var elapsed = Time.time - climb.since;
            if (!player.IsAlive() || GameStates.CalledMeeting || climb.source == null)
            {
                Climbing.Remove(player.PlayerId);
            }
            else if (climb.doomed)
            {
                // 外れた真ん中に来たら落ちる。位置が届かずに使い終わってしまったときも、そこで落ちる
                var (bottom, top) = LadderEnds(climb.source);
                var length = top.y - bottom.y;
                var y = player.transform.position.y;
                var up = !climb.source.IsTop;
                var reachedGap = up ? y >= bottom.y + length / 3f : y <= bottom.y + length * 2f / 3f;
                if (reachedGap || (elapsed > 0.5f && !player.onLadder) || elapsed > 8f)
                {
                    Climbing.Remove(player.PlayerId);
                    FallFromLadder(player, bottom, climb.source.Id);
                }
            }
            else if (elapsed > 8f || (elapsed > 0.5f && !player.onLadder))
            {
                // はしごを使い終わった人は忘れる
                Climbing.Remove(player.PlayerId);
            }
        }
        if (Riding.TryGetValue(player.PlayerId, out var ride))
        {
            if (!player.IsAlive() || GameStates.CalledMeeting)
                Riding.Remove(player.PlayerId);
            else
            {
                // 外されたジップラインで鉱山の上に来たら、落ちる演出を出す(位置が届かないときは、鉱山の上に来るころの時刻で)
                if (ride.fall && !ride.shown && (Time.time >= ride.midAt || Time.time >= ride.endAt || IsAboveMine(player, ride.zipline)))
                {
                    ride.shown = true;
                    Riding[player.PlayerId] = ride;
                    Logger.Info($"{player.Data.GetLogPlayerName()} が外されたジップラインで鉱山の上に来たので、鉱山へ転落する", "LadderBreaker");
                    Vector2 start = player.transform.position;
                    SendFallEffect(player.PlayerId, byte.MaxValue, start, MinePosition, true);
                    PlayFallEffect(player.PlayerId, byte.MaxValue, start, MinePosition, true);
                }
                if (Time.time >= ride.endAt)
                {
                    Riding.Remove(player.PlayerId);
                    // 降りたところで、全員の画面で鉱山へ移してから死なせる
                    if (ride.fall && player.IsAlive() && !PendingFalls.ContainsKey(player.PlayerId))
                        PendingFalls[player.PlayerId] = (MinePosition, Time.time, Time.time, -1f);
                }
            }
        }
    }

    /// <summary>綱の上の端(0)から下の端(1)のうち、点の真上(真下)にあたるところ</summary>
    static float ZiplineParam(ZiplineBehaviour zipline, Vector2 point)
    {
        if (zipline == null || zipline.handleTop == null || zipline.handleBottom == null) return 0.5f;
        Vector2 a = zipline.handleTop.position;
        Vector2 b = zipline.handleBottom.position;
        // 横の位置で決める(綱から鉱山へは、まっすぐ下に落ちるため)
        if (Mathf.Abs(b.x - a.x) > 0.5f) return Mathf.Clamp(Mathf.InverseLerp(a.x, b.x, point.x), 0.1f, 0.9f);
        var ab = b - a;
        if (ab.sqrMagnitude < 0.01f) return 0.5f;
        return Mathf.Clamp(Vector2.Dot(point - a, ab) / ab.sqrMagnitude, 0.1f, 0.9f);
    }

    /// <summary>鉱山の上あたりにいるか</summary>
    static bool IsAboveMine(PlayerControl player, ZiplineBehaviour zipline)
    {
        if (zipline == null || zipline.handleTop == null || zipline.handleBottom == null) return false;
        var length = Vector2.Distance(zipline.handleTop.position, zipline.handleBottom.position);
        if (length < 0.1f) return false;
        var t = ZiplineParam(zipline, player.transform.position);
        // 綱の長さで 1.0 くらいの幅
        return Mathf.Abs(t - ZiplineParam(zipline, MinePosition)) * length <= 1.0f;
    }

    /// <summary>
    /// はしごから落として死なせる: 全員の画面で下の端へ移してから、すぐに死なせる [ホストのみ]<br/>
    /// 移す指示と死なせる指示を続けて送るので、死体は下の端にできる。
    /// </summary>
    static void FallFromLadder(PlayerControl player, Vector2 bottom, byte ladderId)
    {
        if (!player.IsAlive() || PendingFalls.ContainsKey(player.PlayerId)) return;
        Logger.Info($"{player.Data.GetLogPlayerName()} が外されたはしごの真ん中に来たので、転落する", "LadderBreaker");
        // クライアントMOD表示: その場からはしごの下まで落ちていく様子を出す
        Vector2 start = player.transform.position;
        SendFallEffect(player.PlayerId, ladderId, start, bottom, false);
        PlayFallEffect(player.PlayerId, ladderId, start, bottom, false);
        // 実際に下へ移して死なせるのは、はしごの動きが終わってから
        PendingFalls[player.PlayerId] = (bottom, Time.time, player.onLadder ? -1f : Time.time, -1f);
    }

    /// <summary>全員の画面で、はしごの下の端へ移す [ホストのみ]</summary>
    static void SnapToBottom(PlayerControl player, Vector2 bottom)
    {
        var netTransform = player.NetTransform;
        if (player.AmOwner)
        {
            netTransform.RpcSnapTo(bottom);
            return;
        }
        // 本人の画面は、自分が送った番号より古い移動の指示を無視するので、少し先の番号で送る
        var sid = (ushort)(netTransform.lastSequenceId + 16);
        netTransform.SnapTo(bottom, sid);
        var writer = AmongUsClient.Instance.StartRpcImmediately(netTransform.NetId, (byte)RpcCalls.SnapTo, SendOption.Reliable);
        NetHelpers.WriteVector2(bottom, writer);
        writer.Write(sid);
        AmongUsClient.Instance.FinishRpcImmediately(writer);
    }

    /// <summary>転落死させる [ホストのみ]</summary>
    static void Fall(PlayerControl player)
    {
        if (!player.IsAlive()) return;
        Logger.Info($"{player.Data.GetLogPlayerName()} が外されたはしごから転落した", "LadderBreaker");
        player.RpcMurderPlayer(player);
        var state = PlayerState.GetByPlayerId(player.PlayerId);
        state.DeathReason = CustomDeathReason.Fall;
        state.SetDead();
    }

    /// <summary>外しているあいだ、残り秒数の表示を1秒ごとに更新する [ホストのみ]</summary>
    static void TickNotify()
    {
        if (BlockUntil <= 0f) return;
        if (!IsActive)
        {
            // 時間切れ: はしごを戻す(使っている途中の人は、そのまま転落する)
            ResetState();
            foreach (var pc in PlayerCatch.AllPlayerControls)
                if (pc.GetRoleClass() is LadderBreaker breaker) breaker.SendRPC();
            UtilsNotifyRoles.NotifyRoles();
            return;
        }
        notifyTimer += Time.fixedDeltaTime;
        if (notifyTimer < 1f) return;
        notifyTimer = 0f;
        UtilsNotifyRoles.NotifyRoles();
    }

    /// <summary>転落の演出を出すよう、全員に送る(クライアントMOD表示の Mod ありの人が出す) [ホストのみ]</summary>
    static void SendFallEffect(byte victimId, byte ladderId, Vector2 start, Vector2 bottom, bool zipline)
    {
        foreach (var pc in PlayerCatch.AllPlayerControls)
        {
            if (pc.GetRoleClass() is not LadderBreaker breaker) continue;
            using var sender = breaker.CreateSender();
            sender.Writer.Write((byte)(zipline ? 2 : 1));
            sender.Writer.Write(victimId);
            sender.Writer.Write(ladderId);
            NetHelpers.WriteVector2(start, sender.Writer);
            NetHelpers.WriteVector2(bottom, sender.Writer);
            return;
        }
    }

    #region 転落の演出(クライアントMOD表示の、落ちた本人の画面だけ)
    static readonly List<(SpriteRenderer ladder, GameObject mask)> Masks = new();
    /// <summary>この時刻までは、自分が死んだときのキルのアニメーションを出さない(落ち切ったところで出すため)</summary>
    static float HoldKillAnimationUntil;
    static bool showingOwnKillAnimation;

    /// <summary>KillOverlay のパッチから呼ぶ: このキルのアニメーションを止めるか</summary>
    public static bool ShouldHoldKillAnimation(NetworkedPlayerInfo victim)
    {
        if (showingOwnKillAnimation || Time.time > HoldKillAnimationUntil) return false;
        var local = PlayerControl.LocalPlayer;
        if (local == null || victim == null || victim.PlayerId != local.PlayerId) return false;
        HoldKillAnimationUntil = 0f;
        return true;
    }
    static Sprite whiteSprite;

    /// <summary>
    /// はしごの真ん中(ジップラインなら鉱山の上あたり)を消して、そこにいたキャラがその場から下(ジップラインなら鉱山)まで落ちていく様子を出す(クライアントMOD表示の人の画面)
    /// </summary>
    static void PlayFallEffect(byte victimId, byte ladderId, Vector2 start, Vector2 bottom, bool isZipline)
    {
        try
        {
            var local = PlayerControl.LocalPlayer;
            if (local == null || !Options.UseClientModUI(local)) return;
            var victim = PlayerCatch.GetPlayerById(victimId);
            if (victim == null) return;
            if (isZipline)
            {
                HideZiplineMiddle(start);
            }
            else
            {
                var ladder = Object.FindObjectsOfType<Ladder>().FirstOrDefault(l => l != null && l.Id == ladderId);
                if (ladder != null && ladder.Image != null) HideLadderMiddle(ladder.Image);
            }
            if (victim.AmOwner && isZipline)
            {
                // ジップラインでは、本物のキャラは降りるところまで動き続ける(隠しておき、画面は落ちていくキャラを追う)
                HoldKillAnimationUntil = Time.time + 15f;
            }
            else if (victim.AmOwner)
            {
                // 落ちた本人は、死んだ瞬間のキルのアニメーションを出さず、下に着いたところで出す
                HoldKillAnimationUntil = Time.time + 12f;
                // 自分の画面のはしごの動きを止めて、はしごの下へ置く(そのままだと、死んだあとも上まで登っていく)
                victim.MyPhysics.ResetMoveState(true);
                victim.onLadder = false;
                victim.NetTransform.SnapTo(bottom);
            }
            HudManager.Instance?.StartCoroutine(CoFall(victim, start, bottom).WrapToIl2Cpp());
        }
        catch (System.Exception ex)
        {
            Logger.Error(ex.ToString(), "LadderBreaker");
        }
    }

    /// <summary>はしごの絵の真ん中 3 分の 1 を見えなくする(その絵だけに効くマスクをかぶせる)</summary>
    static void HideLadderMiddle(SpriteRenderer renderer)
    {
        if (!whiteSprite) whiteSprite = UtilsSprite.CreateWhiteSprite(4, 4, 4f); // 1×1 の四角
        var bounds = renderer.bounds;
        var maskObj = new GameObject("LadderBreakerMask");
        maskObj.transform.position = new Vector3(bounds.center.x, bounds.center.y, renderer.transform.position.z);
        maskObj.transform.localScale = new Vector3(bounds.size.x * 2f, bounds.size.y / 3f, 1f);
        var mask = maskObj.AddComponent<SpriteMask>();
        mask.sprite = whiteSprite;
        mask.isCustomRangeActive = true;
        mask.frontSortingLayerID = renderer.sortingLayerID;
        mask.frontSortingOrder = renderer.sortingOrder;
        mask.backSortingLayerID = renderer.sortingLayerID;
        mask.backSortingOrder = renderer.sortingOrder - 1;
        // このゲームのはしごの絵では、VisibleOutsideMask だと真ん中だけが残った(内と外が逆に効く)ので、こちらを使う
        renderer.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
        Masks.Add((renderer, maskObj));
        // しばらくしたら元に戻す
        _ = new LateTask(ClearMasks, 10f, "LadderBreakerMask", true);
    }

    /// <summary>
    /// ジップラインの綱のうち、鉱山の上あたりを見えなくする<br/>
    /// 綱の絵が何でできているかが分からないので、ジップラインの中と、名前に zip / rope / line / cable / wire を含む絵を探す。
    /// 見つけたものはログに出す(合っていなければ、ログを見て直す)
    /// </summary>
    static void HideZiplineMiddle(Vector2 near)
    {
        var zipline = Object.FindObjectsOfType<ZiplineBehaviour>()
            .Where(z => z != null && z.handleTop != null && z.handleBottom != null)
            .OrderBy(z => DistanceToSegment(near, z.handleTop.position, z.handleBottom.position))
            .FirstOrDefault();
        if (zipline == null) return;
        Vector2 a = zipline.handleTop.position;
        Vector2 b = zipline.handleBottom.position;
        var tMine = ZiplineParam(zipline, MinePosition);
        var mid = Vector2.Lerp(a, b, tMine);
        var length = Vector2.Distance(a, b);
        var angle = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;

        var renderers = new HashSet<Renderer>();
        foreach (var r in zipline.GetComponentsInChildren<Renderer>(true)) if (r) renderers.Add(r);
        foreach (var r in Object.FindObjectsOfType<Renderer>())
        {
            if (!r) continue;
            var name = r.gameObject.name.ToLowerInvariant();
            if (!(name.Contains("zip") || name.Contains("rope") || name.Contains("line") || name.Contains("cable") || name.Contains("wire"))) continue;
            // 綱の真ん中にかかっている絵だけ
            var bounds = r.bounds;
            bounds.Expand(new Vector3(0.5f, 0.5f, 1000f));
            if (bounds.Contains(new Vector3(mid.x, mid.y, bounds.center.z))) renderers.Add(r);
        }
        foreach (var r in renderers)
        {
            var bounds = r.bounds;
            Logger.Info($"ジップラインの絵: {r.gameObject.name} ({r.GetIl2CppType().Name}) 中心 {(Vector2)bounds.center} 大きさ {(Vector2)bounds.size}", "LadderBreaker");
            if (r.TryCast<LineRenderer>() is LineRenderer line)
            {
                // 線の、鉱山の上あたりだけ透明にする(線の向きは、最初と最後の点で決める)
                var tLine = tMine;
                if (line.positionCount >= 2)
                {
                    Vector2 p0 = line.GetPosition(0);
                    Vector2 pN = line.GetPosition(line.positionCount - 1);
                    if (!line.useWorldSpace) { p0 = line.transform.TransformPoint(p0); pN = line.transform.TransformPoint(pN); }
                    if (Vector2.Distance(p0, b) < Vector2.Distance(p0, a)) tLine = 1f - tMine;
                }
                var half = Mathf.Clamp(1.5f / Mathf.Max(length, 0.1f), 0.05f, 0.2f);
                var from = Mathf.Clamp(tLine - half, 0.02f, 0.97f);
                var to = Mathf.Clamp(tLine + half, from + 0.01f, 0.98f);
                var old = line.colorGradient;
                var gradient = new Gradient();
                gradient.SetKeys(old.colorKeys, new GradientAlphaKey[]
                {
                    Alpha(1f, 0f), Alpha(1f, from - 0.01f), Alpha(0f, from), Alpha(0f, to), Alpha(1f, to + 0.01f), Alpha(1f, 1f),
                });
                line.colorGradient = gradient;
                LineGradients.Add((line, old));
            }
            else if (r.TryCast<SpriteRenderer>() is SpriteRenderer sprite)
            {
                // 手すりなど、綱の真ん中にかからない小さな絵はそのまま
                if (sprite.bounds.size.magnitude < length * 0.5f) continue;
                if (!whiteSprite) whiteSprite = UtilsSprite.CreateWhiteSprite(4, 4, 4f);
                var maskObj = new GameObject("LadderBreakerZiplineMask");
                maskObj.transform.position = new Vector3(mid.x, mid.y, sprite.transform.position.z);
                maskObj.transform.eulerAngles = new Vector3(0f, 0f, angle);
                maskObj.transform.localScale = new Vector3(3f, 1.2f, 1f);
                var mask = maskObj.AddComponent<SpriteMask>();
                mask.sprite = whiteSprite;
                mask.isCustomRangeActive = true;
                mask.frontSortingLayerID = sprite.sortingLayerID;
                mask.frontSortingOrder = sprite.sortingOrder;
                mask.backSortingLayerID = sprite.sortingLayerID;
                mask.backSortingOrder = sprite.sortingOrder - 1;
                // はしごと同じく、このゲームの絵では VisibleInsideMask で真ん中が消える
                sprite.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
                Masks.Add((sprite, maskObj));
            }
        }
        if (renderers.Count == 0) Logger.Info("ジップラインの綱の絵が見つからなかった", "LadderBreaker");
        _ = new LateTask(ClearMasks, 10f, "LadderBreakerMask", true);
    }
    static readonly List<(LineRenderer line, Gradient old)> LineGradients = new();
    static GradientAlphaKey Alpha(float alpha, float time) => new() { alpha = alpha, time = time };

    static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        if (ab.sqrMagnitude < 0.0001f) return Vector2.Distance(p, a);
        var t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return Vector2.Distance(p, a + ab * t);
    }

    static void ClearMasks()
    {
        foreach (var (line, old) in LineGradients)
            if (line) line.colorGradient = old;
        LineGradients.Clear();
        foreach (var (renderer, maskObj) in Masks)
        {
            if (renderer) renderer.maskInteraction = SpriteMaskInteraction.None;
            if (maskObj) Object.Destroy(maskObj);
        }
        Masks.Clear();
    }

    /// <summary>はしごにいたキャラ(の見た目だけのコピー)が、その場からはしごの下まで落ちていく</summary>
    static IEnumerator CoFall(PlayerControl victim, Vector2 start, Vector2 bottom)
    {
        var hud = HudManager.Instance;
        if (hud == null || victim == null) yield break;
        var isSelf = victim.AmOwner;

        // 見た目だけのキャラを、本物と同じ大きさ・同じ層で作る
        PoolablePlayer figure = null;
        // 落ちた本人の画面では、明かりが本物のキャラ(隠している)についたままなので、落ちていくキャラが暗がりに入って見えなくなる。
        // そのため本人の画面では、落ちていくキャラを影より手前に出す
        float? frontZ = null;
        try
        {
            figure = Object.Instantiate(hud.IntroPrefab.PlayerPrefab);
            figure.gameObject.SetActive(true);
            figure.UpdateFromPlayerData(victim.Data, PlayerOutfitType.Default, PlayerMaterial.MaskType.None, false, null, true);
            figure.ToggleName(false);
            // 向きは、そのときの本物のキャラ(ジップラインなら、下っている向き)にそろえる
            figure.SetFlipX(victim.cosmetics != null && victim.cosmetics.FlipX);
            var layer = victim.gameObject.layer;
            foreach (var t in figure.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            figure.transform.position = new Vector3(start.x, start.y, victim.transform.position.z - 0.01f);
            // 体の絵の高さを本物にそろえる
            var real = victim.cosmetics?.currentBodySprite?.BodySprite;
            var copy = figure.cosmetics?.currentBodySprite?.BodySprite;
            if (real != null && copy != null && copy.bounds.size.y > 0.01f)
                figure.transform.localScale *= real.bounds.size.y / copy.bounds.size.y;
            if (isSelf) hud.PlayerCam.SetTarget(figure);
            if (isSelf && hud.ShadowQuad != null && hud.ShadowQuad.GetComponent<Renderer>() is Renderer shadow)
            {
                foreach (var r in figure.GetComponentsInChildren<Renderer>(true))
                {
                    var order = r.sortingOrder;
                    r.sortingLayerID = shadow.sortingLayerID;
                    r.sortingOrder = shadow.sortingOrder + 10 + order;
                }
                frontZ = hud.ShadowQuad.transform.position.z - 0.1f;
            }
        }
        catch (System.Exception ex)
        {
            Logger.Error(ex.ToString(), "LadderBreaker");
        }

        // 落ちる時間は高さで決める(高いほど長い)
        var height = Mathf.Max(0f, start.y - bottom.y);
        var duration = Mathf.Clamp(Mathf.Sqrt(height) * 0.4f, 0.35f, 1.0f);
        const float slip = 0.18f; // 足場がなくなって一瞬ぶら下がる時間
        var baseScale = figure ? figure.transform.localScale : Vector3.one;
        for (var t = 0f; t < slip + duration; t += Time.deltaTime)
        {
            // 落ちているあいだは、本物のキャラ(幽霊)と死体を隠す
            HideRealBody(victim, true);
            if (figure)
            {
                Vector2 pos;
                float angle;
                if (t < slip)
                {
                    var q = t / slip;
                    pos = start + new Vector2(Mathf.Sin(q * 20f) * 0.04f, -0.08f * q);
                    angle = Mathf.Sin(q * 20f) * 6f;
                }
                else
                {
                    // だんだん速く、はしごの下まで落ちる
                    var q = Mathf.Clamp01((t - slip) / duration);
                    var from = start + new Vector2(0f, -0.08f);
                    pos = Vector2.Lerp(from, bottom, q * q);
                    angle = -15f * q;
                }
                figure.transform.position = new Vector3(pos.x, pos.y, frontZ ?? pos.y / 1000f - 0.01f);
                figure.transform.localEulerAngles = new Vector3(0f, 0f, angle);
            }
            yield return null;
        }

        // 着地: 少しつぶれてから消え、死体を見せる
        if (figure)
        {
            figure.transform.localEulerAngles = Vector3.zero;
            figure.transform.localScale = new Vector3(baseScale.x * 1.15f, baseScale.y * 0.8f, baseScale.z);
            if (isSelf) hud.PlayerCam.ShakeScreen(0.2f, 0.4f);
        }
        // ホストが実際に死なせて、死体が下にできるまでは、落ちたキャラを下に置いたまま、本物を隠しておく
        for (var t = 0f; t < 10f; t += Time.deltaTime)
        {
            if (victim == null || (victim.Data.IsDead && HasBody(victim) && t >= 0.12f)) break;
            HideRealBody(victim, true);
            yield return null;
        }
        if (figure) Object.Destroy(figure.gameObject);
        HideRealBody(victim, false);
        if (isSelf && PlayerControl.LocalPlayer != null) hud.PlayerCam.SetTarget(PlayerControl.LocalPlayer);

        // 落ちた本人の画面では、下に着いたところでキルのアニメーションを出す(死んだのは落ちた瞬間のまま)
        if (!isSelf) yield break;
        try
        {
            var data = victim.Data;
            if (data != null && hud.KillOverlay != null)
            {
                showingOwnKillAnimation = true;
                hud.KillOverlay.ShowKillAnimation(data, data);
            }
        }
        catch (System.Exception ex)
        {
            Logger.Error(ex.ToString(), "LadderBreaker");
        }
        finally
        {
            showingOwnKillAnimation = false;
        }
    }

    static bool HasBody(PlayerControl victim) =>
        Object.FindObjectsOfType<DeadBody>().Any(b => b != null && b.ParentId == victim.PlayerId);

    /// <summary>本物のキャラ(幽霊)と死体を、見えなくする/元に戻す</summary>
    static void HideRealBody(PlayerControl victim, bool hide)
    {
        try
        {
            foreach (var body in Object.FindObjectsOfType<DeadBody>())
            {
                if (body == null || body.ParentId != victim.PlayerId) continue;
                foreach (var r in body.bodyRenderers) if (r) r.enabled = !hide;
            }
            var local = PlayerControl.LocalPlayer;
            if (hide) victim.Visible = false;
            else if (local != null) victim.Visible = local.Data.IsDead || !victim.Data.IsDead;
        }
        catch (System.Exception ex)
        {
            if (!hide) Logger.Error(ex.ToString(), "LadderBreaker");
        }
    }
    #endregion

    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        ClearMasks();
        // 会議が始まったら、はしごは元に戻る
        ResetState();
        Climbing.Clear();
        Riding.Clear();
        PendingFalls.Clear();
        SendRPC();
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (!Is(seer) || seer.PlayerId != seen.PlayerId || isForMeeting || !MapHasLadders || IsActive || RemainingUses <= 0 || !Player.IsAlive()) return "";
        // 画面の下に出すとき(Mod あり)は、右下のボタンにかからないよう 2 行にする
        var key = (IsFungle ? "LadderBreakerLowerReadyFungle" : "LadderBreakerLowerReady") + (isForHud ? "Hud" : "");
        var mes = $"<color={RoleInfo.RoleColorCode}>{GetString(key)}</color>";
        return isForHud ? mes : $"<size=50%>{mes}</size>";
    }

    /// <summary>外しているあいだ、全員の名前の下に残り秒数を出す(どこのはしごかは出さない)</summary>
    public string GetLowerTextOthers(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seer != seen || isForMeeting || !IsActive) return "";
        // どこが外されたかが分からないよう、ファングルでは、はしごかジップラインかを分けずに出す
        var key = IsFungle ? "LadderBreakerRemovedAny" : "LadderBreakerRemovedLadder";
        var mes = $"<color={RoleInfo.RoleColorCode}>{string.Format(GetString(key), Mathf.CeilToInt(Remaining))}</color>";
        return isForHud ? mes : $"<size=60%>{mes}</size>";
    }

    public override string GetAbilityButtonText() => GetString("LadderBreaker_AbilityButton");
    // はしご外しボタンの画像(Resources/Wakaba/Button/LadderBreaker_Ability.png)
    public override bool OverrideAbilityButton(out string text)
    {
        text = "LadderBreaker_Ability";
        return true;
    }
}

/// <summary>はしごから落ちた本人の画面で、死んだ瞬間のキルのアニメーションを止める(落ち切ったところで出し直す)</summary>
[HarmonyLib.HarmonyPatch(typeof(KillOverlay), nameof(KillOverlay.ShowKillAnimation), typeof(NetworkedPlayerInfo), typeof(NetworkedPlayerInfo))]
class LadderBreakerKillOverlayPatch
{
    public static bool Prefix(NetworkedPlayerInfo victim) => !LadderBreaker.ShouldHoldKillAnimation(victim);
}
