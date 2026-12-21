// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.NoSleep.Test;

using ktsu.NoSleep.Tool;
using Microsoft.VisualStudio.TestTools.UnitTesting;

/// <summary>
/// Tests for <see cref="KeepAwakeSwitch"/>, the "Keep awake" toggle's wiring.
/// </summary>
/// <remarks>
/// A run restores the remembered tray state, then applies the command line, then starts. These drive that
/// order against a <see cref="FakeSleepBlocker"/>, under both ways <c>ktsu.TrayApp</c> has restored a
/// toggle: unconditionally (1.5.0), and only when the getter disagrees with the remembered value (later).
/// </remarks>
[TestClass]
public class KeepAwakeSwitchTests
{
	/// <summary>How <c>ktsu.TrayApp</c> 1.5.0 restored a remembered toggle.</summary>
	private static void RestoreUnconditionally(KeepAwakeSwitch keepAwake, bool remembered) => keepAwake.Set(remembered);

	/// <summary>How later <c>ktsu.TrayApp</c> releases restore one: only when the getter disagrees.</summary>
	private static void RestoreWhenDifferent(KeepAwakeSwitch keepAwake, bool remembered)
	{
		if (keepAwake.IsOn != remembered)
		{
			keepAwake.Set(remembered);
		}
	}

	[TestMethod]
	public void ARememberedOffSurvivesARestoreThatSkipsMatchingValues()
	{
		using FakeSleepBlocker blocker = new();
		using KeepAwakeController controller = new(blocker);
		KeepAwakeSwitch keepAwake = new(controller);

		RestoreWhenDifferent(keepAwake, remembered: false);
		keepAwake.Start();

		Assert.IsFalse(controller.IsActive, "A remembered \"Keep awake: off\" must not be turned back on at launch.");
		Assert.IsEmpty(blocker.AcquiredRequests);
	}

	[TestMethod]
	public void ARememberedOffSurvivesAnUnconditionalRestore()
	{
		using FakeSleepBlocker blocker = new();
		using KeepAwakeController controller = new(blocker);
		KeepAwakeSwitch keepAwake = new(controller);

		RestoreUnconditionally(keepAwake, remembered: false);
		keepAwake.Start();

		Assert.IsFalse(controller.IsActive);
		Assert.IsEmpty(blocker.AcquiredRequests);
	}

	[TestMethod]
	public void ARememberedOnKeepsTheMachineAwakeOnceStarted()
	{
		using FakeSleepBlocker blocker = new();
		using KeepAwakeController controller = new(blocker);
		KeepAwakeSwitch keepAwake = new(controller);

		RestoreWhenDifferent(keepAwake, remembered: true);

		Assert.IsFalse(controller.IsActive, "Nothing may be held before the run starts.");

		keepAwake.Start();

		Assert.IsTrue(controller.IsActive);
		Assert.HasCount(1, blocker.AcquiredRequests);
	}

	[TestMethod]
	public void OffOnTheCommandLineWinsOverARememberedOn()
	{
		using FakeSleepBlocker blocker = new();
		using KeepAwakeController controller = new(blocker);
		KeepAwakeSwitch keepAwake = new(controller);

		RestoreWhenDifferent(keepAwake, remembered: true);
		keepAwake.Set(false);
		keepAwake.Start();

		Assert.IsFalse(controller.IsActive);
	}

	[TestMethod]
	public void WithNothingRememberedTheRunStartsAwake()
	{
		using FakeSleepBlocker blocker = new();
		using KeepAwakeController controller = new(blocker);
		KeepAwakeSwitch keepAwake = new(controller);

		Assert.IsTrue(keepAwake.IsOn, "Keep-awake defaults to on.");

		keepAwake.Start();

		Assert.IsTrue(controller.IsActive);
	}

	[TestMethod]
	public void AfterStartTheSwitchDrivesAndReportsTheController()
	{
		using FakeSleepBlocker blocker = new();
		using KeepAwakeController controller = new(blocker);
		KeepAwakeSwitch keepAwake = new(controller);
		keepAwake.Start();

		keepAwake.Set(false);

		Assert.IsFalse(controller.IsActive);
		Assert.IsFalse(keepAwake.IsOn);

		keepAwake.Set(true);

		Assert.IsTrue(controller.IsActive);
		Assert.IsTrue(keepAwake.IsOn);
	}

	[TestMethod]
	public void AfterStartTheSwitchReportsTheControllerEvenWhenItWasChangedElsewhere()
	{
		using FakeSleepBlocker blocker = new();
		using KeepAwakeController controller = new(blocker);
		KeepAwakeSwitch keepAwake = new(controller);
		keepAwake.Start();

		controller.Disable();

		Assert.IsFalse(keepAwake.IsOn, "Once running, the toggle shows what is actually held.");
	}
}
