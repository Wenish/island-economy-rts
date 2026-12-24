using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Client.UI.Panels;

namespace IslandEconomyRTS.Client.UI.Guide;

/// <summary>DD-118: the question at the start of a match. "Don't show this again" counts for both answers, Settings,
/// Gameplay switches the question back on.</summary>
public static class GuidePrompt
{
    /// <summary>Opens the question. <paramref name="start"/> runs on Start guide.</summary>
    public static ModalDialog Open(Action start)
    {
        var dialog = new ModalDialog("New here?", 520);
        dialog.Body.AddChild(Ui.Paragraph(
            "A short guide leads you from your first ship to a small town that pays for itself. It shows the next step on the right and points to what you need. " +
            "You can play freely the whole time, skip steps or stop it.", TextStyle.BodyMenu, UiTokens.Text2));
        var never = new CheckBoxRow("Don't show this again")
        {
            Name = "NeverAgain",
            Tip = new TooltipSpec("Don't show this again", "You can still start the guide in the match menu. Settings, Gameplay brings this question back."),
        };
        never.SizeFlagsHorizontal = Godot.Control.SizeFlags.ShrinkBegin;
        dialog.Body.AddChild(never);
        dialog.SetCancel("No thanks");
        dialog.SetPrimary("Start guide", () =>
        {
            dialog.Close();
            start();
        });
        dialog.Closed += () =>
        {
            if (!never.ButtonPressed) return;
            AppSettings.OfferGuide = false;
            if (!LaunchOptions.Automated) AppSettings.Save();
        };
        return dialog.Open();
    }
}
