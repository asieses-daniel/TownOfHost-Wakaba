using AmongUs.GameOptions;
using UnityEngine;

using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Impostor;

/// <summary>
/// わかば村オリジナル: バーサーカー
/// キルクールが明けると、キルモーションなしで近くにいる人を自動でキルする。
/// </summary>
public sealed class Berserker : RoleBase, IImpostor
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Berserker),
            player => new Berserker(player),
            CustomRoles.Berserker,
            () => RoleTypes.Impostor,
            CustomRoleTypes.Impostor,
            38700,
            SetupOptionItem,
            "Bk",
            "#50EF3A",
            OptionSort: (8, 4)
        );
    public Berserker(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        CooldownTimer = float.MaxValue;
    }

    static OptionItem OptionKillCooldown;

    /// <summary>ホスト側で数えている残りキルクール</summary>
    float CooldownTimer;

    static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(0f, 180f, 0.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
    }

    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();

    /// <summary>自動キルの処理中だけtrue。キルボタンでの通常キルは受け付けない</summary>
    bool IsAutoKilling;
    public bool CanUseKillButton() => IsAutoKilling && Player.IsAlive();

    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        // 念のため、自動キル以外のキルは止める
        if (!IsAutoKilling) info.DoKill = false;
    }

    /// <summary>
    /// 実際に適用されているキルクール(ラストインポスター等の短縮込み)。
    /// SetKillCooldown直後は一時的に2倍の値が入るため、設定値を上限にする。
    /// </summary>
    float CurrentKillCooldown
        => Main.AllPlayerKillCooldown.TryGetValue(Player.PlayerId, out var cooldown)
            ? Mathf.Min(cooldown, OptionKillCooldown.GetFloat())
            : OptionKillCooldown.GetFloat();

    void ResetTimer() => CooldownTimer = CurrentKillCooldown;

    /// <summary>
    /// ホストがこのプレイヤーのキルクールを設定したとき(ゲーム開始時の10秒など)に呼ばれる。
    /// キルボタンが光るタイミングと自動キルのタイミングを合わせる。
    /// </summary>
    public void OnSetKillCooldown(float cooldown)
        => CooldownTimer = Mathf.Min(cooldown, OptionKillCooldown.GetFloat());

    public override void StartGameTasks()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        // ゲーム開始時のキルクール設定がまだ来ていなければ、バニラと同じ10秒にしておく
        if (CooldownTimer == float.MaxValue) CooldownTimer = 10f;
    }

    public override void AfterMeetingTasks()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        ResetTimer();
    }

    void IKiller.OnMurderPlayerAsKiller(MurderInfo info)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        if (!Is(info.AttemptKiller)) return;
        ResetTimer();
    }

    void IKiller.OnCheckMurderDontKill(MurderInfo info)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        if (!Is(info.AttemptKiller)) return;
        // ガードされてもキルクールは消費する
        ResetTimer();
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        if (!GameStates.IsInTask || GameStates.IsMeeting || GameStates.CalledMeeting) return;
        if (!Player.IsAlive()) return;

        if (CooldownTimer > 0f)
        {
            CooldownTimer -= Time.fixedDeltaTime;
            return;
        }

        // クールが明けた後は、誰かがキル範囲に入った(キルボタンが光った)瞬間にキルする
        if (Player.inVent || Player.inMovingPlat) return;
        if (Player.MyPhysics.Animations.IsPlayingAnyLadderAnimation()) return;

        var target = FindTarget();
        if (target == null) return;

        // キルモーションを出さないよう、見た目上は相手がその場で倒れる形にする
        ResetTimer();
        bool killed;
        IsAutoKilling = true;
        try
        {
            killed = CustomRoleManager.OnCheckMurder(Player, target, target, target);
        }
        finally
        {
            IsAutoKilling = false;
        }
        if (killed)
        {
            RPC.PlaySoundRPC(Player.PlayerId, Sounds.KillSound);
            Logger.Info($"{Player.Data.GetLogPlayerName()} => {target.Data.GetLogPlayerName()} 自動キル", "Berserker");
        }
        // ボタン側のキルクールもリセットする
        Player.SetKillCooldown();
    }

    /// <summary>このプレイヤーのキルボタンに使われているキル距離(マジックハンド等の上書き込み)</summary>
    int GetKillDistanceIndex()
    {
        var index = Main.NormalOptions.KillDistance;
        if (Player.Is(CustomRoles.MagicHand))
            index = AddOns.Common.MagicHand.KillDistance.GetInt();
        if (OverrideKilldistance.AllData.TryGetValue(CustomRoles.Berserker, out var own))
            index = own.Killdistance.GetInt();
        if (Player.Is(CustomRoles.LastImpostor) && OverrideKilldistance.AllData.TryGetValue(CustomRoles.LastImpostor, out var last))
            index = last.Killdistance.GetInt();
        return index;
    }

    /// <summary>キル範囲内で一番近い、キル可能なプレイヤー</summary>
    PlayerControl FindTarget()
    {
        var myPos = Player.GetTruePosition();
        var killRange = NormalGameOptionsV12.KillDistances[Mathf.Clamp(GetKillDistanceIndex(), 0, 2)];

        PlayerControl nearest = null;
        var nearestDistance = float.MaxValue;
        foreach (var pc in PlayerCatch.AllAlivePlayerControls)
        {
            if (pc.PlayerId == Player.PlayerId) continue;
            if (pc.Is(CountTypes.Impostor)) continue;
            if (pc.inVent || pc.inMovingPlat) continue;

            var pos = pc.GetTruePosition();
            var distance = Vector2.Distance(myPos, pos);
            if (distance > killRange || distance >= nearestDistance) continue;
            // 壁越しにはキルしない
            if (PhysicsHelpers.AnythingBetween(myPos, pos, Constants.ShipAndObjectsMask, false)) continue;

            nearest = pc;
            nearestDistance = distance;
        }
        return nearest;
    }
}
