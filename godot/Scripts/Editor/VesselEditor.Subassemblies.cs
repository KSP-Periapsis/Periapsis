// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Parts;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Craft;

namespace Periapsis.GodotHead;

/// <summary>
/// The editor's subassemblies (plan 751): save the part under the selection, with everything attached beneath it, as a named subassembly (the "Save as subassembly" row of the part window and the strip's button), list
/// them in the parts list's Subassemblies category (one list for both buildings), delete one after a question, and pick one up to attach it like a part. The files and their rules are the shared
/// <see cref="SubassemblyLibrary"/> and <see cref="EditorSubassembly"/>; this is the window, the picture and the wiring.
/// </summary>
public sealed partial class VesselEditor
{
    /// <summary>The active game's <c>Subassemblies</c> folder (beside <c>Ships</c>), or null with no game; set by the host.</summary>
    public Func<string?>? SubassembliesDirectory { get; init; }

    private SubassemblyDialog? _subDialog;
    private string? _subPreviewPath;

    /// <summary>The "Save as subassembly" window while it is open, or null.</summary>
    public SubassemblyDialog? OpenSubassemblyDialog => _subDialog;

    private string? SubassembliesFolder() => SubassembliesDirectory?.Invoke();

    private void WireSubassemblies()
    {
        _cataloguePanel.SubassemblySource = () => SubassembliesFolder() is { } folder ? SubassemblyLibrary.List(folder, _catalogue) : Array.Empty<SubassemblyInfo>();
        _cataloguePanel.SubassemblyBlocked = SubassemblyLockReason;
        _cataloguePanel.ShowSubassemblyCost = () => FundsSession?.Invoke() is { FundsActive: true };
        _cataloguePanel.SubassemblyPicked += info => PickSubassembly(info);
        _cataloguePanel.BlockedSubassemblyPressed += (info, why) => Note(info.Name + ": " + why);
        _cataloguePanel.SubassemblyDeleteRequested += RequestDeleteSubassembly;
    }

    /// <summary>In a game that gates parts, the line saying which part of the subassembly is not unlocked (the message of a locked part), or null.</summary>
    private string? SubassemblyLockReason(SubassemblyInfo info)
    {
        if (Availability?.Invoke() is not { Gated: true } availability || info.PartNames is not { } names)
            return null;
        foreach (var name in names)
        {
            if (_catalogue.TryGet(name, out var def) && def is not null && availability.LockOf(def) is { } partLock)
                return DisplayName(def) + " is locked. " + partLock.Words;
        }
        return null;
    }

    /// <summary>
    /// Picks a subassembly up: reads its file into a branch, and puts its root part in hand with the rest drawn as one ghost; it attaches by the root part's nodes. False, with a note, when it cannot be
    /// attached (a part the catalogue lacks, a part not unlocked, a file that does not read).
    /// </summary>
    public bool PickSubassembly(SubassemblyInfo info)
    {
        var blocked = info.Problem ?? SubassemblyLockReason(info);
        if (blocked is not null)
        {
            Note(info.Name + ": " + blocked);
            return false;
        }
        var branch = EditorSubassembly.Instantiate(info.Path, _catalogue, out var problem);
        if (branch is null)
        {
            Note("Subassembly " + info.Name + ": " + problem);
            return false;
        }
        if (!_placement.PickSubassembly(branch))
        {
            Note("Subassembly " + info.Name + ": its first part is not in this game's catalogue.");
            return false;
        }
        return true;
    }

