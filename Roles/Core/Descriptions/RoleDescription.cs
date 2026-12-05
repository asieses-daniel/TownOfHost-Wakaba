using System.Text;

namespace TownOfHost.Roles.Core.Descriptions;

public abstract class RoleDescription
{
    public RoleDescription(SimpleRoleInfo roleInfo)
    {
        RoleInfo = roleInfo;
    }

    public SimpleRoleInfo RoleInfo { get; }
    /// <summary>イントロなどで表示される短い文</summary>
    public abstract string Blurb { get; }
    /// <summary>
    /// ヘルプコマンドで使用される長い説明文<br/>
    /// AmongUs2023.7.12時点で，Impostor, Crewmateに関してはバニラ側でロング説明文が未実装のため「タスクを行う」と表示される
    /// </summary>
    public abstract string Description { get; }
    public string FullFormatHelp
    {
        get
        {
            var builder = new StringBuilder(256);
            //役職とイントロ
            builder.AppendFormat("<{2}><b><line-height=1.3pic><size={0}>{1}\n\n", FirstHeaderSize, Translator.GetRoleString(RoleInfo.RoleName.ToString()), UtilsRoleText.GetRoleColorCode(RoleInfo.RoleName));
            builder.AppendFormat("<size={0}>{1}</b></color>\n", InfoSize, Blurb);
            // 陣営
            builder.AppendFormat("<size={0}>{1}:", "65%", Translator.GetString("Team"));
            var roleTeam = RoleInfo.CustomRoleType == CustomRoleTypes.Madmate ? CustomRoleTypes.Impostor : RoleInfo.CustomRoleType;
            builder.AppendFormat("{0}    ", Translator.GetString($"CustomRoleTypes.{roleTeam}"));

            //カウント
            var count = RoleInfo.CountType;
            var overrideRoleText = CustomRoles.NotAssigned;
            var countText = Translator.GetString(count.ToString());
            switch (count)
            {
                case CountTypes.Impostor: overrideRoleText = CustomRoles.Impostor; break;
                case CountTypes.Jackal: overrideRoleText = CustomRoles.Jackal; break;
                case CountTypes.Fox: overrideRoleText = CustomRoles.Fox; break;
                default: overrideRoleText = CustomRoles.Crewmate; break;
            }

            // わかば村: 純愛者はクルーではなく、純愛者として表示する
            if (RoleInfo.RoleName is CustomRoles.PureLover) overrideRoleText = CustomRoles.PureLover;

            if (overrideRoleText != CustomRoles.NotAssigned) countText = Translator.GetString(overrideRoleText.ToString());

            builder.Append($"{Translator.GetString("Count")}:{countText}    ");

            // バニラ置き換え役職
            builder.Append(Translator.GetString("Basis"));
            builder.AppendFormat(":{0}\n", Translator.GetString(RoleInfo.BaseRoleType.Invoke().ToString()));
            //From
            if (RoleInfo.From != From.None) builder.AppendFormat("{0}\n", UtilsOption.GetFrom(RoleInfo).RemoveSizeTags());

            //説明
            builder.AppendFormat("<size={0}>\n", BlankLineSize);
            builder.AppendFormat("<size={0}>{1}\n", BodySize, Description);
            //設定
            var sb = new StringBuilder();
            if (Options.CustomRoleSpawnChances.TryGetValue(RoleInfo.RoleName, out var op)) UtilsShowOption.ShowChildrenSettings(op, ref sb);
            else if (RoleInfo.RoleName is CustomRoles.Braid) UtilsShowOption.ShowChildrenSettings(Options.CustomRoleSpawnChances[CustomRoles.Driver], ref sb);
            else if (RoleInfo.RoleName is CustomRoles.Altair) UtilsShowOption.ShowChildrenSettings(Options.CustomRoleSpawnChances[CustomRoles.Vega], ref sb);
            else if (RoleInfo.RoleName is CustomRoles.Nue) UtilsShowOption.ShowChildrenSettings(Options.CustomRoleSpawnChances[CustomRoles.Nue], ref sb);
            // わかば村: マッドの設定はマッドスニッチだけに効くので、マッドスニッチにだけ表示する
            if (RoleInfo.RoleName is CustomRoles.MadSnitch)
            {
                string rule = "┣ ";
                string ruleFooter = "┗ ";
                sb.Append($"{Options.MadMateOption.GetName()}: {Options.MadMateOption.GetString().Color(Palette.ImpostorRed)}\n");
                if (Options.MadMateOption.GetBool())
                {
                    sb.Append($"{rule}{Options.MadmateCanFixLightsOut.GetName()}: {Options.MadmateCanFixLightsOut.GetTextString()}\n");
                    sb.Append($"{rule}{Options.MadmateCanFixComms.GetName()}: {Options.MadmateCanFixComms.GetTextString()}\n");
                    sb.Append($"{rule}{Options.MadmateHasLighting.GetName()}: {Options.MadmateHasLighting.GetTextString()}\n");
                    sb.Append($"{rule}{Options.MadmateHasMoon.GetName()}: {Options.MadmateHasMoon.GetTextString()}\n");
                    if (Options.MadmateCanSeeKillFlash.GetBool())
                        sb.Append($"{rule}{Options.MadmateCanSeeKillFlash.GetName()}: {Options.MadmateCanSeeKillFlash.GetTextString()}\n");
                    if (Options.MadmateCanSeeOtherVotes.GetBool())
                        sb.Append($"{rule}{Options.MadmateCanSeeOtherVotes.GetName()}: {Options.MadmateCanSeeOtherVotes.GetTextString()}\n");
                    if (Options.MadmateCanSeeDeathReason.GetBool())
                        sb.Append($"{rule}{Options.MadmateCanSeeDeathReason.GetName()}: {Options.MadmateCanSeeDeathReason.GetTextString()}\n");
                    if (Options.MadmateRevengePlayer.GetBool())
                    {
                        sb.Append($"{rule}{Options.MadmateRevengePlayer.GetName()}: {Options.MadmateRevengePlayer.GetTextString()}\n");
                        sb.Append($"┃ {rule}{Options.MadmateRevengeCanImpostor.GetName()}: {Options.MadmateRevengeCanImpostor.GetTextString()}\n");
                        sb.Append($"┃ {rule}{Options.MadmateRevengeMadmate.GetName()}: {Options.MadmateRevengeMadmate.GetTextString()}\n");
                        sb.Append($"┃ {rule}{Options.MadmateRevengeCrewmate.GetName()}: {Options.MadmateRevengeCrewmate.GetTextString()}\n");
                        sb.Append($"┃ {ruleFooter}{Options.MadmateRevengeNeutral.GetName()}: {Options.MadmateRevengeNeutral.GetTextString()}\n");
                    }
                    if (Options.MadCanSeeImpostor.GetBool())
                        sb.Append($"{rule}{Options.MadCanSeeImpostor.GetName()}: {Options.MadCanSeeImpostor.GetTextString()}\n");
                    sb.Append($"{rule}{Options.MadmateVentCooldown.GetName()}: {Options.MadmateVentCooldown.GetTextString()}\n");
                    sb.Append($"{rule}{Options.MadmateVentMaxTime.GetName()}: {Options.MadmateVentMaxTime.GetTextString()}\n");
                    sb.Append($"{rule}{Options.MadmateCanMovedByVent.GetName()}: {Options.MadmateCanMovedByVent.GetTextString()}\n");
                    sb.Append($"{ruleFooter}{Options.MadmateTell.GetName()}: {Options.MadmateTell.GetTextString()}\n");
                }
            }
            var temp = TemplateManager.GetTemplate($"{RoleInfo.RoleName}");
            if (temp != "")
            {
                builder.Append($"\n{temp}");
            }
            if (sb.ToString() != "")
            {
                builder.AppendFormat("<line-height=0.9pic><size={0}>\n{1}", "45%", sb.ToString().RemoveColorTags());
            }
            return builder.ToString();
        }
    }

    public const string FirstHeaderSize = "150%";
    public const string InfoSize = "90%";
    public const string BodySize = "57%";
    public const string BlankLineSize = "30%";
}
