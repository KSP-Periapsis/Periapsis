// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Updates;

namespace Periapsis.GodotHead.Updates;

/// <summary>
/// The <c>update</c> scenario (plan 718): the self-updater end to end against a fake release server on localhost, with no install, no game and no real network. It never touches the
/// player's install, settings or data: every path is the harness's own.
/// <para>The run is given <c>-update-api http://127.0.0.1:PORT</c> (the fake server listens there), <c>-update-token &lt;token&gt;</c>, <c>-update-current 2026.01.01.1</c> (the version it pretends to
/// be), <c>-update-install &lt;dir&gt;</c> (a fake install folder, made by the scenario), <c>-updates-root &lt;dir&gt;</c>, <c>-game-settings &lt;file&gt;</c> (a fresh one) and <c>-out</c>.</para>
/// <para>Steps: the stable channel offers the stable release and the request carries the bearer token on the API host (the archive's redirect to the storage host carries none); the dev channel
/// offers the pre-release; No on the question records it, says Settings, and a check that finds nothing newer does not ask again while a newer one does; the start-up throttle and the opt-out
/// make no request; Yes downloads, verifies and stages (the request file, the staged tree, the archive gone); the swap run in this process replaces the fake install and keeps one backup, and
/// Restore brings the old build back; a wrong checksum is refused and leaves the install byte-identical; an unreachable server is a quiet failed check at start and a reason for Check now; the
/// Settings page lists the version, the channel, the Update and Restore buttons. Writes <c>harness-update.json</c> and <c>update-*.png</c>. Exit 1 on a failed check.</para>
/// </summary>
public sealed partial class UpdateCheck : Node
{
    public const string Scenario = "update";

    private const string StableVersion = "2026.02.01.1";
    private const string DevVersion = "2026.03.01.1";
    private const string NewerDevVersion = "2026.04.01.1";
    private const double Timeout = 240.0;

    private readonly List<Func<bool>> _steps = new();
    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private readonly List<string> _offersSeen = new();
    private BootFlow _flow = null!;
    private UpdateService _service = null!;
    private FakeServer _server = null!;
    private string _outDir = "";
    private string _work = "";
    private string _install = "";
    private string _token = "";
    private UpdateDialog? _dialog;
    private Control? _holder;
    private string _installDigest = "";
    private int _index;
    private int _frames;
    private double _seconds;
    private double _stepSeconds;
    private bool _stepStarted;
    private bool _done;
    private int _requestsBefore;

    public static UpdateCheck? Create(BootFlow flow, string[] args)
    {
        if (flow.UpdateService is not { } service || !service.Environment.Scripted || service.Environment.InstallUnit is null || !service.Environment.ChecksAllowed)
        {
            GD.PushError("-harness update needs -update-api http://127.0.0.1:PORT, -update-install <dir>, -updates-root <dir>, -update-current 2026.01.01.1, -game-settings <file> (and -update-token <token>).");
            return null;
        }
        var outDir = flow.ReadArg("-out") ?? OS.GetUserDataDir();
        Directory.CreateDirectory(outDir);
        var check = new UpdateCheck
        {
            _flow = flow, _service = service, _outDir = outDir, _install = service.Environment.InstallUnit,
            _token = service.Environment.Token ?? "", _work = Path.Combine(outDir, "update-work-" + Guid.NewGuid().ToString("N").Substring(0, 8)),
        };
        Directory.CreateDirectory(check._work);
        check._server = new FakeServer(new Uri(service.Environment.ApiBase).Port, service.Environment.Platform, check._work);
        check.BuildSteps();
        return check;
    }

    public override void _Ready()
    {
        _service.OfferFound += offer => _offersSeen.Add(offer.Version.ToString());
        _holder = new Control { Name = "UpdateHolder" };
        _holder.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var layer = new CanvasLayer { Layer = 20 };
        layer.AddChild(_holder);
        AddChild(layer);
    }

    public override void _ExitTree() => _server.Dispose();

