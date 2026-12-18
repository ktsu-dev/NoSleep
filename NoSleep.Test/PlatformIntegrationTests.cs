// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.NoSleep.Test;

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using ktsu.NoSleep.Contracts;
using ktsu.NoSleep.Platforms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Tool = ktsu.NoSleep.Tool;

/// <summary>
/// Tests that the pieces which can only be checked on a real machine line up with the platform they run on.
/// </summary>
[TestClass]
public class PlatformIntegrationTests
{
	[TestMethod]
	public void Create_ReturnsTheBlockerForThisPlatform()
	{
		using ISleepBlocker blocker = SleepBlockerFactory.Create();

		if (OperatingSystem.IsWindows())
		{
			Assert.IsInstanceOfType<WindowsSleepBlocker>(blocker);
		}
		else if (OperatingSystem.IsMacOS())
		{
			Assert.IsInstanceOfType<MacOsSleepBlocker>(blocker);
		}
		else if (OperatingSystem.IsLinux())
		{
			Assert.IsInstanceOfType<LinuxSleepBlocker>(blocker);
		}
		else
		{
			Assert.IsInstanceOfType<UnsupportedSleepBlocker>(blocker);
		}
	}

	[TestMethod]
	public void Create_ReturnsABlockerThatIsNotYetHoldingAnything()
	{
		using ISleepBlocker blocker = SleepBlockerFactory.Create();

		Assert.IsFalse(blocker.IsBlocking);
		Assert.IsFalse(string.IsNullOrWhiteSpace(blocker.Mechanism));
	}

	[TestMethod]
	public void UnsupportedBlocker_RefusesToAcquire()
	{
		using UnsupportedSleepBlocker blocker = new();

		Assert.IsFalse(blocker.IsSupported);
		Assert.ThrowsExactly<PlatformNotSupportedException>(() => blocker.Acquire(SleepBlockRequest.SystemOnly));

		// Release on a blocker that never acquired anything has to be a no-op: the controller calls it on
		// every disable, supported or not.
		blocker.Release();
	}

	[TestMethod]
	public void Find_LocatesACommandThatIsOnThePath()
	{
		string command = OperatingSystem.IsWindows() ? "cmd.exe" : "sh";

		Assert.IsNotNull(ExecutableLocator.Find(command), $"'{command}' should be on PATH on this platform");
		Assert.IsTrue(ExecutableLocator.Exists(command));
	}

	[TestMethod]
	public void Find_ReturnsNullForACommandThatIsNotOnThePath() =>
		Assert.IsNull(ExecutableLocator.Find("definitely-not-a-real-command-9f3a1"));

