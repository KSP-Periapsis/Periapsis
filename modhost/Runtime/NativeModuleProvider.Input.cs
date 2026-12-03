// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.World;
using UnityEngine;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 2119 (slice 2): the player's keyboard and mouse reach the mods. The head forwards them (<see cref="Input"/>) while a person on EVA is the controlled
/// vessel and their stand-in part runs KIS's inventory (<see cref="InputClaim"/>); the stand-in <c>Input</c> and the game's key bindings then answer KIS's
/// <c>Update</c> paths (the inventory key, the grab, attach and re-dock keys, the slot hotkeys, the pointer's rotation keys). The claim also names KIS's keys
/// so the head can stand its own keys aside and the key-bindings screen can list them.
/// </summary>
public sealed partial class NativeModuleProvider
{
    /// <summary>The input lock KIS's placement pointer holds while it is up (<c>KISAddonPointer.LockUI</c>, IL string <c>KISpointer</c>).</summary>
    internal const string KisPointerLock = "KISpointer";

    /// <summary>The input lock KIS's pick-up holds while an item is dragged (<c>KISAddonPickup.HandlePickup</c>, IL string <c>KISpickup</c>).</summary>
    internal const string KisPickupLock = "KISpickup";

    private ExternalInputClaim? _kisClaimKeys;
    private string? _kisClaimKeysFor;
    private Part? _kisClaimRoot;

    /// <inheritdoc />
    public ExternalInputClaim? InputClaim()
    {
        if (_world is null || FlightGlobals.ActiveVessel is not { isEVA: true } vessel || vessel.rootPart is not { } root)
            return null;
        // Plan 2123: a mod's linking mode (KAS holds one input lock the whole time a link waits for a click) is a claim of its own: the pointer and the camera
        // reach the mod for the click, for a person with KIS or without. One dictionary lookup per frame; nothing else is read while no mod is linking.
        var linking = InputLockManager.GetControlLock(LinkingLock) != ControlTypes.None;
        if (linking)
        {
            ActivateLinkSources();
            if (_linkEscapeFrames > 0 && --_linkEscapeFrames == 0)
                CancelStuckLinking();
        }
        else
            _linkEscapeFrames = 0;
        // The search is over every part of every loaded vessel; the person's root part is looked up once and its answer kept while it is the root and the
        // part count is the same, so a person without KIS (or a game without it) is not searched for every frame.
        var hasKis = false;
        var hasKas = false;
        var wantsKis = ResolveWithCompanions("ModuleKISInventory") is not null;
        var wantsKas = ResolveWithCompanions("KASLinkTargetKerbal") is not null;
        if (wantsKis || wantsKas)
        {
            // Plan 2125: also when the person's module count changed (the head asks the first frame outside, before the stand-in's modules exist: a "no" kept for ever).
            if (!ReferenceEquals(_kisClaimRoot, root) || _kisClaimPartCount != _parts.Count || _kisClaimModules != root.Modules.Count)
            {
                _kisClaimModules = root.Modules.Count;
                _kisClaimHas = _parts.Any(p => ReferenceEquals(p.Host.Part, root) && p.Host.Modules.Any(m => m.Module.GetType().Name == "ModuleKISInventory"));
                _kasClaimHas = _parts.Any(p => ReferenceEquals(p.Host.Part, root) && p.Host.Modules.Any(m => m.Module.GetType().Name == "KASLinkTargetKerbal"));
                _kisClaimRoot = root;
                _kisClaimPartCount = _parts.Count;
            }
            hasKis = wantsKis && _kisClaimHas;
            hasKas = wantsKas && _kasClaimHas;
        }
        if (!hasKis && !hasKas && !linking)
            return null;
        IReadOnlyList<ExternalKeyUse> keys = Array.Empty<ExternalKeyUse>();
        if (hasKis || hasKas)
        {
            // The keys come from the settings files the modules were loaded from: the same for every kerbal, read once per install.
            if (_kisClaimKeys is null || _kisClaimKeysFor != _pluginGameData || _claimKeysKis != hasKis || _claimKeysKas != hasKas)
            {
                var uses = new List<ExternalKeyUse>();
                if (hasKis)
                    uses.AddRange(KisKeyUses(node => KisSettingsNode(_pluginGameData, node)));
                if (hasKas)
                    foreach (var use in KasKeyUses(node => ModSettingsNode(_pluginGameData, "KAS", node)))
                        if (!uses.Any(u => u.KeyName == use.KeyName))
                            uses.Add(use);
                _kisClaimKeys = new ExternalInputClaim(uses, false);
                _kisClaimKeysFor = _pluginGameData;
                _claimKeysKis = hasKis;
                _claimKeysKas = hasKas;
                // Plan 2125: the keys of KAS's person module reach its OnGUI as the engine's key events (it reads them there, not in an Update).
                _keyPassCodes = hasKas ? new HashSet<KeyCode>(KasKeyUses(node => ModSettingsNode(_pluginGameData, "KAS", node)).Select(u => UnityEngine.Input.KeyFromNeutral(u.KeyName))) : new HashSet<KeyCode>();
            }
            keys = _kisClaimKeys.Keys;
        }
        if (linking)
        {
            // Escape cancels the link (the mod reads the key's release), so the head's own Escape stands aside while it waits.
            var escape = UnityEngine.Input.KeyToNeutral(KeyCode.Escape);
            return new ExternalInputClaim(escape is not null && !keys.Any(k => k.KeyName == escape) ? keys.Append(new ExternalKeyUse("KAS", "Cancel linking", escape)).ToList() : keys, true);
        }
        if (_kisClaimKeys is null)
            return null;
        return hasKis && InputLockManager.GetControlLock(KisPointerLock) != ControlTypes.None ? _kisClaimKeys with { PointerRunning = true } : _kisClaimKeys;
    }

