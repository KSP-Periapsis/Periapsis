// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Text;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;
using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 295: the runtime emissive glow of one part. The shared <see cref="PartGlow"/> rule gives the colour each driven model object's emissive
    /// material shows (engines glow with throttle, nose cones and intakes with heat); this presenter writes it into the object's renderer through a
    /// <see cref="MaterialPropertyBlock"/>, so the shared materials are untouched and one engine of a cluster glowing does not light its neighbours.
    /// The install's part shaders take <c>_EmissiveColor</c> (the property the clips animate), the Standard fallback <c>_EmissionColor</c>; a
    /// renderer whose materials have neither is left alone. The colour is written at rest too (black), because a few stock materials author a white
    /// emissive colour that the clip starts from black.
    /// </summary>
    public sealed class PartGlowPresenter : MonoBehaviour
    {
        private static readonly int EmissiveColorId = Shader.PropertyToID("_EmissiveColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private sealed class Slot
        {
            public Renderer Renderer;
            public int PropertyId;
            public readonly List<(PartGlow.Channel Channel, PartGlow.Target Target)> Sources = new List<(PartGlow.Channel, PartGlow.Target)>();
            public Color Applied = new Color(-1, -1, -1, 1);
        }

        private PartGlow _glow;
        private readonly List<Slot> _slots = new List<Slot>();
        private MaterialPropertyBlock _block;
        private bool _solid;

        /// <summary>The part instance this presenter belongs to (the glow state is carried across a rebuild by it).</summary>
        public string PartInstanceId { get; private set; }

        /// <summary>The shared rule instance (positions, channels).</summary>
        public PartGlow Glow => _glow;

        /// <summary>Targets the clips name that resolved to no object of the clone.</summary>
        public int UnresolvedTargets { get; private set; }

        /// <summary>Targets that resolved to an object without a renderer that has an emissive property.</summary>
        public int UnrenderedTargets { get; private set; }

        /// <summary>
        /// Attaches the glow to a part clone, or returns null when the part has no emissive glow animation or none of its targets has a renderer to colour.
        /// </summary>
        public static PartGlowPresenter Attach(GameObject clone, PartDefinition definition, ModelExtract model, string partInstanceId, IReadOnlyList<double> carriedPositions)
        {
            if (clone == null || definition == null || model == null)
                return null;
            var glow = PartGlow.Create(definition, model.Animations);
            if (glow == null)
                return null;
            var tree = new TransformTree();
            var presenter = clone.GetComponent<PartGlowPresenter>();
            if (presenter == null)
                presenter = clone.AddComponent<PartGlowPresenter>();
            presenter._glow = glow;
            presenter.PartInstanceId = partInstanceId;
            presenter._solid = ExhaustRules.StyleOf(definition) == PlumeStyle.Solid;
            presenter._slots.Clear();
            presenter.UnresolvedTargets = 0;
            presenter.UnrenderedTargets = 0;
            var bySlot = new Dictionary<Renderer, Slot>();
            foreach (var channel in glow.Channels)
            {
                var owner = ClipTargets.ResolveOwner(tree, clone.transform, channel.OwnerPath);
                foreach (var target in channel.Targets)
                {
                    var node = ClipTargets.ResolveCurveTarget(tree, clone.transform, owner, target.Path);
                    if (node == null)
                    {
                        presenter.UnresolvedTargets++;
                        continue;
                    }
                    var renderer = node.GetComponent<Renderer>();
                    var propertyId = renderer == null ? 0 : EmissiveIdOf(renderer);
                    if (renderer == null || propertyId == 0)
                    {
                        presenter.UnrenderedTargets++;
                        continue;
                    }
                    if (!bySlot.TryGetValue(renderer, out var slot))
                    {
                        slot = new Slot { Renderer = renderer, PropertyId = propertyId };
                        bySlot[renderer] = slot;
                        presenter._slots.Add(slot);
                    }
                    slot.Sources.Add((channel, target));
                }
            }
            if (presenter._slots.Count == 0)
            {
                Destroy(presenter);
                return null;
            }
            if (carriedPositions != null)
                glow.Restore(carriedPositions);
            return presenter;
        }

        private static int EmissiveIdOf(Renderer renderer)
        {
            foreach (var material in renderer.sharedMaterials)
            {
                if (material == null) continue;
                if (material.HasProperty(EmissiveColorId)) return EmissiveColorId;
                if (material.HasProperty(EmissionColorId)) return EmissionColorId;
            }
            return 0;
        }

        /// <summary>Advances the shared rule and writes each driven renderer's emissive colour (only when it changed).</summary>
        public void Apply(double deltaSeconds, bool engineRunning, double throttle, double heatRatio)
        {
            if (_glow == null)
                return;
            // A solid motor burns at full thrust whatever the throttle says; the others follow it.
            var thrust = !engineRunning ? 0.0 : _solid ? 1.0 : throttle;
            _glow.Step(deltaSeconds, new GlowInputs(engineRunning, thrust, heatRatio));
            if (_block == null) _block = new MaterialPropertyBlock();
            foreach (var slot in _slots)
            {
                if (slot.Renderer == null) continue;
                float r = 0f, g = 0f, b = 0f;
                foreach (var source in slot.Sources)
                {
                    var c = source.Channel.ColorOf(source.Target);
                    r += c.R; g += c.G; b += c.B;
                }
                var color = new Color(Mathf.Min(r, 1f), Mathf.Min(g, 1f), Mathf.Min(b, 1f), 1f);
                if (color == slot.Applied) continue;
                slot.Applied = color;
                slot.Renderer.GetPropertyBlock(_block);
                _block.SetColor(slot.PropertyId, color);
                slot.Renderer.SetPropertyBlock(_block);
            }
        }

        /// <summary>Harness: one line per channel and per driven renderer.</summary>
        public string Describe()
        {
            var sb = new StringBuilder();
            if (_glow == null) return "no glow";
            for (var c = 0; c < _glow.Channels.Count; c++)
            {
                var channel = _glow.Channels[c];
                sb.AppendFormat("  clip {0} {1} speed {2} position {3:F5}\n", channel.Spec.ClipName, channel.Spec.Kind, channel.Spec.ResponseSpeed, channel.Position);
            }
            foreach (var slot in _slots)
            {
                var read = Color.black;
                if (slot.Renderer != null)
                {
                    var block = new MaterialPropertyBlock();
                    slot.Renderer.GetPropertyBlock(block);
                    read = block.GetColor(slot.PropertyId);
                }
                sb.AppendFormat("  renderer {0} property {1} emission ({2:F4}, {3:F4}, {4:F4}) written ({5:F4}, {6:F4}, {7:F4})\n",
                    slot.Renderer != null ? slot.Renderer.name : "(gone)", slot.PropertyId == EmissiveColorId ? "_EmissiveColor" : "_EmissionColor",
                    read.r, read.g, read.b, slot.Applied.r, slot.Applied.g, slot.Applied.b);
            }
            return sb.ToString();
        }

        /// <summary>The shared resolution rule (<see cref="ClipTargets"/>) over Unity transforms.</summary>
        private readonly struct TransformTree : IClipTree<Transform>
        {
            public string NameOf(Transform node) => node.name;
            public int ChildCount(Transform node) => node.childCount;
            public Transform ChildAt(Transform node, int index) => node.GetChild(index);
        }
    }
}
