// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

// Plan 1627 (ADR-020): the engine's editor-only attributes the corpus's DLLs put on their types and fields (census: SCANsat.Unity, SystemHeat).
// They change nothing at run time; without them reading a type's attributes throws (SCANsat's UI components did).
namespace UnityEngine
{
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
    public sealed class AddComponentMenu : Attribute
    {
        public AddComponentMenu(string menuName)
            : this(menuName, 0)
        {
        }

        public AddComponentMenu(string menuName, int order)
        {
            componentMenu = menuName;
            componentOrder = order;
        }

        public string componentMenu { get; }

        public int componentOrder { get; }
    }

    [AttributeUsage(AttributeTargets.Class)]
    public sealed class ExecuteInEditMode : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Class)]
    public sealed class DisallowMultipleComponent : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Field, AllowMultiple = true)]
    public class SpaceAttribute : Attribute
    {
        public readonly float height;

        public SpaceAttribute()
            : this(8f)
        {
        }

        public SpaceAttribute(float height) => this.height = height;
    }

    /// <summary>Plan 2020: the tooltip a field shows in the inspector (a mod's config editor reads it by reflection to size its fields).</summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class TooltipAttribute : PropertyAttribute
    {
        public readonly string tooltip;

        public TooltipAttribute(string tooltip) => this.tooltip = tooltip;
    }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class TextAreaAttribute : Attribute
    {
        public readonly int minLines;
        public readonly int maxLines;

        public TextAreaAttribute()
            : this(3, 3)
        {
        }

        public TextAreaAttribute(int minLines, int maxLines)
        {
            this.minLines = minLines;
            this.maxLines = maxLines;
        }
    }
}

// Plan 1831: the engine's documentation attribute on overload parameters. A mod's aerodynamics loader reads every type's attributes to find its
// config classes; the corpus's DLLs carry this one, and without the type reading the attributes throws (FARAddonLoader.InitTask), so no FAR
// addon loaded and FARAeroStress.StressTemplates stayed empty [C: the TypeLoadException in the mod log, 421 exceptions before, see plan 1831].
namespace UnityEngine.Internal
{
    [AttributeUsage(AttributeTargets.All, AllowMultiple = false)]
    public sealed class ExcludeFromDocsAttribute : Attribute
    {
    }
}

// Plan 1831: the collections' markers on native-container structs and their members, read by the same type scan (one missing name stops the
// whole addon load, so the family is given at once).
namespace Unity.Collections.LowLevel.Unsafe
{
    [AttributeUsage(AttributeTargets.Struct)]
    public sealed class NativeContainerAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Struct)]
    public sealed class NativeContainerIsAtomicWriteOnlyAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Struct)]
    public sealed class NativeContainerIsReadOnlyAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Struct)]
    public sealed class NativeContainerNeedsThreadIndexAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Struct)]
    public sealed class NativeContainerSupportsMinMaxWriteRestrictionAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Struct)]
    public sealed class NativeContainerSupportsDeallocateOnJobCompletionAttribute : Attribute
    {
    }


    [AttributeUsage(AttributeTargets.Struct)]
    public sealed class NativeContainerSupportsDeferredConvertListToArrayAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Struct | AttributeTargets.Field)]
    public sealed class NativeDisableContainerSafetyRestrictionAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Struct | AttributeTargets.Field)]
    public sealed class NativeDisableParallelForRestrictionAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Struct | AttributeTargets.Field)]
    public sealed class NativeDisableUnsafePtrRestrictionAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class NativeSetThreadIndexAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Struct | AttributeTargets.Field)]
    public sealed class NativeSetClassTypeToNullOnScheduleAttribute : Attribute
    {
    }
}

// Plan 1831: the job system's marker on a job's producer type (Unity.Jobs.LowLevel.Unsafe), read by the same type scan.
namespace Unity.Jobs.LowLevel.Unsafe
{
    [AttributeUsage(AttributeTargets.Struct)]
    public sealed class JobProducerTypeAttribute : Attribute
    {
    }
}

namespace Unity.Collections
{
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Parameter | AttributeTargets.Property)]
    public sealed class ReadOnlyAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Parameter | AttributeTargets.Property)]
    public sealed class WriteOnlyAttribute : Attribute
    {
    }
}