    /// <summary>
    /// A KAS source module that holds the linking lock reads the click and Escape in its <c>OnUpdate</c>, which the engine sends to an active part only. A source
    /// restored in its linking state by a load (the saved <c>persistedLinkState</c>), or whose part the host rebuilt (a vessel split by a placing), is not active:
    /// the lock then stood for ever, the head's own keys stood aside for it (the claim's pointer flag) and nothing could end it, not even Escape. Every part with a
    /// KAS link source is made active while the lock is held, so the mod can read its keys and cancel itself.
    /// </summary>
    private void ActivateLinkSources()
    {
        foreach (var p in _parts)
        {
            if (p.Host.Part.State == PartStates.ACTIVE)
                continue;
            foreach (var (module, _) in p.Host.Modules)
                if (module.GetType().Name.StartsWith("KASLinkSource", StringComparison.Ordinal))
                {
                    p.Host.Part.force_activate();
                    break;
                }
        }
    }

    private const int LinkEscapeGraceFrames = 4;
    private int _linkEscapeFrames;

    /// <summary>
    /// The player pressed Escape in a linking mode and the mod did not end it (a source restored in its linking state by a load does not read the key): the sources
    /// are told to cancel through their own <c>CancelLinking</c>, and a lock still held is dropped, so the head's keys are the player's again. A source that ended
    /// its mode itself never gets here.
    /// </summary>
    private void CancelStuckLinking()
    {
        foreach (var p in _parts)
            foreach (var (module, _) in p.Host.Modules)
                if (module.GetType().Name.StartsWith("KASLinkSource", StringComparison.Ordinal))
                {
                    var cancel = module.GetType().GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                        .FirstOrDefault(m => m.Name == "CancelLinking" && m.GetParameters().Length == 0);
                    if (cancel is not null)
                        _world?.Runtime.Guard(() => cancel.Invoke(module, null));
                }
        if (InputLockManager.GetControlLock(LinkingLock) != ControlTypes.None)
            InputLockManager.RemoveControlLock(LinkingLock);
    }

