// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Settings;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 2119 (slice 2): gives a loaded mod the player's keyboard and mouse. While <see cref="IExternalModuleProvider.InputClaim"/> is not null (a person on EVA
/// is controlled and KIS's modules run on them) each frame's keys and mouse go to <see cref="IExternalModuleProvider.Input"/>; the frame the claim ends one empty
/// state goes, so no key stays down in the mod. The keys are the physical ones (the neutral names of <see cref="KeyNameCatalog"/>, as the head's own bindings
/// read them), the mouse buttons are the world's only (<see cref="ExternalInputRules.WorldButtons"/>: a press over a window of ours or of a mod is that window's).
/// The head's own keys on the keys the claim names stand aside in <see cref="FlightInput"/> (<see cref="ExternalInputRules.Suppresses"/>).
/// Polled only while a claim is up, so a game without KIS, or a craft in control, pays nothing.
/// </summary>
public sealed class ExternalInputForwarder
{
    private static readonly (string Name, Key Key)[] PolledKeys = BuildKeys();

    private readonly ExternalInputRules.WorldButtons _buttons = new();
    private readonly List<string> _down = new();
    private KeyBindings? _editorFor;
    private IReadOnlyDictionary<string, string>? _editorKeys;

    /// <summary>True while states are being sent (the claim is up).</summary>
    public bool Sending { get; private set; }

    /// <summary>The last state sent, or null before any (the harness reads it).</summary>
    public ExternalKeyState? Last { get; private set; }

    /// <summary>
    /// A scripted frame in place of the keyboard and mouse (a harness run: no real key is pressed in a background window). The buttons it names go through the same
    /// world-button rule as real ones, with the pointer taken as over the world. Null for the player's own input.
    /// </summary>
    public Func<ExternalKeyState>? Script { get; set; }

    /// <summary>
    /// Sends this frame's state when <paramref name="claim"/> is not null, and the closing empty state on the frame it becomes null.
    /// <paramref name="blocked"/> is true while a window of the head has the keyboard (settings, a text field): nothing is held then, but the claim stays.
    /// </summary>
    public void Update(IExternalModuleProvider? provider, ExternalInputClaim? claim, KeyBindings bindings, Viewport? viewport, bool blocked)
    {
        if (provider is null)
            return;
        if (claim is null)
        {
            if (Sending)
            {
                Sending = false;
                _buttons.Reset();
                Last = ExternalKeyState.Empty;
                provider.Input(ExternalKeyState.Empty);
            }
            return;
        }
        Sending = true;
        ExternalKeyState state;
        if (blocked)
        {
            _buttons.Reset();
            state = ExternalKeyState.Empty;
        }
        else if (Script?.Invoke() is { } scripted)
        {
            // A scripted pointer over a window says so (PointerOverUi); the head's own hit test is not run for it.
            state = scripted with { MouseButtons = _buttons.Update(scripted.MouseButtons, overUi: scripted.PointerOverUi), PressedMouseButtons = scripted.MouseButtons, EditorKeys = EditorKeysOf(bindings) };
        }
        else
        {
            _down.Clear();
            foreach (var (name, key) in PolledKeys)
                if (Input.IsPhysicalKeyPressed(key))
                    _down.Add(name);
            var pointer = viewport?.GetMousePosition() ?? Vector2.Zero;
            var pressed = (Input.IsMouseButtonPressed(MouseButton.Left) ? 1 : 0) | (Input.IsMouseButtonPressed(MouseButton.Right) ? 2 : 0)
                | (Input.IsMouseButtonPressed(MouseButton.Middle) ? 4 : 0);
            var overUi = viewport?.GuiGetHoveredControl() is not null;
            // Plan 2139: the physical buttons go to the provider as they are; the world's mask is only what the world's own presses are.
            state = new ExternalKeyState(_down.ToArray(), pointer.X, pointer.Y, _buttons.Update(pressed, overUi), EditorKeysOf(bindings)) { PointerOverUi = overUi, PressedMouseButtons = pressed };
        }
        Last = state;
        provider.Input(state);
    }

    /// <summary>The last camera sent, or null before any (the harness reads it).</summary>
    public ExternalCameraState? LastCamera { get; private set; }

    /// <summary>
    /// Plan 2119 (slice 3): gives the mod the flight camera while a claim is up (after <see cref="Update"/> of the same frame): its place relative to the controlled
    /// vessel (the scene's origin, which <see cref="GodotFrames.SceneOrigin"/> may move), its two axes and field of view, in the sim's axes (the inverse of the map
    /// <see cref="GodotFrames"/> draws with). The mod works out the hover and answers its rays from it.
    /// </summary>
    public void SendCamera(IExternalModuleProvider? provider, ExternalInputClaim? claim, Camera3D? camera, Viewport? viewport)
    {
        if (provider is null || claim is null || camera is null || viewport is null || !GodotObject.IsInstanceValid(camera))
            return;
        var size = viewport.GetVisibleRect().Size;
        if (size.X < 1 || size.Y < 1)
            return;
        var transform = camera.GlobalTransform;
        var position = transform.Origin - GodotFrames.SceneOrigin;
        var forward = -transform.Basis.Z;
        var up = transform.Basis.Y;
        // Godot to the sim: the inverse of (x, y, z) to (x, z, -y).
        static (double, double, double) Sim(Vector3 v) => (v.X, -v.Z, v.Y);
        var fov = camera.Fov;
        // A camera that keeps its width has a horizontal field of view: the vertical one follows from the aspect.
        if (camera.KeepAspect == Camera3D.KeepAspectEnum.Width)
            fov = (float)(2.0 * System.Math.Atan(System.Math.Tan(fov * System.Math.PI / 360.0) * size.Y / size.X) * 180.0 / System.Math.PI);
        var state = new ExternalCameraState(Sim(position), Sim(forward), Sim(up), fov, (int)size.X, (int)size.Y);
        LastCamera = state;
        provider.SetCamera(state);
    }