    public override void _Process(double delta)
    {
        if (_done)
            return;
        _frames++;
        _seconds += delta;
        _stepSeconds += delta;
        try
        {
            if (_seconds > Timeout)
            {
                _failures.Add($"the scenario timed out at step {_index}");
                Finish();
                return;
            }
            if (_index >= _steps.Count)
            {
                Finish();
                return;
            }
            if (_steps[_index]())
            {
                _index++;
                _frames = 0;
                _stepSeconds = 0;
                _stepStarted = false;
            }
        }
        catch (Exception ex)
        {
            _failures.Add($"step {_index} threw {ex.GetType().Name}: {ex.Message}");
            Finish();
        }
    }

    private void Do(Action action) => _steps.Add(() =>
    {
        action();
        return true;
    });

    private void DoThenWait(Action action, int frames) => _steps.Add(() =>
    {
        if (!_stepStarted)
        {
            _stepStarted = true;
            action();
            return false;
        }
        return _frames >= frames;
    });

    private void WaitUntil(Func<bool> ready, double timeoutSeconds, string what) => _steps.Add(() =>
    {
        if (ready())
            return true;
        if (_stepSeconds > timeoutSeconds)
        {
            _failures.Add("timed out waiting for " + what);
            return true;
        }
        return false;
    });

    private void Check(bool ok, string what)
    {
        if (!ok)
            _failures.Add(what);
    }

    private void Shot(string name) => _flow.SaveShot(Path.Combine(_outDir, name));