    /// <summary>A diagnostic: each KAS link source's part, its engine state and the module's own state fields (what keeps a linking lock up).</summary>
    public string KasLinkDiagnostic()
    {
        var lines = new List<string>();
        foreach (var p in _parts)
            foreach (var (module, _) in p.Host.Modules)
                if (module.GetType().Name.StartsWith("KASLinkSource", StringComparison.Ordinal))
                {
                    var t = module.GetType();
                    var fields = new List<string>();
                    for (var type = t; type is not null && type != typeof(object); type = type.BaseType)
                        foreach (var f in type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                            if (f.Name.Contains("tate", StringComparison.OrdinalIgnoreCase) || f.Name.Contains("inking", StringComparison.OrdinalIgnoreCase))
                                fields.Add(f.Name + "=" + f.GetValue(module));
                    lines.Add($"{p.PartId} part {p.Host.Part.State} enabled {module.enabled} {t.Name} [{string.Join(", ", fields)}]");
                }
        return string.Join(" | ", lines);
    }

    private bool _kasClaimHas, _claimKeysKis, _claimKeysKas;

    /// <summary>Plan 2125: the key codes whose press is delivered to the mods' OnGUI as a key event (KAS's pick-up and drop keys); empty without a person module that reads them.</summary>
    private HashSet<KeyCode> _keyPassCodes = new();

    /// <summary>
    /// Plan 2125: the keys of KAS's person module, from its settings file's <c>Winch</c> node (<c>pickupConnectorKey</c> and <c>dropConnectorKey</c>, one key
    /// each, the engine's key-event syntax: <c>&amp;</c> alt, <c>^</c> control, <c>#</c> shift before the key; the head's claim lists the key itself).
    /// A setting the file does not have is the original's default, Y.
    /// </summary>
    internal static IReadOnlyList<ExternalKeyUse> KasKeyUses(Func<string, IReadOnlyList<Periapsis.Data.Config.ConfigPair>?> settingsNode)
    {
        var winch = settingsNode("Winch");
        var uses = new List<ExternalKeyUse>();
        void Add(string action, string setting)
        {
            var text = winch?.FirstOrDefault(p => string.Equals(p.Key, setting, StringComparison.Ordinal))?.Value.Trim() ?? "Y";
            var key = text.TrimStart('&', '^', '#', '%');
            var neutral = UnityEngine.Input.KeyToNeutral(UnityEngine.Input.KeyFromName(key));
            if (neutral is not null && !uses.Any(u => u.KeyName == neutral))
                uses.Add(new ExternalKeyUse("KAS", action, neutral));
        }

        Add("Pick up the cable connector in reach", "pickupConnectorKey");
        Add("Drop the cable connector you carry", "dropConnectorKey");
        return uses;
    }

    /// <summary>A mod's settings file <c>GameData/&lt;folder&gt;/settings.cfg</c>: the pairs of the node named <paramref name="node"/> under its root node.</summary>
    internal static IReadOnlyList<Periapsis.Data.Config.ConfigPair>? ModSettingsNode(string pluginGameData, string folder, string node)
    {
        var path = Path.Combine(pluginGameData, folder, "settings.cfg");
        if (!File.Exists(path) || Periapsis.Data.Config.ConfigParser.Parse(File.ReadAllText(path)).File is not { } file)
            return null;
        return file.Nodes.FirstOrDefault()?.Nodes.FirstOrDefault(n => string.Equals(n.Name, node, StringComparison.Ordinal))?.Pairs.ToList();
    }

    /// <summary>The input lock a KAS source holds while it waits for the player to click a target (an IL string of its linking state).</summary>
    internal const string LinkingLock = "KASInteractiveJointUberLock";

    private bool _kisClaimHas;
    private int _kisClaimPartCount = -1, _kisClaimModules = -1;

    /// <inheritdoc />
    public IReadOnlyList<ExternalKeyUse> InputKeys()
    {
        var uses = new List<ExternalKeyUse>();
        if (ResolveWithCompanions("ModuleKISInventory") is not null)
            uses.AddRange(KisKeyUses(node => KisSettingsNode(_pluginGameData, node)));
        if (ResolveWithCompanions("KASLinkTargetKerbal") is not null)
            foreach (var use in KasKeyUses(node => ModSettingsNode(_pluginGameData, "KAS", node)))
                if (!uses.Any(u => u.KeyName == use.KeyName))
                    uses.Add(use);
        return uses;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> ScreenMessages(int most) => global::ScreenMessages.PeriapsisLiveTexts(most);

    /// <summary>
    /// The keys KIS reads for a kerbal on EVA, from the settings nodes it loads them from (<c>Global</c> for the slot hotkeys, <c>EvaInventory</c> for the
    /// backpack, hand and helmet keys, <c>EvaPickup</c> for the grab, attach and re-dock keys), as the neutral key names the head compares its own keys with. A key
    /// the file leaves empty (the helmet's) or names with something no key stands for is left out; a setting the file does not have is KIS's default.
    /// </summary>
    internal static IReadOnlyList<ExternalKeyUse> KisKeyUses(Func<string, IReadOnlyList<Periapsis.Data.Config.ConfigPair>?> settingsNode)
    {
        var uses = new List<ExternalKeyUse>();
        void Add(string action, string? engineName)
        {
            var neutral = UnityEngine.Input.KeyToNeutral(UnityEngine.Input.KeyFromName(engineName ?? ""));
            if (neutral is not null && !uses.Any(u => u.KeyName == neutral))
                uses.Add(new ExternalKeyUse("KIS", action, neutral));
        }

        string? Value(IReadOnlyList<Periapsis.Data.Config.ConfigPair>? node, string key, string fallback)
        {
            var pair = node?.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.Ordinal));
            return pair is null ? fallback : pair.Value.Trim();
        }

        var inventory = settingsNode("EvaInventory");
        var pickup = settingsNode("EvaPickup");
        Add("Open or close the backpack", Value(inventory, "inventoryKey", "tab"));
        Add("Use the item in the right hand", Value(inventory, "rightHandKey", "x"));
        Add("Take the helmet off or put it on", Value(inventory, "helmetKey", ""));
        Add("Grab a part (hold, then click a part)", Value(pickup, "grabKey", "g"));
        Add("Attach or detach a part (hold)", Value(pickup, "attachKey", "h"));
        Add("Re-dock (hold)", Value(pickup, "redockKey", "y"));
        var global = settingsNode("Global");
        if (!string.Equals(Value(global, "slotHotkeysEnabled", "true"), "false", StringComparison.OrdinalIgnoreCase))
        {
            // The file lists the slots it binds (1 to 8 in the install's: the backpack has eight); with none listed KIS binds the keys 1 to 9.
            var listed = global?.Any(p => p.Key.StartsWith("slotHotkey", StringComparison.Ordinal) && p.Key.Length == "slotHotkey".Length + 1) == true;
            for (var slot = 1; slot <= 9; slot++)
                if (listed)
                {
                    if (global!.Any(p => p.Key == "slotHotkey" + slot))
                        Add("Use the item in backpack slot " + slot, Value(global, "slotHotkey" + slot, ""));
                }
                else
                {
                    Add("Use the item in backpack slot " + slot, "Alpha" + slot);
                }
        }
        return uses;
    }

