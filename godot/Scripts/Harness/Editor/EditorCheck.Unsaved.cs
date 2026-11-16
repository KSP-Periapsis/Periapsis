// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.GodotHead.Ui;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-unsaved</c> scenario (plan 1736): a part is placed in the assembly building and never saved, then a stock craft is picked from the Load window. The
/// editor must ask first (the unsaved-work question); Cancel keeps the part, Discard and load replaces the draft with the stock craft. A craft just loaded has nothing
/// unsaved and loads at once. Arguments as for <c>editor</c>. Writes <c>harness-editor-unsaved.json</c> and <c>editor-unsaved-warning.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The unsaved-work scenario (plan 1736, <c>EditorCheck.Unsaved.cs</c>).</summary>
    public const string UnsavedScenario = "editor-unsaved";

    private bool _unsavedMode;

    private const string UnsavedRootPart = "mk1pod_v2";

    private static void PressUnsavedButton(BaseButton? button) => button?.EmitSignal(BaseButton.SignalName.Pressed);

    private void AddUnsavedScript()
    {
        OpenAndWait(CraftFacility.Vab);
        string? stock = null;
        Do(() =>
        {
            Editor.Clear();
            Editor.Draft.PlaceRoot(UnsavedRootPart);
            Check(Editor.Draft.Entries.Count == 1, "the scenario must start with one part of unsaved work");
            Check(Editor.OpenConfirm is null, "no question is open before a load");
        });
        Add(() => _stepSeconds > 0.5);
        Do(() =>
        {
            Editor.OpenLoad();
            Check(Editor.OpenPicker is not null, "Load must open the craft picker");
            Editor.OpenPicker!.SelectTab(CraftSource.Install);
            stock = Editor.OpenPicker.VisibleNames.FirstOrDefault();
            Check(stock is not null, "the install must list a stock craft to load");
            _report["stockCraft"] = stock;
            Editor.OpenPicker.Pick(stock!);
        });
        Add(() => _stepSeconds > 0.5);
        Do(() =>
        {
            var question = Editor.OpenConfirm;
            _report["questionMessage"] = question?.Message ?? "";
            Check(question is not null, "a stock load over a never-saved craft must ask first");
            Check(Editor.Draft.Entries.Count == 1, "the unsaved part must still be in the draft while the question is open");
            Shot("editor-unsaved-warning.png");
        });
        Do(() => PressUnsavedButton(Editor.OpenConfirm?.CancelButton));
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Check(Editor.OpenConfirm is null, "Cancel must close the question");
            Check(Editor.Draft.Entries.Count == 1, "Cancel must keep the unsaved part");
        });
        Do(() =>
        {
            Editor.OpenLoad();
            Editor.OpenPicker!.SelectTab(CraftSource.Install);
            Editor.OpenPicker.Pick(stock!);
            Check(Editor.OpenConfirm is not null, "the second pick must ask again");
            PressUnsavedButton(Editor.OpenConfirm?.ConfirmButton);
        });
        Add(() => _stepSeconds > 0.8);
        Do(() =>
        {
            _report["entriesAfterConfirm"] = Editor.Draft.Entries.Count;
            Check(Editor.OpenConfirm is null, "Discard and load must close the question");
            Check(Editor.Draft.Entries.Count != 1 || Editor.Draft.Entries[0].PartName != UnsavedRootPart, "Discard and load must replace the unsaved part with the stock craft");
        });
        Do(() =>
        {
            Editor.OpenLoad();
            Editor.OpenPicker!.SelectTab(CraftSource.Install);
            Editor.OpenPicker.Pick(stock!);
            Check(Editor.OpenConfirm is null, "a craft just loaded has nothing unsaved and must load without asking");
        });
        Add(() => _stepSeconds > 0.5);
        Do(() => Check(Editor.OpenConfirm is null, "the picker of a loaded craft must not leave a question open"));
    }
}
