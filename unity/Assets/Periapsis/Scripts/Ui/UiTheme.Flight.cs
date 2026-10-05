using UnityEngine;

namespace Periapsis.UnityIntegration.Ui
{
    /// <summary>
    /// Flight HUD semantic colours (plan 073c).
    /// </summary>
    public static partial class UiTheme
    {
        /// <summary>Stability hold mode button background, idle (not selected). [H] our choice.</summary>
        public static readonly Color StabilityHoldIdle = new Color(0.25f, 0.25f, 0.25f, 1f);

        /// <summary>Hohmann transfer panel result description (accent colour for the transfer Δv). [H] our choice.</summary>
        public static readonly Color HohmannResultDelta = new Color(1f, 0.6f, 0.4f, 1f);

        /// <summary>Δv handle colour: prograde axis. [H] our choice.</summary>
        public static readonly Color DeltaVPrograde = new Color(0.35f, 0.8f, 1f, 1f);

        /// <summary>Δv handle colour: normal axis. [H] our choice.</summary>
        public static readonly Color DeltaVNormal = new Color(0.75f, 0.5f, 1f, 1f);

        /// <summary>Δv handle colour: radial axis. [H] our choice.</summary>
        public static readonly Color DeltaVRadial = new Color(1f, 0.8f, 0.3f, 1f);
    }
}