    private int _inputButtons;
    private HashSet<KeyCode> _heldKeyCodes = new();

    /// <summary>
    /// The pointer as the head gives it (pixels, origin top left) in the two conventions mods read: <c>Input.mousePosition</c> is the engine's (origin bottom
    /// left, y up); <c>Mouse.screenPos</c> is the game's own copy for the GUI, origin top left like a GUI rectangle [H: KSPDev's hint places itself at
    /// <c>Mouse.screenPos</c> as a GUI.Label rectangle and flips it against <c>Screen.height</c> as a top-left y; with a bottom-left value KIS's grab hint moved
    /// down as the pointer moved up]. Returns the bottom-left y.
    /// </summary>
    internal static float PublishPointer(double x, double topLeftY)
    {
        var pointerY = (float)(Screen.height - topLeftY);
        UnityEngine.Input.PeriapsisPointer = new Vector3((float)x, pointerY, 0f);
        Mouse.screenPos = new Vector2((float)x, (float)topLeftY);
        // Plan 2139: the engine's Event.current between passes carries this pointer (a hover test read from Update).
        Periapsis.ModHost.Native.Gui.GuiRecorder.PublishPointer((float)x, (float)topLeftY);
        return pointerY;
    }

    /// <summary>Plan 2125: one key-down pass of the mods' OnGUI for <paramref name="key"/>, the modifiers of <paramref name="held"/> set (the engine's own order: the key event, after the head's frame input).</summary>
    private void RunKeyPass(KeyCode key, IReadOnlyList<KeyCode> held)
    {
        using var installScope = new InstallFolderScope(_installRoot);
        var modifiers = EventModifiers.None;
        if (held.Contains(KeyCode.LeftControl) || held.Contains(KeyCode.RightControl))
            modifiers |= EventModifiers.Control;
        if (held.Contains(KeyCode.LeftShift) || held.Contains(KeyCode.RightShift))
            modifiers |= EventModifiers.Shift;
        if (held.Contains(KeyCode.LeftAlt) || held.Contains(KeyCode.RightAlt))
            modifiers |= EventModifiers.Alt;
        Periapsis.ModHost.Native.Gui.GuiRecorder.PassKey = key;
        Periapsis.ModHost.Native.Gui.GuiRecorder.PassModifiers = modifiers;
        try
        {
            RunGuiPass(EventType.KeyDown);
        }
        finally
        {
            Periapsis.ModHost.Native.Gui.GuiRecorder.PassKey = KeyCode.None;
            Periapsis.ModHost.Native.Gui.GuiRecorder.PassModifiers = EventModifiers.None;
        }
    }

