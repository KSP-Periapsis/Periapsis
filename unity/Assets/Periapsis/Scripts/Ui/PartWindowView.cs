// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Periapsis.UnityIntegration.Ui
{
    /// <summary>A resource row: read-only bar in flight, slider in the editor.</summary>
    public struct PartWindowResource
    {
        public string Name;
        public double Amount;
        public double MaxAmount;
        /// <summary>Non-null makes the row a slider; gets the new amount.</summary>
        public Action<double> SetAmount;
    }

    /// <summary>
    /// The deploy toggle: one button naming what a click will do ("Deploy panel", "Retract panel"),
    /// with progress while it moves; the state itself is visible on the part (owner, 2026-10-08).
    /// </summary>
    public struct PartWindowDeploy
    {
        public bool Extended;
        /// <summary>Button text, e.g. "Deploy panel", "Retract panel (extending 40%)".</summary>
        public string Label;
        public bool Enabled;
        public string DisabledReason;
        public Action Toggle;
    }

    /// <summary>The thrust-limit slider (0–1).</summary>
    public struct PartWindowThrust
    {
        public double Limit;
        public Action<double> Set;
    }

    /// <summary>A plain action button.</summary>
    public struct PartWindowAction
    {
        public string Id;
        public string Label;
        public bool Enabled;
        public string DisabledReason;
        public Action Invoke;
    }

    /// <summary>
    /// What a part window shows, independent of where the values come from. Flight fills it from
    /// the live session, the editor from the draft's launch settings; <see cref="PartWindowView"/>
    /// draws both the same way so the two windows cannot drift apart.
    /// </summary>
    public sealed class PartWindowModel
    {
        public PartWindowDeploy? Deploy;
        public readonly List<PartWindowResource> Resources = new List<PartWindowResource>();
        public PartWindowThrust? Thrust;
        /// <summary>Read-only lines (key, text): temperature, engine, parachute.</summary>
        public readonly List<KeyValuePair<string, string>> Info = new List<KeyValuePair<string, string>>();
        public readonly List<string> Crew = new List<string>();
        public readonly List<PartWindowAction> Actions = new List<PartWindowAction>();
        /// <summary>Dim footnote, e.g. the symmetry note.</summary>
        public string Note;
    }

    /// <summary>
    /// Builds and updates part-window content from a <see cref="PartWindowModel"/>, from kit widgets
    /// only. <see cref="Build"/> lays out the rows; <see cref="Update"/> rewrites values in place when
    /// <see cref="StructureKey"/> is unchanged (rebuilding at a refresh rate flickers and eats clicks).
    /// </summary>
    public static class PartWindowView
    {
        /// <summary>Identifies the row layout; equal keys mean <see cref="Update"/> is enough.</summary>
        public static string StructureKey(PartWindowModel m)
        {
            var sb = new StringBuilder();
            if (m.Deploy.HasValue) sb.Append("dep|");
            foreach (var r in m.Resources) sb.Append("R:").Append(r.Name).Append(r.SetAmount != null ? ":e" : "").Append('|');
            if (m.Thrust.HasValue) sb.Append("thr|");
            foreach (var i in m.Info) sb.Append("I:").Append(i.Key).Append('|');
            foreach (var c in m.Crew) sb.Append("C:").Append(c).Append('|');
            foreach (var a in m.Actions)
                sb.Append("A:").Append(a.Id).Append(':').Append(a.Label).Append(':').Append(a.Enabled)
                    .Append(':').Append(a.DisabledReason).Append('|');
            sb.Append("N:").Append(m.Note);
            return sb.ToString();
        }

        public static void Build(Transform content, PartWindowModel m)
        {
            if (m.Deploy.HasValue)
            {
                Header(content, "DeployHeader", "Deploy");
                var d = m.Deploy.Value;
                var row = UiKit.ButtonRow(content, "DeployButtons");
                var btn = UiKit.Button(row, "DeployToggle", DeployText(d));
                var toggle = d.Toggle;
                btn.onClick.AddListener(() => toggle?.Invoke());
                PaintDeploy(btn, d);
            }

            if (m.Resources.Count > 0)
            {
                Divider(content, "ResDivider");
                Header(content, "ResHeader", "Resources");
                foreach (var r in m.Resources)
                {
                    var res = r;
                    var frac = res.MaxAmount > 0 ? (float)(res.Amount / res.MaxAmount) : 0f;
                    if (res.SetAmount != null)
                        UiKit.Slider(content, "Res_" + res.Name, frac,
                            f => ResourceText(res.Name, f * res.MaxAmount, res.MaxAmount),
                            f => res.SetAmount(Math.Round(f * res.MaxAmount, 4)));
                    else
                        UiKit.Bar(content, "Res_" + res.Name, frac,
                            ResourceText(res.Name, res.Amount, res.MaxAmount), UiTheme.BarFill);
                }
            }

            if (m.Thrust.HasValue)
            {
                Divider(content, "ThrustDivider");
                var t = m.Thrust.Value;
                var set = t.Set;
                UiKit.Label(content, "ThrustLabel", "Thrust limit",
                    UiTheme.FontBody, UiTheme.Text, TextAlignmentOptions.MidlineLeft);
                UiKit.Slider(content, "ThrustSlider", (float)t.Limit, PercentText, f => set?.Invoke(Math.Round(f, 2)));
            }

            if (m.Info.Count > 0)
            {
                Divider(content, "InfoDivider");
                foreach (var i in m.Info)
                    UiKit.Label(content, i.Key, i.Value, UiTheme.FontBody, UiTheme.Text, TextAlignmentOptions.MidlineLeft);
            }

            if (m.Crew.Count > 0)
            {
                Divider(content, "CrewDivider");
                Header(content, "CrewHeader", "Crew");
                foreach (var c in m.Crew)
                    UiKit.Label(content, "Crew_" + c, c, UiTheme.FontBody, UiTheme.Text, TextAlignmentOptions.MidlineLeft);
            }

            if (m.Actions.Count > 0)
            {
                Divider(content, "ActionDivider");
                Header(content, "ActionsHeader", "Actions");
                foreach (var a in m.Actions)
                {
                    var btn = UiKit.Button(content, "Act_" + a.Id,
                        a.Enabled ? a.Label : a.Label + " (" + a.DisabledReason + ")");
                    btn.interactable = a.Enabled;
                    var invoke = a.Invoke;
                    if (a.Enabled) btn.onClick.AddListener(() => invoke?.Invoke());
                }
            }

            if (!string.IsNullOrEmpty(m.Note))
            {
                Divider(content, "NoteDivider");
                UiKit.Label(content, "Note", m.Note, UiTheme.FontSmall, UiTheme.TextDim, TextAlignmentOptions.MidlineLeft);
            }
        }

        /// <summary>Rewrite values in place. Call only when <see cref="StructureKey"/> is unchanged.</summary>
        public static void Update(Transform content, PartWindowModel m)
        {
            if (m.Deploy.HasValue)
            {
                var btnT = content.Find("DeployButtons/DeployToggle");
                var btn = btnT != null ? btnT.GetComponent<Button>() : null;
                if (btn != null)
                {
                    SetText(btnT, DeployText(m.Deploy.Value));
                    PaintDeploy(btn, m.Deploy.Value);
                    // Rebind every refresh: the click must run the CURRENT action. The listener added
                    // at build time kept the first one (Deploy), so a second click did nothing until
                    // the window was reopened (owner, 2026-10-08).
                    var toggle = m.Deploy.Value.Toggle;
                    btn.onClick.RemoveAllListeners();
                    btn.onClick.AddListener(() => toggle?.Invoke());
                }
            }
            foreach (var r in m.Resources)
            {
                var row = content.Find("Res_" + r.Name);
                if (row == null) continue;
                var frac = r.MaxAmount > 0 ? (float)(r.Amount / r.MaxAmount) : 0f;
                var slider = row.GetComponent<Slider>();
                if (slider != null) UiKit.SetSliderValue(slider, frac, ResourceText(r.Name, r.Amount, r.MaxAmount));
                else UiKit.SetBar(row, frac, ResourceText(r.Name, r.Amount, r.MaxAmount));
            }
            if (m.Thrust.HasValue)
            {
                var row = content.Find("ThrustSlider");
                var slider = row != null ? row.GetComponent<Slider>() : null;
                if (slider != null) UiKit.SetSliderValue(slider, (float)m.Thrust.Value.Limit, PercentText((float)m.Thrust.Value.Limit));
            }
            foreach (var i in m.Info)
            {
                var row = content.Find(i.Key);
                var tmp = row != null ? row.GetComponent<TextMeshProUGUI>() : null;
                if (tmp != null && tmp.text != i.Value) tmp.text = i.Value;
            }
        }

        // The texts are the shared rules (plan 268), so the flight window, the editor window and the Godot head say the same.
        private static string DeployText(PartWindowDeploy d) =>
            new Periapsis.Sim.Presentation.PartWindowDeployRow(d.Extended, d.Label, d.Enabled, d.DisabledReason, null).Text;

        private static void PaintDeploy(Button btn, PartWindowDeploy d)
        {
            btn.interactable = d.Enabled;
            var img = btn.GetComponent<Image>();
            if (img != null) img.color = d.Extended ? UiTheme.AccentOn : Color.white;
        }

        private static void SetText(Transform buttonT, string text)
        {
            var tmp = buttonT.GetComponentInChildren<TextMeshProUGUI>();
            if (tmp != null && tmp.text != text) tmp.text = text;
        }

        private static string ResourceText(string name, double amount, double max) =>
            Periapsis.Sim.Presentation.PartWindowModel.ResourceText(name, amount, max);

        private static string PercentText(float f) => Periapsis.Sim.Presentation.PartWindowModel.PercentText(f);

        private static void Header(Transform content, string name, string text) =>
            UiKit.Label(content, name, text, UiTheme.FontSmall, UiTheme.TextDim, TextAlignmentOptions.MidlineLeft);

        private static void Divider(Transform content, string name)
        {
            if (content.childCount > 0) UiKit.Divider(content, name);
        }
    }
}
