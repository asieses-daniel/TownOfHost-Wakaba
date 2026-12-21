using AmongUs.GameOptions;

using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Impostor;

/// <summary>
/// TOHW: イビルゲッサー(インポスター)
/// 通常のキルもできる。
/// 会議で自投票して能力使用モードにし、推測したい人に投票すると役職の一覧がチャットに届く。
/// 番号をチャットで送ると推測し、当たれば相手が、外れれば自分が死亡する。
/// 推測の処理は <see cref="GuessManager"/> が行う。
/// </summary>
public sealed class EvilGuesser : RoleBase, IImpostor, IGuesser
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(EvilGuesser),
            player => new EvilGuesser(player),
            CustomRoles.EvilGuesser,
            () => RoleTypes.Impostor,
            CustomRoleTypes.Impostor,
            39300,
            SetupOptionItem,
            "Eg",
            OptionSort: (8, 5),
            from: From.TheOtherRoles
        );
    public EvilGuesser(PlayerControl player)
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
        EvilGuesserCanGuessCrewmate,
    }
    static OptionItem OptionGuessLimit;
    static OptionItem OptionMeetingGuessLimit;
    static OptionItem OptionCanGuessCrewmate;
    /// <summary>TOHW: クルーメイトを推測できるか(オフなら推測の一覧にクルーメイトを出さない)</summary>
    public static bool CanGuessCrewmate => OptionCanGuessCrewmate?.GetBool() ?? true;
    public int GuessLimit { get; }
    public int MeetingGuessLimit { get; }

    static void SetupOptionItem()
    {
        OptionGuessLimit = IntegerOptionItem.Create(RoleInfo, 10, OptionName.CanGuessTime, new(1, 15, 1), 3, false)
            .SetValueFormat(OptionFormat.Times);
        OptionMeetingGuessLimit = IntegerOptionItem.Create(RoleInfo, 11, OptionName.OwnCanGuessTime, new(1, 15, 1), 1, false)
            .SetValueFormat(OptionFormat.Times);
        OptionCanGuessCrewmate = BooleanOptionItem.Create(RoleInfo, 12, OptionName.EvilGuesserCanGuessCrewmate, true, false);
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
        => GuessManager.GetLowerText(this, seer, seen, isForMeeting, isForHud);
    public override string GetProgressText(bool comms = false, bool GameLog = false)
        => GuessManager.GetProgressText(this, RoleInfo.RoleColor);
}
