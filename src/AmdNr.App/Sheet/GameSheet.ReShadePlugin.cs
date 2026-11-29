// Before an OptiScaler install, a ReShade beside the game under a proxy name (Work.ReShadeToMove) is offered to
// OptiScaler: asked once per game, and the answer kept. What it does is Work.ReShadePlugin.cs.

using Avalonia.Controls;
using AmdNr.Core;

namespace AmdNr.App;

public partial class GameSheet
{
    /// <summary>The question, built apart so the render harness can capture it.</summary>
    public static (Window Window, Func<string?> Chosen) ReShadeQuestion(Window? owner, string from) =>
        ChoiceDialog.Build(owner, Ui.Text("Str.ReShadeMoveTitle"), Ui.Format("Str.ReShadeMoveBody", from), ReShadeOptions(from), [from], "move");

    private static (string, string, string)[] ReShadeOptions(string from) =>
    [
        ("move", Ui.Text("Str.ReShadeMoveYes"), Ui.Format("Str.ReShadeMoveYesBody", from)),
        ("keep", Ui.Text("Str.ReShadeMoveNo"), Ui.Text("Str.ReShadeMoveNoBody")),
    ];

    private async Task AskReShadeAsync(GameCard card)
    {
        if (!card.Entry.Preset.IsOptiScaler() || card.Entry.MoveReShade is not null
            || await Task.Run(() => Work.ReShadeToMove(TargetFor(card))) is not { } from) return;
        // Closed without an answer: asked again next time.
        if (await ChoiceDialog.ShowAsync(_shell, Ui.Text("Str.ReShadeMoveTitle"), Ui.Format("Str.ReShadeMoveBody", from),
                ReShadeOptions(from), [from], "move") is not { } answer) return;
        card.Entry.MoveReShade = answer == "move";
        Library.Save();
    }
}
