// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.NoSleep.Test;

using System;
using System.IO;
using System.Runtime.Versioning;
using ktsu.NoSleep.Platforms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

/// <summary>
/// <c>systemd-inhibit</c> on <c>PATH</c> is not enough: without a running logind (WSL without systemd,
/// containers, non-systemd distros) every call fails at once (ktsu-dev/NoSleep#52).
/// </summary>
[TestClass]
[SupportedOSPlatform("linux")]
public class LinuxSleepBlockerLogindTests
{
	[TestMethod]
	public void RequireLogind_WithoutSystemdRunDirectory_DropsSystemdInhibit()
	{
		string missing = Path.Join(Path.GetTempPath(), "nosleep-no-systemd-" + Guid.NewGuid().ToString("N"));

		Assert.IsNull(LinuxSleepBlocker.RequireLogind("/usr/bin/systemd-inhibit", missing));
	}

	[TestMethod]
	public void RequireLogind_WithSystemdRunDirectory_KeepsSystemdInhibit()
	{
		string present = Directory.CreateTempSubdirectory("nosleep-systemd-").FullName;

		try
		{
			Assert.AreEqual("/usr/bin/systemd-inhibit", LinuxSleepBlocker.RequireLogind("/usr/bin/systemd-inhibit", present));
		}
		finally
		{
			Directory.Delete(present);
		}
	}

	[TestMethod]
	public void RequireLogind_WithoutSystemdInhibit_StaysNull()
	{
		string present = Directory.CreateTempSubdirectory("nosleep-systemd-").FullName;

		try
		{
			Assert.IsNull(LinuxSleepBlocker.RequireLogind(null, present));
		}
		finally
		{
			Directory.Delete(present);
		}
	}

	[TestMethod]
	public void BlockerWithOnlyAnUnusableSystemdInhibit_IsNotSupported()
	{
		string missing = Path.Join(Path.GetTempPath(), "nosleep-no-systemd-" + Guid.NewGuid().ToString("N"));

		using LinuxSleepBlocker blocker = new(LinuxSleepBlocker.RequireLogind("/usr/bin/systemd-inhibit", missing), null);

		Assert.IsFalse(blocker.IsSupported);
	}

	[TestMethod]
	[DataRow(false, DisplayName = "System only")]
	[DataRow(true, DisplayName = "System and display")]
	public void Acquire_WhenSystemdInhibitFails_FallsBackToGnomeSessionInhibit(bool keepDisplayAwake)
	{
		if (!OperatingSystem.IsLinux())
		{
			Assert.Inconclusive("LinuxSleepBlocker only runs on Linux.");
			return;
		}

		string root = Directory.CreateTempSubdirectory("nosleep-linux-").FullName;

		try
		{
			// Behaves as systemd-inhibit does when logind is not running.
			string systemd = Path.Join(root, "systemd-inhibit");
			File.WriteAllText(systemd, "#!/bin/sh\necho 'Failed to connect to bus: No such file or directory' >&2\nexit 1\n");
			File.SetUnixFileMode(systemd, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

			string argsFile = Path.Join(root, "args");
			string gnome = Path.Join(root, "gnome-session-inhibit");
			File.WriteAllText(gnome,
				$"""
				#!/bin/sh
				printf '%s\n' "$@" > '{argsFile}'
				while [ $# -gt 0 ]; do
					case "$1" in
						--inhibit|--reason|--app-id) shift 2 ;;
						--*) shift ;;
						*) break ;;
					esac
				done
				"$@"
				""".ReplaceLineEndings("\n"));
			File.SetUnixFileMode(gnome, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

			using LinuxSleepBlocker blocker = new(systemd, gnome);
			blocker.Acquire(keepDisplayAwake ? SleepBlockRequest.SystemAndDisplay : SleepBlockRequest.SystemOnly);

			bool blocking = blocker.IsBlocking;
			blocker.Release();

			Assert.IsTrue(blocking, "The gnome-session hold should carry the request when systemd-inhibit fails");

			string[] arguments = File.ReadAllLines(argsFile);
			int inhibit = Array.IndexOf(arguments, "--inhibit");
			Assert.IsGreaterThanOrEqualTo(0, inhibit, "gnome-session-inhibit should be given --inhibit");
			// Without a logind lock the session inhibitor has to cover suspend as well, and the display only when
			// it was asked for: "idle" keeps the screen lit (ktsu-dev/NoSleep#49).
			Assert.AreEqual(keepDisplayAwake ? "suspend:idle" : "suspend", arguments[inhibit + 1]);
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
	}

	[TestMethod]
	public void Acquire_WhenSystemdInhibitAndTheGnomeFallbackBothFail_ReportsBothFailures()
	{
		if (!OperatingSystem.IsLinux())
		{
			Assert.Inconclusive("LinuxSleepBlocker only runs on Linux.");
			return;
		}

		string root = Directory.CreateTempSubdirectory("nosleep-linux-").FullName;

		try
		{
			// logind refuses the lock (ktsu-dev/NoSleep#60).
			string systemd = Path.Join(root, "systemd-inhibit");
			File.WriteAllText(systemd, "#!/bin/sh\necho 'Failed to inhibit: Access denied' >&2\nexit 1\n");
			File.SetUnixFileMode(systemd, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

			// No GNOME session is running.
			string gnome = Path.Join(root, "gnome-session-inhibit");
			File.WriteAllText(gnome, "#!/bin/sh\necho 'Failed to inhibit: no session manager' >&2\nexit 1\n");
			File.SetUnixFileMode(gnome, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

			using LinuxSleepBlocker blocker = new(systemd, gnome);
			SleepBlockException failure = Assert.ThrowsExactly<SleepBlockException>(() => blocker.Acquire(SleepBlockRequest.SystemOnly));

			Assert.IsFalse(blocker.IsBlocking);
			Assert.Contains("Access denied", failure.Message, "The systemd-inhibit refusal should be in the message");
			Assert.Contains("no session manager", failure.Message, "The gnome-session-inhibit failure should be in the message");
			Assert.IsInstanceOfType<SleepBlockException>(failure.InnerException);
			Assert.Contains("Access denied", failure.InnerException!.Message, "The systemd-inhibit failure should be the inner exception");
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
	}
}
