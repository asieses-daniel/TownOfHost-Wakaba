using AmongUs.GameOptions;

using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Crewmate;

/// <summary>
/// わかば村: ゲッサー(クルー)
/// 会議で自投票して能力使用モードにし、推測したい人に投票すると役職の一覧がチャットに届く。
/// 番号をチャットで送ると推測し、当たれば相手が、外れれば自分が死亡する。
/// 推測の処理は <see cref="GuessManager"/> が行う。
/// </summary>
public sealed class NiceGuesser : RoleBase, IGuesser
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(NiceGuesser),
            player => new NiceGuesser(player),
            CustomRoles.NiceGuesser,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Crewmate,
            39200,
            SetupOptionItem,
            "Ng",
            "#999900",
            (3, 14),
            from: From.TheOtherRoles
        );
    public NiceGuesser(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        GuessLimit = OptionGuessLimit.GetInt();
        MeetingGuessLimit = OptionMeetingGuessLimit.GetInt();
    }

    enum OptionName
    {
        CanGuessTime,
        OwnCanGuessTime,
    }
    static OptionItem OptionGuessLimit;
    static OptionItem OptionMeetingGuessLimit;
    public int GuessLimit { get; }
    public int MeetingGuessLimit { get; }

    static void SetupOptionItem()
    {
        OptionGuessLimit = IntegerOptionItem.Create(RoleInfo, 10, OptionName.CanGuessTime, new(1, 15, 1), 3, false)
            .SetValueFormat(OptionFormat.Times);
        OptionMeetingGuessLimit = IntegerOptionItem.Create(RoleInfo, 11, OptionName.OwnCanGuessTime, new(1, 15, 1), 1, false)
            .SetValueFormat(OptionFormat.Times);
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
        => GuessManager.GetLowerText(this, seer, seen, isForMeeting, isForHud);
    public override string GetProgressText(bool comms = false, bool GameLog = false)
        => GuessManager.GetProgressText(this, RoleInfo.RoleColor);
}