    // ---- save --------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Opens the "Save as subassembly" window for the part <paramref name="entryId"/> (null: the part the offset gizmo has selected) and what hangs beneath it. A note says what to do when no part is chosen or there is no game.
    /// </summary>
    public bool RequestSaveSubassembly(string? entryId = null)
    {
        if (_subDialog is not null || _confirm is not null || _picker is not null || _flagPicker is not null)
            return false;
        entryId ??= _gizmo.Selected;
        if (entryId is null || !_draft.TryGetEntry(entryId, out var entry))
        {
            Note("Choose the part to save first: right-click it and press Save as subassembly, or select it with the Move or Rotate tool.");
            return false;
        }
        if (SubassembliesFolder() is not { } folder)
        {
            Note("Nothing saved: no game is active, so there is no Subassemblies folder to write to.");
            return false;
        }
        _placement.Cancel();
        _partWindows.CloseAll();
        var count = EditorSubassembly.PartCount(_draft, entryId);
        var title = _models.Definition(entry.PartName) is { } definition ? DisplayName(definition) : entry.PartName;
        var info = $"{count} part{(count == 1 ? "" : "s")}: {title} and everything attached beneath it. Only this side of a symmetry set is saved.";
        _subDialog = new SubassemblyDialog(info, title, name => SubassemblyLibrary.Exists(folder, name));
        _subDialog.Saved += (name, description) => SaveSubassembly(entryId, name, description, folder);
        _subDialog.Cancelled += CloseSubassemblyDialog;
        _modal.AddChild(_subDialog);
        SetWindowOpen(true);
        // The picture the tile will show: only the branch's own parts; the window shows it once it is written.
        var indices = BranchIndices(entryId);
        _subPreviewPath = Path.Combine(Path.GetTempPath(), "periapsis-subassembly-preview-" + System.Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".png");
        try
        {
            if (File.Exists(_subPreviewPath))
                File.Delete(_subPreviewPath);
        }
        catch (IOException)
        {
        }
        RequestPicture(_subPreviewPath, indices);
        return true;
    }

    private List<int> BranchIndices(string entryId) => IndicesOf(_draft.ExtractBranch(entryId).Entries.Select(e => e.EntryId).ToList());

    private bool _subPictureWanted;

    private void TickSubassemblyPreview()
    {
        // The picture of a subassembly just saved is written a few frames later: the tile shows it once it is there.
        if (_subPictureWanted && ThumbnailCapture.Pending == 0)
        {
            _subPictureWanted = false;
            _cataloguePanel.RefreshSubassemblies();
        }
        if (_subPreviewPath is null || _subDialog is null || ThumbnailCapture.Pending > 0)
            return;
        _subDialog.SetPreview(ThumbnailCapture.Load(_subPreviewPath));
        _subPreviewPath = null;
    }

    private void SaveSubassembly(string entryId, string name, string description, string folder)
    {
        try
        {
            var path = SubassemblyLibrary.Save(_draft, entryId, _catalogue, name, description, folder);
            RequestPicture(SubassemblyLibrary.PicturePathFor(path), BranchIndices(entryId));
            CloseSubassemblyDialog();
            _cataloguePanel.RefreshSubassemblies();
            _subPictureWanted = true;
            Note($"Saved subassembly {name}");
            GD.Print($"[Periapsis.Godot] editor saved subassembly {path}");
        }
        catch (Exception ex)
        {
            Note("Saving the subassembly failed: " + ex.Message);
            GD.PushWarning($"[Periapsis.Godot] editor subassembly save failed: {ex}");
        }
    }

    private void CloseSubassemblyDialog()
    {
        if (_subDialog is null)
            return;
        _modal.RemoveChild(_subDialog);
        _subDialog.QueueFree();
        _subDialog = null;
        _subPreviewPath = null;
        SetWindowOpen(false);
    }

    // ---- delete ------------------------------------------------------------------------------------------------------------------

    /// <summary>Asks before it deletes a subassembly's file and picture (and nothing else).</summary>
    public void RequestDeleteSubassembly(SubassemblyInfo info)
    {
        if (_confirm is not null || _subDialog is not null)
            return;
        _placement.Cancel();
        _confirm = new ConfirmDialog("Delete the subassembly?", $"\"{info.Name}\" and its picture are deleted from this game. Craft that used it are not changed.", "Delete");
        _confirm.Confirmed += () =>
        {
            CloseConfirm();
            try
            {
                SubassemblyLibrary.Delete(info.Path);
                Note($"Deleted subassembly {info.Name}");
            }
            catch (Exception ex)
            {
                Note("Deleting the subassembly failed: " + ex.Message);
            }
            _cataloguePanel.RefreshSubassemblies();
        };
        _confirm.Cancelled += CloseConfirm;
        _modal.AddChild(_confirm);
        SetWindowOpen(true);
    }
}
