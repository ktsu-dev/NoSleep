// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.NoSleep.Test;

using System;
using System.IO;
using System.Runtime.Versioning;
using ktsu.NoSleep.Platforms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

/// <summary>
/// <c>gnome-session-inhibit</c> on <c>PATH</c> is not enough to keep the display lit: on KDE, XFCE or a headless
/// box with <c>gnome-session-bin</c> installed, nothing owns <c>org.gnome.SessionManager</c> and the helper exits at
/// once (ktsu-dev/NoSleep#63).
/// </summary>
[TestClass]
[SupportedOSPlatform("linux")]
public class LinuxSleepBlockerDisplayTests
{
	[TestMethod]
	public void Acquire_WithDisplay_WhenOnlyTheGnomeDisplayHoldFails_KeepsTheLogindLock()
	{
		if (!OperatingSystem.IsLinux())
		{
			Assert.Inconclusive("LinuxSleepBlocker only runs on Linux.");
			return;
		}

		string root = Directory.CreateTempSubdirectory("nosleep-linux-").FullName;

		try
		{
			string systemd = WriteHelper(root, "systemd-inhibit", "exec cat");
			string gnomeRuns = Path.Join(root, "gnome-runs");
			string gnome = WriteHelper(root, "gnome-session-inhibit",
				$"echo run >> '{gnomeRuns}'\necho 'Failed to call Inhibit: ServiceUnknown: The name org.gnome.SessionManager was not provided' >&2\nexit 1");

			using LinuxSleepBlocker blocker = new(systemd, gnome);
			Assert.IsTrue(blocker.SupportsDisplay, "Before any attempt, the helper on PATH is all there is to go on");

			blocker.Acquire(SleepBlockRequest.SystemAndDisplay);

			Assert.IsTrue(blocker.IsBlocking, "The working logind lock should still be held, so the machine cannot suspend");
			Assert.IsFalse(blocker.SupportsDisplay, "Display support should no longer be claimed once the session refused it");

			// A remembered display toggle asks again on every later request: the system hold should still be taken,
			// without starting a helper that is known to fail.
			blocker.Acquire(SleepBlockRequest.SystemAndDisplay);

			Assert.IsTrue(blocker.IsBlocking);
			Assert.HasCount(1, File.ReadAllLines(gnomeRuns), "The failing display helper should not be started again");

			blocker.Release();
			Assert.IsFalse(blocker.IsBlocking);
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
	}

	[TestMethod]
	public void Acquire_WhenTheGnomeHoldIsCarryingSystemSleep_StillFailsAsAWhole()
	{
		if (!OperatingSystem.IsLinux())
		{
			Assert.Inconclusive("LinuxSleepBlocker only runs on Linux.");
			return;
		}

		string root = Directory.CreateTempSubdirectory("nosleep-linux-").FullName;

		try
		{
			// No logind, so the gnome hold is what would stop suspend: its failure is the request's failure.
			string gnome = WriteHelper(root, "gnome-session-inhibit", "echo 'no session manager' >&2\nexit 1");

			using LinuxSleepBlocker blocker = new(null, gnome);

			Assert.ThrowsExactly<SleepBlockException>(() => blocker.Acquire(SleepBlockRequest.SystemAndDisplay));
			Assert.IsFalse(blocker.IsBlocking);
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
	}

	private static string WriteHelper(string root, string name, string body)
	{
		string path = Path.Join(root, name);
		File.WriteAllText(path, $"#!/bin/sh\n{body}\n");
		File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		return path;
	}
}
