// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Xunit;

// Several tests (HeadlessContentRootTests, HeadlessAtmosphereTests) temporarily redirect the process-wide
// Console.Out/Console.Error to assert on Program.Main's CLI output, and other tests (HeadlessSaveLoadTests,
// HandoffAndStagingTests, ...) write to Console.Out/Console.Error directly via HeadlessSession's own
// stderr telemetry. Console.Out/Error are shared mutable process state, so xUnit's default cross-class
// parallelism can interleave a redirect/restore window from one test with a plain Console.WriteLine from
// another, disposing the StringWriter a second thread is still writing into
// (ObjectDisposedException: "Cannot write to a closed TextWriter"). Disabling test parallelization
// removes that race; this suite runs fast enough that serial execution is not a practical cost.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
