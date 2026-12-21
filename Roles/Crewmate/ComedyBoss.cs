using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using UnityEngine;

using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Crewmate;

/// <summary>
/// TOHW オリジナル: お笑い番長
/// ワンクリックボタンで、近くの人にツッコミを入れる。
/// ツッコミを入れられた人は動揺して、指定秒数のあいだその場で動けず、通報・キル・能力も使えなくなる。
/// (止める処理は CustomRoleManager.OnCheckMurder・IUsePhantomButton・変身・ベントの各所で IsStunned を見ている)<br/>
/// ツッコミを使い切ったら、本人の役職をクルーメイトに戻してタスクができるようにする(MODを入れていない人はファントムのままだとタスクができないため)
/// </summary>
public sealed class ComedyBoss : RoleBase, IKiller, IUsePhantomButton
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(ComedyBoss),
            player => new ComedyBoss(player),
            CustomRoles.ComedyBoss,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Crewmate,
            39700,
            SetupOptionItem,
            "Cb",
            "#72491E",
            (3, 17),
            true,
            // 役職が割り当たったときの音
            introSound: () => WakabaSound.Get(SoundName)
        );
    public ComedyBoss(PlayerControl player)
    : base(
        RoleInfo,
        player,
        // タスクはあるが、タスク勝利の数には入れない
        () => HasTask.ForRecompute
    )
    {
        Cooldown = OptionCooldown.GetFloat();
        StunTime = OptionStunTime.GetFloat();
        RemainingUses = OptionUseLimit.GetInt();
        Stunned.Clear();
        Shouting.Clear();
        // static のメソッドを登録するので、お笑い番長が何人いても1回だけ登録される(表示が重ならない)
        CustomRoleManager.OnFixedUpdateOthers.Add(UpdateStun);
        CustomRoleManager.LowerOthers.Add(GetLowerTextOthers);
        CustomRoleManager.SuffixOthers.Add(GetSuffixOthers);
    }

    static OptionItem OptionCooldown;
    static OptionItem OptionUseLimit;
    static OptionItem OptionStunTime;
    enum OptionName
    {
        ComedyBossUseLimit,
        ComedyBossStunTime,
    }
    static float Cooldown;
    static float StunTime;
    int RemainingUses;

    /// <summary>ツッコミを入れられて動揺している人と、残り秒数</summary>
    static readonly Dictionary<byte, float> Stunned = new();
    /// <summary>ツッコミを入れられて動揺しているか(動けない・通報/キル/能力が使えない)</summary>
    public static bool IsStunned(byte playerId) => Stunned.ContainsKey(playerId);
    /// <summary>動揺の残り秒数(動揺していなければ0)</summary>
    public static float StunRemaining(byte playerId) => Stunned.TryGetValue(playerId, out var remaining) ? remaining : 0f;
    public static bool IsStunned(PlayerControl player) => player != null && IsStunned(player.PlayerId);

    /// <summary>ツッコミの効果音(Resources/Wakaba/Sound/ComedyBoss.wav)</summary>
    const string SoundName = "ComedyBoss";

    /// <summary>「なんでやねん！」を名前の下に出している秒数</summary>
    const float ShoutDuration = 3f;
    /// <summary>ツッコミを入れたお笑い番長と、「なんでやねん！」を出す残り秒数</summary>
    static readonly Dictionary<byte, float> Shouting = new();

    static void SetupOptionItem()
    {
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.Cooldown, OptionBaseCoolTime, 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionUseLimit = IntegerOptionItem.Create(RoleInfo, 11, OptionName.ComedyBossUseLimit, new(1, 15, 1), 3, false)
            .SetValueFormat(OptionFormat.Times);
        OptionStunTime = FloatOptionItem.Create(RoleInfo, 12, OptionName.ComedyBossStunTime, new(1f, 30f, 0.5f), 5f, false)
            .SetValueFormat(OptionFormat.Seconds);
    }

    // キルはしない(ワンクリックボタンのためにインポスター扱いにしているだけ)
    public bool CanKill => false;
    public bool CanUseKillButton() => false;
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => false;
    public float CalculateKillCooldown() => 0f;
    public void OnCheckMurderAsKiller(MurderInfo info) => info.DoKill = false;

    bool IUsePhantomButton.IsPhantomRole => RemainingUses > 0;
    bool IUsePhantomButton.IsresetAfterKill => false;
    public override bool CanUseAbilityButton() => RemainingUses > 0;
    // 使い切った後は、会議後もクルーメイトのままにする
    public override RoleTypes? AfterMeetingRole => RemainingUses > 0 ? null : RoleTypes.Crewmate;
    public override void ApplyGameOptions(IGameOptions opt)
    {
        opt.SetVision(false);
        AURoleOptions.PhantomCooldown = Cooldown;
    }

    public override string GetProgressText(bool comms = false, bool GameLog = false)
        => Utils.ColorString(RemainingUses > 0 ? RoleInfo.RoleColor : Color.gray, $"({RemainingUses})");
    public override string GetAbilityButtonText() => GetString("ComedyBoss_AbilityButton");
    // ツッコミボタンの画像(Resources/Wakaba/Button/ComedyBoss_Ability.png)
    public override bool OverrideAbilityButton(out string text)
    {
        text = "ComedyBoss_Ability";
        return true;
    }

    void IUsePhantomButton.OnClick(ref bool AdjustKillCooldown, ref bool? ResetCooldown)
    {
        AdjustKillCooldown = true;
        ResetCooldown = false;
        if (RemainingUses <= 0 || GameStates.CalledMeeting) return;

        var target = Player.GetKillTarget(true);
        if (target == null || !target.IsAlive() || IsStunned(target)) return;

        RemainingUses--;
        ResetCooldown = true;
        Shouting[Player.PlayerId] = ShoutDuration;
        Stun(target);
        PlaySoundFor(Player.PlayerId, target.PlayerId);
        Logger.Info($"{Player.Data.GetLogPlayerName()} => {target.Data.GetLogPlayerName()} にツッコミ", "ComedyBoss");
        UtilsGameLog.AddGameLog("ComedyBoss", string.Format(GetString("ComedyBoss.log"), UtilsName.GetPlayerColor(Player, true), UtilsName.GetPlayerColor(target, true)));
        SendRPC(Player.PlayerId, target.PlayerId);

        if (RemainingUses <= 0)
        {
            // ボタンの処理が終わってから、クルーメイトに戻す
            _ = new LateTask(BecomeCrewmate, 0.5f, "ComedyBoss BecomeCrewmate", true);
        }
    }

    /// <summary>ツッコミを使い切ったので、全員から見て本人をクルーメイトにする [ホストのみ]</summary>
    void BecomeCrewmate()
    {
        if (!AmongUsClient.Instance.AmHost || GameStates.CalledMeeting || !Player.IsAlive()) return;
        foreach (var pc in PlayerCatch.AllPlayerControls)
        {
            Player.RpcSetRoleDesync(RoleTypes.Crewmate, pc.GetClientId());
        }
        _ = new LateTask(() => UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player), 0.2f, "ComedyBoss Notify", true);
    }

    #region 動揺
    /// <summary>ツッコミを入れて動揺させる [ホストのみ]</summary>
    void Stun(PlayerControl target)
    {
        Stunned[target.PlayerId] = StunTime;
        target.GetPlayerState().CanMove = false;
        target.MarkDirtySettings();
        // MODを入れている人には、キルの音の代わりにツッコミの音を鳴らすので、赤く光らせるだけにする
        if (!target.IsModClient()) target.KillFlash();
        else if (target.PlayerId == PlayerControl.LocalPlayer.PlayerId) Utils.FlashColor(new(1f, 0f, 0f, 0.5f));
        UtilsNotifyRoles.NotifyRoles(SpecifySeer: [target, Player]);
    }
    /// <summary>動揺をとく [ホストのみ]</summary>
    static void Release(byte playerId)
    {
        Stunned.Remove(playerId);
        var player = PlayerCatch.GetPlayerById(playerId);
        if (player == null) return;
        player.GetPlayerState().CanMove = true;
        player.MarkDirtySettings();
        UtilsNotifyRoles.NotifyRoles(SpecifySeer: player);
    }

    /// <summary>全員のタスクターン中に呼ばれる(ホスト以外も)</summary>
    static void UpdateStun(PlayerControl player)
    {
        UpdateShout(player);
        if (!Stunned.TryGetValue(player.PlayerId, out var remaining)) return;

        remaining -= Time.fixedDeltaTime;
        if (!AmongUsClient.Instance.AmHost)
        {
            Stunned[player.PlayerId] = Mathf.Max(0, remaining);
            return;
        }
        if (remaining <= 0 || !player.IsAlive())
        {
            Release(player.PlayerId);
            SendStunRPC();
            return;
        }
        // 残り秒数の表示を1秒ごとに更新する
        if (Mathf.CeilToInt(remaining) != Mathf.CeilToInt(Stunned[player.PlayerId]))
            UtilsNotifyRoles.NotifyRoles(SpecifySeer: player);
        Stunned[player.PlayerId] = remaining;
    }

    static void UpdateShout(PlayerControl player)
    {
        if (!Shouting.TryGetValue(player.PlayerId, out var remaining)) return;
        remaining -= Time.fixedDeltaTime;
        if (0 < remaining)
        {
            Shouting[player.PlayerId] = remaining;
            return;
        }
        Shouting.Remove(player.PlayerId);
        if (AmongUsClient.Instance.AmHost) UtilsNotifyRoles.NotifyRoles(SpecifySeer: player);
    }

    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        // 会議が始まったら全員の動揺をとく
        Shouting.Clear();
        if (!AmongUsClient.Instance.AmHost) return;
        foreach (var id in Stunned.Keys.ToArray()) Release(id);
        SendRPC();
    }

    public override bool CancelReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target, ref DontReportreson reason)
    {
        // 動揺している人は通報も緊急ボタンもできない
        if (!IsStunned(reporter)) return false;
        reason = DontReportreson.Other;
        return true;
    }

    public static string GetSuffixOthers(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        // 「なんでやねん！」はお笑い番長本人の画面にだけ出す
        if (isForMeeting || seer != seen || !Shouting.ContainsKey(seen.PlayerId)) return "";
        return Utils.ColorString(RoleInfo.RoleColor, GetString("ComedyBossShout"));
    }

    public static string GetLowerTextOthers(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seer != seen || isForMeeting || !Stunned.TryGetValue(seer.PlayerId, out var remaining)) return "";

        var mes = Utils.ColorString(RoleInfo.RoleColor, string.Format(GetString("ComedyBossStunned"), Mathf.CeilToInt(remaining)));
        return isForHud ? mes : $"<size=120%>{mes}</size>";
    }
    #endregion

    #region 同期
    const byte NoPlayer = byte.MaxValue;
    /// <param name="user">ツッコミを使った人(音を鳴らす)</param>
    /// <param name="target">ツッコミを使われた人(音を鳴らして赤く光らせる)</param>
    void SendRPC(byte user = NoPlayer, byte target = NoPlayer)
    {
        using var sender = CreateSender();
        sender.Writer.Write(RemainingUses);
        WriteStunned(sender.Writer);
        sender.Writer.Write(user);
        sender.Writer.Write(target);
    }
    /// <summary>自分が使った人か使われた人なら、ツッコミの音を鳴らす</summary>
    static void PlaySoundFor(byte user, byte target)
    {
        var me = PlayerControl.LocalPlayer.PlayerId;
        if (me == user || me == target) WakabaSound.Play(SoundName);
    }
    /// <summary>どのお笑い番長からでもよいので、動揺している人の一覧を送る</summary>
    static void SendStunRPC()
    {
        var moru = CustomRoleManager.AllActiveRoles.Values.OfType<ComedyBoss>().FirstOrDefault();
        moru?.SendRPC();
    }
    static void WriteStunned(MessageWriter writer)
    {
        writer.Write(Stunned.Count);
        foreach (var (id, remaining) in Stunned)
        {
            writer.Write(id);
            writer.Write(remaining);
        }
        writer.Write(Shouting.Count);
        foreach (var (id, remaining) in Shouting)
        {
            writer.Write(id);
            writer.Write(remaining);
        }
    }
    public override void ReceiveRPC(MessageReader reader)
    {
        RemainingUses = reader.ReadInt32();
        Stunned.Clear();
        var count = reader.ReadInt32();
        for (var i = 0; i < count; i++) Stunned[reader.ReadByte()] = reader.ReadSingle();
        Shouting.Clear();
        count = reader.ReadInt32();
        for (var i = 0; i < count; i++) Shouting[reader.ReadByte()] = reader.ReadSingle();
        var user = reader.ReadByte();
        var target = reader.ReadByte();
        PlaySoundFor(user, target);
        if (target == PlayerControl.LocalPlayer.PlayerId) Utils.FlashColor(new(1f, 0f, 0f, 0.5f));
    }
    #endregion
}
