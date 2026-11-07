// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Presentation.Mods;

namespace Periapsis.GodotHead;

public sealed partial class ScienceCheck
{
    /// <summary>Plan 1532: what a science script of a mod head (<c>mods/&lt;ModName&gt;/Head</c>, found by <see cref="ModHeads"/>) sees of this run, in engine-neutral terms.</summary>
    private sealed class ModScienceHost : IModScienceHost
    {
        private readonly ScienceCheck _check;

        public ModScienceHost(ScienceCheck check) => _check = check;

        public DemoFreePlaySession Session => _check._session;

        public void Check(string name, bool ok, string detail) => _check.Check(name, ok, detail);

        public void Shot(string name) => _check.Shot(name);

        public string FirstPart(int vessel, string startsWith) => _check.FirstPart(vessel, startsWith);

        public IModPartWindowView? OpenWindow(int vessel, string part) => _check.OpenWindow(vessel, part) is { } window ? new WindowView(window) : null;

        public void Press(IModButtonView? button) => ScienceCheck.Press((button as ButtonView)?.Button);

        public IModScienceDialogView Dialog => new DialogView(_check.Dialog);

        private sealed class ButtonView : IModButtonView
        {
            public ButtonView(Button button) => Button = button;

            public Button Button { get; }

            public bool Disabled => Button.Disabled;

            public string Text => Button.Text;
        }

        private sealed class WindowView : IModPartWindowView
        {
            private readonly PartWindow _window;

            public WindowView(PartWindow window) => _window = window;

            public IModButtonView? ButtonFor(string actionId) => _window.ButtonFor(actionId) is { } button ? new ButtonView(button) : null;

            public IReadOnlyList<string> ButtonIds => _window.ButtonIds;
        }

        private sealed class DialogView : IModScienceDialogView
        {
            private readonly ScienceDialog _dialog;

            public DialogView(ScienceDialog dialog) => _dialog = dialog;

            public bool IsOpen => _dialog.IsOpen;

            public IReadOnlyList<string> ResultTexts => _dialog.ResultTexts;

            public bool HasButton(string id) => _dialog.ButtonFor(id) is not null;
        }
    }
}
