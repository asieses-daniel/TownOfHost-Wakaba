using AmongUs.GameOptions;
using Hazel;

using TownOfHost.Roles.Core;

namespace TownOfHost.Roles.Crewmate;

/// <summary>
/// TOHW オリジナル: スリーパー
/// 停電が5秒以内に直らないと、「( ˘ω˘)ｽﾔｧ」と表示されて停電が明けるまで移動速度が設定した値になる。
/// 停電が明けると「朝か...」と表示されて元の移動速度に戻る。
/// </summary>
public sealed class Sleeper : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Sleeper),
            player => new Sleeper(player),
            CustomRoles.Sleeper,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Crewmate,
            39500,
            SetupOptionItem,
            "Sl",
            "#6C31BC",
            (3, 16)
        );
    public Sleeper(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        LightsOutTimer = 0;
        IsSleeping = false;
        MorningTimer = 0;
    }

    static OptionItem OptionSleepSpeed;
    enum OptionName { SleeperSleepSpeed }
    static void SetupOptionItem()
    {
        OptionSleepSpeed = FloatOptionItem.Create(RoleInfo, 10, OptionName.SleeperSleepSpeed, new(0f, 3f, 0.05f), 0.5f, false)
            .SetValueFormat(OptionFormat.Multiplier);
    }

    /// <summary>停電が続くと眠ってしまうまでの秒数</summary>
    const float SleepDelay = 5f;
    /// <summary>起きたときに「朝か...」を出しておく秒数</summary>
    const float MorningDuration = 3f;

    /// <summary>停電が始まってからの秒数(ホストのみ)</summary>
    float LightsOutTimer;
    /// <summary>眠っていて移動速度が落ちているか</summary>
    bool IsSleeping;
    /// <summary>眠る前の移動速度(起きたときに戻す)[ホストのみ]</summary>
    float SpeedBeforeSleep;
    /// <summary>「朝か...」を出している残り秒数。0なら出さない</summary>
    float MorningTimer;
    bool ShowMorning => MorningTimer > 0;

    void SendRPC()
    {
        using var sender = CreateSender();
        sender.Writer.Write(IsSleeping);
        sender.Writer.Write(ShowMorning);
    }
    public override void ReceiveRPC(MessageReader reader)
    {
        IsSleeping = reader.ReadBoolean();
        MorningTimer = reader.ReadBoolean() ? MorningDuration : 0;
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask) return;

        if (ShowMorning)
        {
            MorningTimer -= UnityEngine.Time.fixedDeltaTime;
            if (!ShowMorning)
            {
                SendRPC();
                UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);
            }
        }

        // 死んだら起こす(遅いままにしない)
        if (!Player.IsAlive())
        {
            if (IsSleeping) SetSleeping(false, false);
            return;
        }

        if (Utils.IsActive(SystemTypes.Electrical))
        {
            if (IsSleeping) return;
            LightsOutTimer += UnityEngine.Time.fixedDeltaTime;
            if (LightsOutTimer >= SleepDelay) SetSleeping(true, false);
        }
        else
        {
            LightsOutTimer = 0;
            if (IsSleeping) SetSleeping(false, true);
        }
    }

    /// <summary>眠らせる/起こす [ホストのみ]</summary>
    /// <param name="morning">起きたときに「朝か...」を出すか</param>
    void SetSleeping(bool sleep, bool morning)
    {
        IsSleeping = sleep;
        MorningTimer = !sleep && morning ? MorningDuration : 0;
        LightsOutTimer = 0;
        Logger.Info($"{Player.Data.GetLogPlayerName()} {(sleep ? "が眠った" : "が起きた")}", "Sleeper");

        if (sleep)
        {
            SpeedBeforeSleep = Main.AllPlayerSpeed[Player.PlayerId];
            Main.AllPlayerSpeed[Player.PlayerId] = OptionSleepSpeed.GetFloat();
        }
        else Main.AllPlayerSpeed[Player.PlayerId] = SpeedBeforeSleep;
        Player.MarkDirtySettings();
        SendRPC();
        UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);
    }

    public override void ApplyGameOptions(IGameOptions opt)
    {
        // 停電中は自分の名前の下の「( ˘ω˘)ｽﾔｧ」まで暗くなって見えないので、
        // 眠っている間は停電でも視界が狭くならないようにする(ムーンと同じ)
        if (IsSleeping && Utils.IsActive(SystemTypes.Electrical))
        {
            opt.SetFloat(FloatOptionNames.CrewLightMod, Main.DefaultCrewmateVision * AURoleOptions.ElectricalCrewVision);
            opt.SetFloat(FloatOptionNames.ImpostorLightMod, Main.DefaultImpostorVision);
        }
    }

    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        // 会議中は表示を消す。停電が続いていれば、会議後もそのまま眠っている
        MorningTimer = 0;
        LightsOutTimer = 0;
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (isForMeeting || !Is(seer) || seer.PlayerId != seen.PlayerId) return "";

        string mes;
        if (IsSleeping) mes = GetString("SleeperSleep");
        else if (ShowMorning) mes = GetString("SleeperMorning");
        else return "";

        mes = Utils.ColorString(RoleInfo.RoleColor, mes);
        return isForHud ? mes : $"<size=150%>{mes}</size>";
    }
}
