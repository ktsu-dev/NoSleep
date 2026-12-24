// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.NoSleep.Tool;

using System;
using System.IO;
using System.Threading.Tasks;
using ktsu.Essentials;
using ktsu.Essentials.FileSystemProviders.Native;
using ktsu.Essentials.PersistenceProviders.ConfigHome;
using ktsu.Essentials.SerializationProviders.Json;
using ktsu.NoSleep.Contracts;
using ktsu.TrayApp;

/// <summary>
/// Entry point for the <c>nosleep</c> .NET tool.
/// </summary>
/// <remarks>
/// Everything that is not specific to keeping a machine awake - the tray host, the tray-versus-console
/// decision and its fallback, Ctrl+C and <c>SIGTERM</c>, the <c>--for</c> timer, the standard flags, the
/// <c>--status</c> report, and remembering what the tray was left set to - belongs to
/// <c>ktsu.TrayApp</c>. What is left here is the menu, the three switches NoSleep adds, and the wiring
/// between them and <see cref="KeepAwakeController"/>.
/// </remarks>
internal static class Program
{
	/// <summary>
	/// Runs the tool.
	/// </summary>
	/// <param name="args">Command line arguments.</param>
	/// <returns>0 on success, 1 when the platform refused, 2 when the command line was wrong.</returns>
	private static async Task<int> Main(string[] args)
	{
		// The whole persistence wiring: a serializer, a file system, and a directory convention.
		// ktsu.TrayApp takes the IPersistenceProvider<string> that falls out of it and nothing else, so
		// where NoSleep's settings live is NoSleep's decision rather than the library's.
		IPersistenceProvider<string> preferences = new ConfigHomePersistenceProvider<string>(
			new NativeFileSystemProvider(),
			new JsonSerializationProvider(),
			"nosleep",
			string.Empty);

		// The blocker is created here rather than left to the controller so that its lifetime is this
		// method's. Declared first, so the controller is disposed before it.
		using ISleepBlocker blocker = SleepBlockerFactory.Create();
		using KeepAwakeController controller = new(blocker);

		// What the user has asked for, which is not yet what the controller is doing until the run starts.
		// See KeepAwakeSwitch for why the toggle's getter and setter both go through it.
		KeepAwakeSwitch keepAwake = new(controller);

		return await TrayAppBuilder.Create("nosleep")
			.DisplayName("NoSleep")
			.Summary("keep this machine awake.")
			.Icons(typeof(Program).Assembly, "Assets.tray-active.png", "Assets.tray-idle.png")
			.Status(() => Describe(controller))
			.Status("Mechanism", () => controller.Mechanism)
			.Status("Keep awake", () => controller.IsSupported ? "supported" : "not supported on this machine")
			.Status("Keep display", () => DescribeDisplaySupport(controller))
			.Toggle(
				"Keep awake",
				() => keepAwake.IsOn,
				keepAwake.Set,
				() => controller.IsSupported,
				persistAs: "keep-awake")
			.Toggle(
				"Keep display awake too",
				() => controller.KeepDisplayAwake,
				controller.SetKeepDisplayAwake,
				() => CanToggleDisplay(controller),
				persistAs: "keep-display-awake")
			.Flag(["-d", "--display"], "Keep the display lit as well, not just the system awake.", () => RequestDisplay(controller, Console.Error))
			.Flag(["-o", "--off"], "Start with keep-awake switched off.", () => keepAwake.Set(false))
			.Option(
				["-r", "--reason"],
				"text",
				"Reason recorded with the inhibitor, shown by the platform's own\ntooling (pmset -g assertions, systemd-inhibit --list).",
				reason => controller.SetRequest(current => current with { Reason = reason }))
			.RefreshOn(refresh => controller.StateChanged += (_, _) => refresh())
			.OnStart(keepAwake.Start)
			.OnStop(controller.Disable)
			.Preferences(preferences)
			.RunAsync(args)
			.ConfigureAwait(false);
	}

	/// <summary>
	/// Says what NoSleep is doing, for the menu's status line, the tray tooltip, and the <c>State</c> row of
	/// <c>--status</c>.
	/// </summary>
	/// <param name="controller">The controller being driven.</param>
	/// <returns>The sentence to show.</returns>
	/// <remarks>
	/// A refusal is not described here: <c>ktsu.TrayApp</c> keeps the last failure's message and puts it in
	/// the status line itself, because the refresh that runs after every action would overwrite anything
	/// written straight into the menu.
	/// </remarks>
	internal static string Describe(KeepAwakeController controller)
	{
		if (!controller.IsSupported)
		{
			return $"NoSleep cannot keep this machine awake ({controller.Mechanism})";
		}

		if (!controller.IsActive)
		{
			return "NoSleep is off - this machine may sleep";
		}

		if (!controller.KeepDisplayAwake)
		{
			return "Keeping system awake";
		}

		// The display was asked for, but a blocker that cannot keep it lit holds the system alone, so the
		// screen still blanks. Saying "and display" here would contradict the Keep display row (#13).
		return controller.SupportsDisplay
			? "Keeping system and display awake"
			: "Keeping system awake (display not supported)";
	}

	/// <summary>
	/// Decides whether the "Keep display awake too" toggle can be used.
	/// </summary>
	/// <param name="controller">The controller being driven.</param>
	/// <returns><see langword="true"/> when this machine can keep the display lit.</returns>
	internal static bool CanToggleDisplay(KeepAwakeController controller) =>
		controller.IsSupported && controller.SupportsDisplay;

	/// <summary>
	/// Applies <c>-d</c> / <c>--display</c>, and says so when this machine cannot keep the display lit.
	/// </summary>
	/// <param name="controller">The controller being driven.</param>
	/// <param name="error">Where to write the warning.</param>
	internal static void RequestDisplay(KeepAwakeController controller, TextWriter error)
	{
		controller.SetKeepDisplayAwake(true);

		if (controller.IsSupported && !controller.SupportsDisplay)
		{
			error.WriteLine("nosleep: this machine cannot keep the display lit, so only the system is kept awake.");
		}
	}

	/// <summary>
	/// Says whether the display can be kept lit, for the <c>Keep display</c> row of <c>--status</c>.
	/// </summary>
	/// <param name="controller">The controller being driven.</param>
	/// <returns>The value to show.</returns>
	internal static string DescribeDisplaySupport(KeepAwakeController controller) =>
		DescribeDisplaySupport(controller, OperatingSystem.IsLinux());

	/// <summary>
	/// Says whether the display can be kept lit, wording the answer for the platform.
	/// </summary>
	/// <param name="controller">The controller being driven.</param>
	/// <param name="isLinux">Whether to name the Linux helper the display needs.</param>
	/// <returns>The value to show.</returns>
	internal static string DescribeDisplaySupport(KeepAwakeController controller, bool isLinux)
	{
		if (!controller.IsSupported)
		{
			return "not supported on this machine";
		}

		if (controller.SupportsDisplay)
		{
			return "supported";
		}

		// Windows and macOS keep the screen lit through the same call that keeps the system awake. Linux
		// splits the two, and a box with only a logind lock can do one and not the other.
		return isLinux
			? "not supported (needs gnome-session-inhibit)"
			: "not supported on this machine";
	}
}