	[TestMethod]
	public void Find_SkipsANonExecutableMatchEarlierOnThePath()
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Inconclusive("Windows has no execute bit, so every match there counts as executable.");
			return;
		}

		const string command = "nosleep-test-helper";
		string root = Directory.CreateTempSubdirectory("nosleep-path-").FullName;

		try
		{
			string shadow = Directory.CreateDirectory(Path.Join(root, "shadow")).FullName;
			string real = Directory.CreateDirectory(Path.Join(root, "real")).FullName;

			string stray = Path.Join(shadow, command);
			File.WriteAllText(stray, "#!/bin/sh\n");
			File.SetUnixFileMode(stray, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);

			// A directory named like the command is not a match either.
			string directoryNamedLikeTheCommand = Path.Join(root, "directory");
			Directory.CreateDirectory(Path.Join(directoryNamedLikeTheCommand, command));

			string helper = Path.Join(real, command);
			File.WriteAllText(helper, "#!/bin/sh\n");
			File.SetUnixFileMode(helper, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

			string path = string.Join(Path.PathSeparator, shadow, directoryNamedLikeTheCommand, real);

			Assert.AreEqual(helper, ExecutableLocator.Find(command, path));
			Assert.IsNull(ExecutableLocator.Find(command, string.Join(Path.PathSeparator, shadow, directoryNamedLikeTheCommand)));
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
	}

	[TestMethod]
	public void Find_SkipsAMatchThisProcessMayNotExecute()
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Inconclusive("Windows has no execute bit, so every match there counts as executable.");
			return;
		}

		if (Environment.IsPrivilegedProcess)
		{
			Assert.Inconclusive("Root may execute a file with any execute bit set, so the shadowing file cannot be built.");
			return;
		}

		const string command = "nosleep-test-helper";
		string root = Directory.CreateTempSubdirectory("nosleep-path-").FullName;

		try
		{
			string shadow = Directory.CreateDirectory(Path.Join(root, "shadow")).FullName;
			string real = Directory.CreateDirectory(Path.Join(root, "real")).FullName;

			// Group may execute, but the owner - this process - may not, and the kernel checks the owner class
			// first (#44).
			string ownerMayNotExecute = Path.Join(shadow, command);
			File.WriteAllText(ownerMayNotExecute, "#!/bin/sh\n");
			File.SetUnixFileMode(ownerMayNotExecute, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.GroupExecute);

			string helper = Path.Join(real, command);
			File.WriteAllText(helper, "#!/bin/sh\n");
			File.SetUnixFileMode(helper, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

			Assert.AreEqual(helper, ExecutableLocator.Find(command, string.Join(Path.PathSeparator, shadow, real)));
			Assert.IsNull(ExecutableLocator.Find(command, shadow));
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
	}

	[TestMethod]
	public void Find_ReturnsTheFirstMatchTheCheckAccepts()
	{
		string first = Path.Join("first", "helper");
		string second = Path.Join("second", "helper");
		string path = string.Join(Path.PathSeparator, "first", "second");

		Assert.AreEqual(second, ExecutableLocator.Find("helper", path, candidate => candidate == second));
		Assert.AreEqual(first, ExecutableLocator.Find("helper", path, _ => true));
		Assert.IsNull(ExecutableLocator.Find("helper", path, _ => false));
	}

	[TestMethod]
	public void Find_ReturnsAnExecutableMatchOnTheGivenPath()
	{
		string command = OperatingSystem.IsWindows() ? "nosleep-test-helper.exe" : "nosleep-test-helper";
		string root = Directory.CreateTempSubdirectory("nosleep-path-").FullName;

		try
		{
			string helper = Path.Join(root, command);
			File.WriteAllText(helper, "#!/bin/sh\n");
			if (!OperatingSystem.IsWindows())
			{
				File.SetUnixFileMode(helper, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
			}

			Assert.AreEqual(helper, ExecutableLocator.Find(command, root));
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
	}

	[TestMethod]
	[DataRow(UnixFileMode.UserExecute, true)]
	[DataRow(UnixFileMode.GroupExecute, true)]
	[DataRow(UnixFileMode.OtherExecute, true)]
	[DataRow(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead, false)]
	[DataRow(UnixFileMode.None, false)]
	public void HasExecuteBit_IsTrueOnlyWhenSomeoneMayExecute(UnixFileMode mode, bool expected) =>
		Assert.AreEqual(expected, ExecutableLocator.HasExecuteBit("helper", _ => mode));

	[TestMethod]
	public void HasExecuteBit_IsFalseWhenTheModeCannotBeRead()
	{
		Assert.IsFalse(ExecutableLocator.HasExecuteBit("helper", _ => throw new FileNotFoundException("gone")));
		Assert.IsFalse(ExecutableLocator.HasExecuteBit("helper", _ => throw new UnauthorizedAccessException("denied")));
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	public void Find_WithABlankName_Throws(string name) =>
		Assert.ThrowsExactly<ArgumentException>(() => ExecutableLocator.Find(name));

	[TestMethod]
	public void TrayIcons_AreEmbeddedUnderTheNamesTheLoaderExpects()
	{
		// The loader resolves these by string, so a moved or renamed asset only shows up as a tray icon that
		// fails to draw at run time. Checking the resource names keeps that a build-time failure instead, and
		// does not need a windowing system the way constructing a WindowIcon would.
		Assembly toolAssembly = typeof(Tool.Program).Assembly;
		string[] resources = toolAssembly.GetManifestResourceNames();

		CollectionAssert.Contains(resources, "ktsu.NoSleep.Tool.Assets.tray-active.png");
		CollectionAssert.Contains(resources, "ktsu.NoSleep.Tool.Assets.tray-idle.png");
	}

	[TestMethod]
	public void LinuxBlocker_ReportsWhatTheMachineHasInstalled()
	{
		if (!OperatingSystem.IsLinux())
		{
			Assert.Inconclusive("The Linux blocker only reports meaningfully on Linux.");
			return;
		}

		using LinuxSleepBlocker blocker = new();

		// systemd-inhibit only counts where logind is running, which sd_booted() reads off this directory
		// (ktsu-dev/NoSleep#52).
		bool hasSystemd = ExecutableLocator.Exists("systemd-inhibit") && Directory.Exists("/run/systemd/system");
		bool hasGnome = ExecutableLocator.Exists("gnome-session-inhibit");

		Assert.AreEqual(hasSystemd || hasGnome, blocker.IsSupported);
		Assert.AreEqual(hasGnome, blocker.SupportsDisplay);

		string[] mentioned = blocker.Mechanism.Split(" + ");
		Assert.AreEqual(hasSystemd, mentioned.Contains("systemd-inhibit"));
	}
}