    /// <summary>The bones of the person's figure a mod may hold something on (the alias table of KIS's settings names these); the head reports their poses.</summary>
    public static readonly string[] BoneNames = { "bn_r_mid_a01", "bn_l_mid_a01", "bn_r_elbow_a01", "bn_l_elbow_a01", "bn_jetpack01", "bn_helmet01", "bn_upperJaw01" };

    /// <summary>The turn from the figure's model axes (the head's holder) to the person's stand-in part's own axes in the provider: a quarter turn about X by -90 degrees ((x, y, z) to (x, z, -y)).</summary>
    public static readonly Quaternion PersonFrameFromFigure = new(Vector3.Right, -Mathf.Pi / 2f);

    /// <summary>The last bone poses sent, or empty before any (the harness reads them).</summary>
    public IReadOnlyList<ExternalBonePose> LastBones { get; private set; } = Array.Empty<ExternalBonePose>();

    /// <summary>
    /// Plan 2119 (slice 7): gives the mod the poses of the bones of the controlled person's figure while a claim is up, each in the part's own model axes (the figure's
    /// nodes read back through <see cref="GodotFrames.ToModelTrs"/> relative to the part's holder), so an item the mod holds on a bone follows the hand the player sees.
    /// Nothing is sent when the person is drawn by the project's stand-in figure (it has no bones): the mod keeps the bones' rest poses.
    /// </summary>
    public void SendBones(IExternalModuleProvider? provider, ExternalInputClaim? claim, CrewFigureActor? figure)
    {
        if (provider is null || claim is null || figure is null || !GodotObject.IsInstanceValid(figure) || figure.GetParent() is not Node3D holder || !figure.IsInsideTree())
            return;
        var inverse = holder.GlobalTransform.AffineInverse();
        var list = new List<ExternalBonePose>(BoneNames.Length);
        foreach (var name in BoneNames)
        {
            if (figure.NodeNamed(name) is not { } bone)
                continue;
            var (modelPosition, modelRotation, _) = GodotFrames.ToModelTrs(inverse * bone.GlobalTransform);
            // The person's part is posed in the provider with its own axes turned a quarter about X from the model axes the head draws the figure in (measured: the
            // provider's y is the head's z and its z the head's -y, the same for the whole turn of the part): the bone goes into the provider's axes by that turn.
            var position = PersonFrameFromFigure * modelPosition;
            // Plan 2136: the bone's frame (its own axes) in the person's part frame is the part-from-model turn times the bone's rotation in the model; it is no conjugation
            // (a conjugation turns the operator, and a held item composed with the bone's frame came out a quarter turn about the person's X from the figure's hand).
            var rotation = (PersonFrameFromFigure * modelRotation).Normalized();
            list.Add(new ExternalBonePose(name, (position.X, position.Y, position.Z), (rotation.X, rotation.Y, rotation.Z, rotation.W)));
        }
        if (list.Count == 0)
            return;
        LastBones = list;
        provider.SetBonePoses(list);
    }

    /// <summary>The player's keys of the editor rotation actions, by the game's binding names (cached while the bindings are the same object).</summary>
    private IReadOnlyDictionary<string, string> EditorKeysOf(KeyBindings bindings)
    {
        if (ReferenceEquals(_editorFor, bindings) && _editorKeys is not null)
            return _editorKeys;
        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        void Add(string binding, string actionId)
        {
            if (bindings.NameOf(actionId) is { } name)
                keys[binding] = name;
        }

        Add("pitchUp", "editor.rotate_x_positive");
        Add("pitchDown", "editor.rotate_x_negative");
        Add("yawRight", "editor.rotate_z_positive");
        Add("yawLeft", "editor.rotate_z_negative");
        Add("rollRight", "editor.rotate_y_positive");
        Add("rollLeft", "editor.rotate_y_negative");
        Add("toggleSymMethod", "editor.symmetry_toggle_method");
        _editorFor = bindings;
        _editorKeys = keys;
        return keys;
    }

    private static (string, Key)[] BuildKeys()
    {
        var list = new List<(string, Key)>();
        foreach (var name in KeyNameCatalog.All)
            if (KeyMap.ToGodot(name) is { } key)
                list.Add((name, key));
        return list.ToArray();
    }
}