    private void BuildSteps()
    {
        // 0. The fake install and the server (the install holds the version the run pretends to be).
        Do(() =>
        {
            FakeBuild.Make(_install, "2026.01.01.1", _service.Environment.Platform, withManifest: false);
            _server.Releases = new[] { ("v" + StableVersion, false), ("v" + DevVersion, true), ("v2026.01.01.1", false) };
            _server.Start();
            _installDigest = FakeBuild.Digest(_install);
            Check(_service.Updatable, "the pretended version must be updatable");
            Check(_service.CanInstall, "the fake install folder must be replaceable");
            Check(_service.Phase == UpdatePhase.Idle, "the service starts idle");
            _report["token"] = _token.Length > 0 ? "set" : "none";
        });

        // 1. Stable channel: the stable release, the bearer token on the API host.
        Do(() => _service.Check(manual: true));
        WaitUntil(() => _service.Phase == UpdatePhase.Idle && _service.Offer is not null, 20, "the stable offer");
        Do(() =>
        {
            Check(_service.Offer!.Version.ToString() == StableVersion, $"stable offers {StableVersion}, got {_service.Offer.Version}");
            Check(!_service.Offer.Prerelease, "the stable offer is not a pre-release");
            var api = _server.Requests.FirstOrDefault(r => r.Path.EndsWith("/releases", StringComparison.Ordinal));
            Check(api is not null && api.Authorization == "Bearer " + _token, "the releases request must carry the bearer token, got '" + api?.Authorization + "'");
            Check(_server.Requests.All(r => !r.Path.StartsWith("/storage/", StringComparison.Ordinal) || r.Authorization == ""), "the storage host must not get the token");
            _report["stableOffer"] = _service.Offer.Version.ToString();
        });

        // 2. Dev channel: the pre-release.
        Do(() => _flow.Settings.SetUpdates(_flow.Settings.Updates.WithDevChannel(true)));
        Do(() => _service.Check(manual: true));
        WaitUntil(() => _service.Phase == UpdatePhase.Idle && _service.Offer?.Version.ToString() == DevVersion, 20, "the dev offer");
        Do(() =>
        {
            Check(_service.Offer!.Prerelease, "the dev offer is a pre-release");
            _report["devOffer"] = _service.Offer.Version.ToString();
        });

        // 3. The question: No records the version, says Settings; the picture.
        DoThenWait(() =>
        {
            _dialog = new UpdateDialog(_service, _service.Offer!, _service.Environment.CurrentVersion);
            _holder!.AddChild(_dialog);
        }, 4);
        Do(() =>
        {
            Check(_dialog!.YesButton is { Visible: true } && _dialog.NoButton is { Visible: true }, "the question has a Yes and a No");
            Check(_dialog.StatusText.Contains(DevVersion, StringComparison.Ordinal), "the question names the version");
            Shot("update-question.png");
            _dialog.NoButton!.EmitSignal(BaseButton.SignalName.Pressed);
        });
        DoThenWait(() =>
        {
            Check(_dialog!.StatusText.Contains("Settings", StringComparison.Ordinal), "No must tell the player they can update from Settings, got '" + _dialog.StatusText + "'");
            Check(_flow.Settings.Updates.DeclinedVersion == DevVersion, "No records the version as declined");
            Check(_service.OfferDeclined, "the offer is now declined");
            Shot("update-declined.png");
            _dialog.QueueFree();
        }, 3);

        // 4. Not asked again for the same version; asked for a newer one. The throttle and the opt-out make no request.
        Do(() =>
        {
            _offersSeen.Clear();
            _requestsBefore = _server.Requests.Count;
            _flow.Settings.SetUpdates(_flow.Settings.Updates.WithLastCheck(DateTime.UtcNow));
            _service.OnMenuShown(null);
            Check(_server.Requests.Count == _requestsBefore, "a check made minutes ago is not repeated at start");
            _service.Check(manual: false);
        });
        WaitUntil(() => _service.Phase == UpdatePhase.Idle && _server.Requests.Count > _requestsBefore, 20, "the repeated check");
        DoThenWait(() => Check(_offersSeen.Count == 0, "a declined version must not be offered again, got " + string.Join(",", _offersSeen)), 4);
        Do(() =>
        {
            _server.Releases = new[] { ("v" + NewerDevVersion, true), ("v" + DevVersion, true), ("v" + StableVersion, false) };
            _service.Check(manual: false);
        });
        WaitUntil(() => _offersSeen.Count > 0, 20, "the newer version's offer");
        Do(() =>
        {
            Check(_offersSeen.Count == 1 && _offersSeen[0] == NewerDevVersion, "a newer version is offered again: " + string.Join(",", _offersSeen));
            _report["askedAgainForNewer"] = _offersSeen.Count == 1;
            _flow.Settings.SetUpdates(_flow.Settings.Updates.WithCheckAtStart(false));
            _requestsBefore = _server.Requests.Count;
            Check(!_flow.Settings.Updates.CheckDue(DateTime.UtcNow.AddDays(30)), "an opted-out player is never due a check");
            _service.OnMenuShown(null);
            Check(_server.Requests.Count == _requestsBefore, "an opted-out player makes no request at start");
            _flow.Settings.SetUpdates(_flow.Settings.Updates.WithCheckAtStart(true));
        });

        // 5. Yes: download, checksum, unpack, check; the request is written.
        Do(() => _service.BeginInstall());
        WaitUntil(() => _service.Phase is UpdatePhase.Idle or UpdatePhase.Failed && _service.LastRequest is not null, 60, "the staged update");
        Do(() =>
        {
            var request = _service.LastRequest!;
            Check(_service.Phase == UpdatePhase.Idle, "the install did not fail: " + _service.Message);
            Check(request.ToVersion == NewerDevVersion && request.FromVersion == "2026.01.01.1", $"the request names {request.FromVersion} to {request.ToVersion}");
            Check(File.Exists(Path.Combine(_service.Environment.UpdatesRoot, UpdateApplyRequest.FileName)), "the request file is written");
            Check(Directory.Exists(request.NewUnit) && UpdateInstaller.FindExecutable(request.NewUnit, _service.Environment.Platform) is not null, "the staged build has its program");
            Check(!Directory.EnumerateFiles(Path.GetDirectoryName(request.NewUnit.TrimEnd(Path.DirectorySeparatorChar))!, "periapsis-*", SearchOption.TopDirectoryOnly).Any(), "the downloaded archive is deleted after unpacking");
            Check(FakeBuild.Digest(_install) == _installDigest, "staging must not touch the install");
            _report["staged"] = request.NewUnit.Replace(_work, "<work>");
        });

        // 6. The swap, run here (the harness stands in for the apply-mode process): the install is the new build, one backup is kept.
        Do(() =>
        {
            var request = _service.LastRequest!;
            request.ParentPid = 0;
            var result = UpdateApplier.Apply(request, _ => null);
            Check(result.Result == UpdateResult.Ok, "the swap must succeed: " + result.Message);
            Check(FakeBuild.Label(_install) == NewerDevVersion, "the install holds the new build, got " + FakeBuild.Label(_install));
            Check(_service.PreviousVersion == "2026.01.01.1", "one previous build is kept, got " + _service.PreviousVersion);
            Check(UpdateResult.Load(_service.Environment.UpdatesRoot)?.Result == UpdateResult.Ok, "last-update.json says ok");
            _report["swapped"] = FakeBuild.Label(_install);
        });

        // 7. The Settings page, and Restore brings the old build back.
        DoThenWait(() =>
        {
            var page = new SettingsGeneralPage(_flow.Settings, "", null);
            var panel = new PanelContainer { Name = "SettingsHolder", Position = new Vector2(40, 20) };
            panel.AddChild(page);
            _holder!.AddChild(panel);
        }, 6);
        Do(() =>
        {
            var page = _holder!.GetNode<PanelContainer>("SettingsHolder").GetChild<SettingsGeneralPage>(0);
            Check(page.ChannelPicker is { Selected: 1 }, "the channel picker shows Dev");
            Check(page.UpdateCheckBox is { ButtonPressed: true }, "the check-at-start box is on");
            Check(page.UpdateButton is { Visible: true } && page.UpdateButton.Text.Contains(NewerDevVersion, StringComparison.Ordinal), "the Update button shows while a newer version is known");
            Check(page.RestoreButton is { Visible: true } && page.RestoreButton.Text.Contains("2026.01.01.1", StringComparison.Ordinal), "the Restore button names the kept build");
            Check(page.CheckNowButton is { Visible: true }, "Check now exists");
            page.GetParent().Reparent(_holder);
            Shot("update-settings.png");
            _holder.GetNode("SettingsHolder").QueueFree();
            _service.RestorePrevious();
        });
        WaitUntil(() => _service.Phase == UpdatePhase.Idle && _service.LastRequest is { Restore: true }, 60, "the restore request");
        Do(() =>
        {
            var request = _service.LastRequest!;
            request.ParentPid = 0;
            request.FromVersion = NewerDevVersion; // the game that asked is the new build in a real run; this process still pretends to be the old one
            var result = UpdateApplier.Apply(request, _ => null);
            Check(result.Result == UpdateResult.Ok, "the restore must succeed: " + result.Message);
            Check(FakeBuild.Label(_install) == "2026.01.01.1", "the install is the old build again, got " + FakeBuild.Label(_install));
            Check(_service.PreviousVersion == NewerDevVersion, "the replaced build is kept as the previous one, got " + _service.PreviousVersion);
            _installDigest = FakeBuild.Digest(_install);
        });

        // 8. A wrong checksum is refused; the install is untouched.
        Do(() =>
        {
            _server.BadChecksum = true;
            _service.BeginInstall();
        });
        WaitUntil(() => _service.Phase == UpdatePhase.Failed, 60, "the refused download");
        Do(() =>
        {
            Check(_service.Message.Contains("damaged", StringComparison.OrdinalIgnoreCase), "the refusal says the download is damaged, got '" + _service.Message + "'");
            Check(FakeBuild.Digest(_install) == _installDigest, "a refused download leaves the install byte-identical");
            _report["badChecksum"] = _service.Message;
            _server.BadChecksum = false;
        });

        // 9. The server gone: a quiet failed check at start, a reason for Check now.
        Do(() =>
        {
            _server.Stop();
            _service.Check(manual: false);
        });
        WaitUntil(() => _service.Phase == UpdatePhase.Idle || _service.Phase == UpdatePhase.Failed, 20, "the offline check");
        Do(() =>
        {
            Check(_service.Message.Length == 0 || !_service.MessageIsError, "an offline check at start says nothing");
            _service.Check(manual: true);
        });
        WaitUntil(() => _service.MessageIsError && _service.Phase == UpdatePhase.Idle, 20, "the reason for a failed Check now");
        Do(() =>
        {
            Check(_service.Message.Contains("Could not reach", StringComparison.Ordinal), "Check now names the problem, got '" + _service.Message + "'");
            _report["offline"] = _service.Message;
        });
    }

