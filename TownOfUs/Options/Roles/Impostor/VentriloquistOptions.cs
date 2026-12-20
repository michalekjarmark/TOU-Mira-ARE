using MiraAPI.GameOptions;
using MiraAPI.GameOptions.Attributes;
using MiraAPI.GameOptions.OptionTypes;
using MiraAPI.Utilities;
using TownOfUs.Roles.Impostor;

namespace TownOfUs.Options.Roles.Impostor;

public sealed class VentriloquistOptions : AbstractRoleOptionGroup<VentriloquistRole>
{
    public override string GroupName => MiraLocaleManager.Get("TownOfUsMira.Role.Ventriloquist", "Ventriloquist");

    [ModdedNumberOption("TouOptionVentriloquistEavesdropCooldown", 1f, 60f, 2.5f, MiraNumberSuffixes.Seconds)]
    public float EavesdropCooldown { get; set; } = 20f;

    [ModdedNumberOption("TouOptionVentriloquistMaxEavesdrops", 0f, 15f, 1f, MiraNumberSuffixes.None, "0", true)]
    public float MaxEavesdrops { get; set; } = 0f;

    [ModdedNumberOption("TouOptionVentriloquistMessagesPerMeeting", 1f, 5f)]
    public float MessagesPerMeeting { get; set; } = 1f;

    /// <summary>Whether the voice also lets the Ventriloquist redirect that player's vote in the meeting.</summary>
    public ModdedEnumOption<VentriloquistVoteSteal> VoteSteal { get; } =
        new("TouOptionVentriloquistVoteSteal", VentriloquistVoteSteal.InsteadOfChat, string.Empty, null,
            ["TouOptionVentriloquistVoteStealOff", "TouOptionVentriloquistVoteStealInsteadOfChat",
                "TouOptionVentriloquistVoteStealWithChat"]);
}

public enum VentriloquistVoteSteal
{
    /// <summary>Only the chat.</summary>
    Off,

    /// <summary>In each meeting either a message or the vote, whichever is used first.</summary>
    InsteadOfChat,

    /// <summary>Both the chat and the vote.</summary>
    WithChat
}
