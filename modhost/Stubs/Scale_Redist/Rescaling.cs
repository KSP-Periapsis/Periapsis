// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

// Plan 1648 (ADR-020): the interface library a part-rescaling mod ships for other mods to implement (the aerodynamics mod's wing and geometry modules
// implement it: modsigs, Scale_Redist 1.0.0.0, the names TweakScale.IRescalable, IRescalable`1, ScalingFactor, ScalingFactor/FactorSet and the members
// get_absolute, get_linear). Without the library those two module types do not load, so neither does any of the mod's wing aerodynamics. The corpus has
// no rescaling mod, so nothing calls OnRescale [C: no other corpus DLL references the library]. The remaining members are the library's public names
// as its documentation gives them [H].
namespace TweakScale
{
    /// <summary>A module told when its part is rescaled.</summary>
    public interface IRescalable
    {
        void OnRescale(ScalingFactor factor);
    }

    /// <summary>The same for a module of a given type.</summary>
    public interface IRescalable<T> : IRescalable
    {
    }

    /// <summary>A rescale: the factor against the part's original size and against its last size.</summary>
    public struct ScalingFactor
    {
        public ScalingFactor(float absolute, float relative, int index)
        {
            this.absolute = new FactorSet(absolute);
            this.relative = new FactorSet(relative);
            this.index = index;
        }

        public FactorSet absolute { get; }

        public FactorSet relative { get; }

        public int index { get; }

        /// <summary>A linear factor and its square and cube.</summary>
        public struct FactorSet
        {
            public FactorSet(float linear) => this.linear = linear;

            public float linear { get; }

            public float quadratic => linear * linear;

            public float cubic => linear * linear * linear;
        }
    }
}