    private void Finish()
    {
        if (_done)
            return;
        _done = true;
        _report["failures"] = _failures;
        _report["passed"] = _failures.Count == 0;
        File.WriteAllText(Path.Combine(_outDir, "harness-update.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        foreach (var failure in _failures)
            GD.PushError("[Periapsis.Godot] update scenario: " + failure);
        GD.Print("[Periapsis.Godot] update scenario " + (_failures.Count == 0 ? "passed" : "FAILED: " + _failures.Count + " problem(s)"));
        _server.Dispose();
        GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }

    // ---- fake builds and archives ------------------------------------------------------------------------------------------------------

    private static class FakeBuild
    {
        /// <summary>A fake install unit of the platform holding a program and a library that both say <paramref name="label"/>.</summary>
        public static void Make(string unit, string label, UpdatePlatform platform, bool withManifest)
        {
            if (Directory.Exists(unit))
                Directory.Delete(unit, recursive: true);
            Directory.CreateDirectory(Path.Combine(unit, "data"));
            File.WriteAllText(Path.Combine(unit, "data", "label.txt"), label);
            var exe = platform == UpdatePlatform.MacOS
                ? Path.Combine(unit, "Contents", "MacOS", "Periapsis")
                : Path.Combine(unit, UpdatePlatforms.MainExecutable(platform));
            Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
            File.WriteAllText(exe, "program " + label);
            if (withManifest && platform != UpdatePlatform.MacOS)
                WriteManifest(unit, label, platform);
        }

        public static void WriteManifest(string dir, string label, UpdatePlatform platform) =>
            File.WriteAllText(Path.Combine(dir, UpdateManifest.FileName), "{\"version\":\"" + label + "\",\"platform\":\"" + UpdatePlatforms.ManifestName(platform) + "\"}");

        public static string Label(string unit) => File.ReadAllText(Path.Combine(unit, "data", "label.txt"));

        /// <summary>A hash over every file's relative path and bytes, so "byte-identical" is one comparison.</summary>
        public static string Digest(string dir)
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            var sb = new StringBuilder();
            foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
                sb.Append(Path.GetRelativePath(dir, file)).Append(':').Append(Convert.ToHexString(sha.ComputeHash(File.ReadAllBytes(file)))).Append(';');
            return sb.ToString();
        }

        /// <summary>The release archive of the platform for a build of <paramref name="label"/>, with the manifest at its root, written to <paramref name="archivePath"/>.</summary>
        public static void MakeArchive(string label, UpdatePlatform platform, string archivePath, string scratch)
        {
            var tree = Path.Combine(scratch, "tree-" + label);
            if (Directory.Exists(tree))
                Directory.Delete(tree, recursive: true);
            if (platform == UpdatePlatform.MacOS)
            {
                Make(Path.Combine(tree, "Periapsis.app"), label, platform, withManifest: false);
                WriteManifest(tree, label, platform);
            }
            else
            {
                Make(tree, label, platform, withManifest: true);
            }
            if (File.Exists(archivePath))
                File.Delete(archivePath);
            switch (platform)
            {
                case UpdatePlatform.Windows:
                    ZipFile.CreateFromDirectory(tree, archivePath);
                    break;
                case UpdatePlatform.Linux:
                    using (var file = File.Create(archivePath))
                    using (var gzip = new GZipStream(file, CompressionLevel.Fastest))
                        System.Formats.Tar.TarFile.CreateFromDirectory(tree, gzip, includeBaseDirectory: false);
                    break;
                default:
                    UpdateInstaller.RunTool("ditto", new[] { "-c", "-k", tree, archivePath });
                    break;
            }
        }
    }

    // ---- the fake release server -------------------------------------------------------------------------------------------------------

    private sealed record Seen(string Path, string Authorization);

    private sealed class FakeServer : IDisposable
    {
        private readonly int _port;
        private readonly UpdatePlatform _platform;
        private readonly string _scratch;
        private readonly object _lock = new();
        private readonly List<Seen> _requests = new();
        private HttpListener? _listener;
        private Thread? _thread;

        public FakeServer(int port, UpdatePlatform platform, string scratch)
        {
            _port = port;
            _platform = platform;
            _scratch = scratch;
        }

        public (string Tag, bool Prerelease)[] Releases { get; set; } = Array.Empty<(string, bool)>();

        public bool BadChecksum { get; set; }

        public IReadOnlyList<Seen> Requests
        {
            get
            {
                lock (_lock)
                    return _requests.ToList();
            }
        }

        public void Start()
        {
            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://127.0.0.1:{_port}/");
            _listener.Start();
            _thread = new Thread(Loop) { IsBackground = true, Name = "FakeReleaseServer" };
            _thread.Start();
        }

        public void Stop()
        {
            try
            {
                _listener?.Stop();
                _listener?.Close();
            }
            catch (ObjectDisposedException)
            {
            }
            _listener = null;
        }

        public void Dispose() => Stop();

        private void Loop()
        {
            while (_listener is { IsListening: true } listener)
            {
                HttpListenerContext context;
                try
                {
                    context = listener.GetContext();
                }
                catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
                {
                    return;
                }
                try
                {
                    Handle(context);
                }
                catch (Exception ex)
                {
                    GD.PushWarning("[Periapsis.Godot] fake release server: " + ex.Message);
                    context.Response.StatusCode = 500;
                    context.Response.Close();
                }
            }
        }

        private void Handle(HttpListenerContext context)
        {
            var path = context.Request.Url!.AbsolutePath;
            lock (_lock)
                _requests.Add(new Seen(path, context.Request.Headers["Authorization"] ?? ""));
            var response = context.Response;
            if (path.EndsWith("/releases", StringComparison.Ordinal))
            {
                Write(response, 200, "application/json", Encoding.UTF8.GetBytes(ReleasesJson()));
            }
            else if (path.StartsWith("/assets/", StringComparison.Ordinal) && path.EndsWith("/SHA256SUMS", StringComparison.Ordinal))
            {
                var tag = path.Split('/')[2];
                var archive = ArchiveName(tag);
                var file = BuildArchive(tag);
                var hash = BadChecksum ? new string('0', 64) : Periapsis.Sim.Updates.Checksums.Sha256Hex(file);
                Write(response, 200, "text/plain", Encoding.UTF8.GetBytes(hash + "  " + archive + "\n"));
            }
            else if (path.StartsWith("/assets/", StringComparison.Ordinal))
            {
                response.StatusCode = 302;
                response.RedirectLocation = $"http://127.0.0.1:{_port}/storage/{path.Substring("/assets/".Length)}";
                response.Close();
            }
            else if (path.StartsWith("/storage/", StringComparison.Ordinal))
            {
                var tag = path.Split('/')[2];
                Write(response, 200, "application/octet-stream", File.ReadAllBytes(BuildArchive(tag)));
            }
            else
            {
                Write(response, 404, "text/plain", Encoding.UTF8.GetBytes("not found"));
            }
        }

        private string ArchiveName(string tag) => "periapsis-" + tag.TrimStart('v') + UpdatePlatforms.AssetSuffix(_platform);

        private string BuildArchive(string tag)
        {
            var path = Path.Combine(_scratch, ArchiveName(tag));
            lock (_lock)
            {
                if (!File.Exists(path))
                    FakeBuild.MakeArchive(tag.TrimStart('v'), _platform, path, _scratch);
            }
            return path;
        }

        private string ReleasesJson()
        {
            var releases = Releases.Select(r => new
            {
                tag_name = r.Tag, name = "Periapsis " + r.Tag, draft = false, prerelease = r.Prerelease, body = "## What's Changed\n* A change in " + r.Tag,
                html_url = "https://example.test/releases/" + r.Tag,
                assets = new object[]
                {
                    new { name = ArchiveName(r.Tag), url = $"http://127.0.0.1:{_port}/assets/{r.Tag}/{ArchiveName(r.Tag)}", size = new FileInfo(BuildArchive(r.Tag)).Length },
                    new { name = "SHA256SUMS", url = $"http://127.0.0.1:{_port}/assets/{r.Tag}/SHA256SUMS", size = 80 },
                },
            });
            return JsonSerializer.Serialize(releases);
        }

        private static void Write(HttpListenerResponse response, int status, string type, byte[] body)
        {
            response.StatusCode = status;
            response.ContentType = type;
            response.ContentLength64 = body.Length;
            response.OutputStream.Write(body, 0, body.Length);
            response.Close();
        }
    }
}
