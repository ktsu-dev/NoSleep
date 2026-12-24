// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.NoSleep.Test;

using System.IO;
using ktsu.NoSleep.Contracts;
using ktsu.NoSleep.Tool;
using Microsoft.VisualStudio.TestTools.UnitTesting;

/// <summary>
/// Tests for what <see cref="Program"/> tells the user about the display: the status line, the display toggle,
/// <c>-d</c>, and the <c>Keep display</c> row.
/// </summary>
/// <remarks>
/// A Linux box with <c>systemd-inhibit</c> and no working <c>gnome-session-inhibit</c> keeps the system awake but
/// lets the screen blank. None of these may claim the display is being kept lit there (ktsu-dev/NoSleep#13).
/// </remarks>
[TestClass]
public class ProgramTests
{
	[TestMethod]
	public void DescribeSaysTheDisplayIsNotKeptAwakeWhenTheBlockerCannotHoldIt()
	{
		using FakeSleepBlocker blocker = new() { SupportsDisplay = false };
		using KeepAwakeController controller = new(blocker);
		controller.SetKeepDisplayAwake(true);
		controller.Enable();

		string status = Program.Describe(controller);

		Assert.AreEqual("Keeping system awake (display not supported)", status);
	}

	[TestMethod]
	public void DescribeSaysTheDisplayIsKeptAwakeWhenTheBlockerCanHoldIt()
	{
		using FakeSleepBlocker blocker = new();
		using KeepAwakeController controller = new(blocker);
		controller.SetKeepDisplayAwake(true);
		controller.Enable();

		Assert.AreEqual("Keeping system and display awake", Program.Describe(controller));
	}

	[TestMethod]
	public void DescribeIgnoresDisplaySupportWhenTheDisplayWasNotAskedFor()
	{
		using FakeSleepBlocker blocker = new() { SupportsDisplay = false };
		using KeepAwakeController controller = new(blocker);
		controller.Enable();

		Assert.AreEqual("Keeping system awake", Program.Describe(controller));
	}

	[TestMethod]
	public void TheDisplayToggleIsDisabledWhenTheBlockerCannotHoldTheDisplay()
	{
		using FakeSleepBlocker blocker = new() { SupportsDisplay = false };
		using KeepAwakeController controller = new(blocker);

		Assert.IsFalse(Program.CanToggleDisplay(controller));
	}

	[TestMethod]
	public void TheDisplayToggleIsEnabledWhenTheBlockerCanHoldTheDisplay()
	{
		using FakeSleepBlocker blocker = new();
		using KeepAwakeController controller = new(blocker);

		Assert.IsTrue(Program.CanToggleDisplay(controller));
	}

	[TestMethod]
	public void TheDisplayToggleIsDisabledWhenTheBlockerIsNotSupportedAtAll()
	{
		using FakeSleepBlocker blocker = new() { IsSupported = false };
		using KeepAwakeController controller = new(blocker);

		Assert.IsFalse(Program.CanToggleDisplay(controller));
	}

	[TestMethod]
	public void TheDisplayFlagWarnsWhenTheBlockerCannotHoldTheDisplay()
	{
		using FakeSleepBlocker blocker = new() { SupportsDisplay = false };
		using KeepAwakeController controller = new(blocker);
		using StringWriter error = new();

		Program.RequestDisplay(controller, error);

		Assert.IsTrue(controller.KeepDisplayAwake);
		StringAssert.Contains(error.ToString(), "cannot keep the display lit");
	}

	[TestMethod]
	public void TheDisplayFlagIsSilentWhenTheBlockerCanHoldTheDisplay()
	{
		using FakeSleepBlocker blocker = new();
		using KeepAwakeController controller = new(blocker);
		using StringWriter error = new();

		Program.RequestDisplay(controller, error);

		Assert.IsTrue(controller.KeepDisplayAwake);
		Assert.AreEqual(string.Empty, error.ToString());
	}

	[TestMethod]
	public void TheKeepDisplayRowSaysNotSupportedWhenTheBlockerCannotHoldTheDisplay()
	{
		using FakeSleepBlocker blocker = new() { SupportsDisplay = false };
		using KeepAwakeController controller = new(blocker);

		StringAssert.StartsWith(Program.DescribeDisplaySupport(controller), "not supported");
	}

	[TestMethod]
	[DataRow(true, "not supported (needs gnome-session-inhibit)")]
	[DataRow(false, "not supported on this machine")]
	public void TheKeepDisplayRowNamesTheLinuxHelperOnlyOnLinux(bool isLinux, string expected)
	{
		using FakeSleepBlocker blocker = new() { SupportsDisplay = false };
		using KeepAwakeController controller = new(blocker);

		Assert.AreEqual(expected, Program.DescribeDisplaySupport(controller, isLinux));
	}

	[TestMethod]
	public void TheControllerReportsTheBlockersDisplaySupport()
	{
		using FakeSleepBlocker blocker = new() { SupportsDisplay = false };
		using KeepAwakeController controller = new(blocker);

		Assert.IsFalse(controller.SupportsDisplay);
	}

	[TestMethod]
	public void TheKeepDisplayRowSaysSupportedWhenTheBlockerCanHoldTheDisplay()
	{
		using FakeSleepBlocker blocker = new();
		using KeepAwakeController controller = new(blocker);

		Assert.AreEqual("supported", Program.DescribeDisplaySupport(controller));
	}

	[TestMethod]
	public void TheKeepDisplayRowSaysNotSupportedOnThisMachineWhenNothingIsSupported()
	{
		using FakeSleepBlocker blocker = new() { IsSupported = false, SupportsDisplay = false };
		using KeepAwakeController controller = new(blocker);

		Assert.AreEqual("not supported on this machine", Program.DescribeDisplaySupport(controller));
	}

	[TestMethod]
	public void ABlockerThatDoesNotSayFollowsIsSupportedForTheDisplay()
	{
		using SystemOnlyBlocker supported = new(isSupported: true);
		using SystemOnlyBlocker unsupported = new(isSupported: false);

		Assert.IsTrue(((ISleepBlocker)supported).SupportsDisplay);
		Assert.IsFalse(((ISleepBlocker)unsupported).SupportsDisplay);
	}

	/// <summary>A blocker that leaves <see cref="ISleepBlocker.SupportsDisplay"/> to the interface's default.</summary>
	private sealed class SystemOnlyBlocker(bool isSupported) : ISleepBlocker
	{
		public string Mechanism => "system only";

		public bool IsSupported => isSupported;

		public bool IsBlocking => false;

		public void Acquire(SleepBlockRequest request)
		{
		}

		public void Release()
		{
		}

		public void Dispose()
		{
		}
	}
}
