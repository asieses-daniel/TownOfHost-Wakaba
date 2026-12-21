using AmongUs.GameOptions;
using UnityEngine;

using TownOfHost.Roles.Core;

namespace TownOfHost.Roles.Crewmate;

/// <summary>
/// TOHW オリジナル: 怖がり<br/>
/// 死体のある部屋に入ると、停電したように視界が暗くなる。部屋を出るか、死体がなくなると元に戻る。<br/>
/// 視界はホストがゲーム設定として送るので、Modを入れていなくても暗くなる。
/// </summary>
public sealed class Scaredy : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Scaredy),
            player => new Scaredy(player),
            CustomRoles.Scaredy,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Crewmate,
            40100,
            SetupOptionItem,
            "Sd",
            "#7a86a8",
            (3, 20)
        );
    public Scaredy(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        DarkVision = OptionDarkVision.GetFloat();
        IsDark = false;
        CheckTimer = 0f;
    }

    static OptionItem OptionDarkVision;
    enum OptionName { ScaredyDarkVision }
    static void SetupOptionItem()
    {
        OptionDarkVision = FloatOptionItem.Create(RoleInfo, 10, OptionName.ScaredyDarkVision, new(0f, 1f, 0.05f), 0.2f, false)
            .SetValueFormat(OptionFormat.Multiplier);
    }

    /// <summary>暗くなっている間の視界</summary>
    static float DarkVision;
    /// <summary>部屋の死体を調べる間隔(秒)</summary>
    const float CheckInterval = 0.25f;

    /// <summary>死体のある部屋にいて視界が暗くなっているか [ホストのみ]</summary>
    bool IsDark;
    float CheckTimer;

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask) return;

        CheckTimer -= Time.fixedDeltaTime;
        if (CheckTimer > 0f) return;
        CheckTimer = CheckInterval;

        var dark = Player.IsAlive() && IsInRoomWithDeadBody();
        if (dark == IsDark) return;
        SetDark(dark);
    }

    /// <summary>今いる部屋(通路はのぞく)に死体があるか</summary>
    bool IsInRoomWithDeadBody()
    {
        var room = Player.GetPlainShipRoom();
        if (room == null || room.RoomId == SystemTypes.Hallway || room.roomArea == null) return false;
        foreach (var body in Object.FindObjectsOfType<DeadBody>())
        {
            if (body != null && room.roomArea.OverlapPoint(body.TruePosition)) return true;
        }
        return false;
    }

    /// <summary>視界を暗くする/元に戻す [ホストのみ]</summary>
    void SetDark(bool dark)
    {
        IsDark = dark;
        Logger.Info($"{Player.Data.GetLogPlayerName()} {(dark ? "が死体のある部屋に入って暗くなった" : "の視界が元に戻った")}", "Scaredy");
        Player.MarkDirtySettings();
    }

    public override void ApplyGameOptions(IGameOptions opt)
    {
        // 本物の停電中はすでに暗いので、さらに暗くはしない
        if (!IsDark || Utils.IsActive(SystemTypes.Electrical)) return;
        opt.SetFloat(FloatOptionNames.CrewLightMod, DarkVision);
        opt.SetFloat(FloatOptionNames.ImpostorLightMod, DarkVision);
    }

    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        // 会議で死体は消えるので、会議の視界は元に戻しておく
        if (IsDark) SetDark(false);
        CheckTimer = 0f;
    }
}
