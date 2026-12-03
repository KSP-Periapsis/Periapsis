// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

// Plan 2109: the highlighting component the game puts on a part's model (the engine vendor's outline effect in the game's own assembly). KAS's loose
// cable connector adds one and switches its constant glow on and off (<c>KASInternalPhysicalConnector.SetHighlighting</c>); the missing type made the
// first state change out of the deployed state throw <c>TypeLoadException</c> and left the connector in its old state. Nothing is drawn: the head has
// no outline effect, so the calls only record that the glow is on [H].
namespace Highlighting
{
    /// <summary>The part highlight component; the glow state is kept, not drawn.</summary>
    public class Highlighter : MonoBehaviour
    {
        /// <summary>Whether a constant glow is on, and its colour (for a test).</summary>
        public bool ConstantlyOn { get; private set; }

        public Color ConstantColor { get; private set; }

        public void ConstantOn(Color color)
        {
            ConstantlyOn = true;
            ConstantColor = color;
        }

        public void ConstantOn(Color color, float time) => ConstantOn(color);

        public void ConstantOff() => ConstantlyOn = false;

        public void ConstantOff(float time) => ConstantOff();

        public void ReinitMaterials()
        {
        }
    }
}