    /// <inheritdoc />
    public void Input(ExternalKeyState state)
    {
        var codes = state.KeysDown.Select(UnityEngine.Input.KeyFromNeutral).ToList();
        UnityEngine.Input.PeriapsisKeys(codes);
        // Plan 2125: a press of a key the mod reads as a key event (KAS's pick-up and drop) is delivered to the OnGUI passes as the engine delivers it, once.
        var fresh = _keyPassCodes.Count == 0 ? null : codes.Where(k => _keyPassCodes.Contains(k) && !_heldKeyCodes.Contains(k)).ToList();
        // Escape released while a mod's linking mode holds its lock: the mod gets a few frames to end the mode itself (InputClaim counts them down), then it is ended for it.
        var escapeDown = codes.Contains(KeyCode.Escape);
        if (_heldKeyCodes.Contains(KeyCode.Escape) && !escapeDown && InputLockManager.GetControlLock(LinkingLock) != ControlTypes.None)
            _linkEscapeFrames = LinkEscapeGraceFrames;
        _heldKeyCodes = new HashSet<KeyCode>(codes);
        if (fresh is { Count: > 0 } && _world is not null)
            foreach (var key in fresh)
                RunKeyPass(key, codes);
        // The pointer first, so a button edge below reads where the press was. The head's origin is the top left, the engine's the bottom left.
        var pointerY = PublishPointer(state.MouseX, state.MouseY);
        _pointerTopLeft = (state.MouseX, state.MouseY, state.PointerOverUi);
        // Plan 2139: the mods read the physical buttons (a press over a window of the head's is still the engine's press for their Update).
        var pressed = PressedButtonsOf(state);
        // A click on a window of KIS's with a grabbed part in its placement pointer is the window's click, not the world's (see CarriedPartPressedOnWindow).
        if ((pressed & 1) != 0 && (_inputButtons & 1) == 0)
            CarriedPartPressedOnWindow(state.MouseX, state.MouseY);
        ApplyButtonEdges(_inputButtons, pressed, state.MouseX, pointerY);
        _inputButtons = pressed & 7;
        if (state.EditorKeys is { } editor)
            ApplyEditorKeys(editor);
    }

    /// <summary>
    /// Plan 2139: the button edges of one frame, from the buttons down before (<paramref name="was"/>) to the buttons down now (<paramref name="now"/>), at the
    /// pointer (<paramref name="x"/>, <paramref name="y"/> in the engine's bottom-left origin) for <c>Input.mousePosition</c>. Each button that changed goes to
    /// <c>Input.PeriapsisMouse</c>, which the mods' Update reads as <c>GetMouseButtonDown</c> or <c>GetMouseButtonUp</c>.
    /// </summary>
    internal static int PressedButtonsOf(ExternalKeyState state) => state.PressedMouseButtons ?? state.MouseButtons;

    /// <summary>Plan 2139: see <see cref="PressedButtonsOf"/>; the edges one frame's buttons make (<paramref name="x"/>, <paramref name="y"/> as given).</summary>
    internal static void ApplyButtonEdges(int was, int now, double x, double y)
    {
        for (var button = 0; button < 3; button++)
        {
            var down = (now & (1 << button)) != 0;
            var wasDown = (was & (1 << button)) != 0;
            if (down != wasDown)
                UnityEngine.Input.PeriapsisMouse(button, down, (float)x, (float)y);
        }
    }

    /// <summary>The game's editor rotation bindings take the player's keys (the names are the bindings' own).</summary>
    internal static void ApplyEditorKeys(IReadOnlyDictionary<string, string> editor)
    {
        void Set(KeyBinding binding, string name)
        {
            if (editor.TryGetValue(name, out var neutral) && UnityEngine.Input.KeyFromNeutral(neutral) is var code && code != KeyCode.None)
                binding.primary.code = code;
        }

        Set(GameSettings.Editor_pitchUp, "pitchUp");
        Set(GameSettings.Editor_pitchDown, "pitchDown");
        Set(GameSettings.Editor_yawLeft, "yawLeft");
        Set(GameSettings.Editor_yawRight, "yawRight");
        Set(GameSettings.Editor_rollLeft, "rollLeft");
        Set(GameSettings.Editor_rollRight, "rollRight");
        Set(GameSettings.Editor_resetRotation, "resetRotation");
        Set(GameSettings.Editor_toggleSymMethod, "toggleSymMethod");
    }
}
