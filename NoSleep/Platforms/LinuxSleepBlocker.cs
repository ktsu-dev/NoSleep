// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.NoSleep.Platforms;

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Versioning;
using System.Threading;
using ktsu.NoSleep.Contracts;

/// <summary>
/// Keeps Linux awake through whichever inhibitor the machine actually has.
/// </summary>
/// <remarks>
/// <para>
/// There is no single Linux answer. <c>systemd-inhibit</c> takes a logind lock, which is what stops the
/// system suspending and is present on anything running systemd - including headless servers with no desktop
/// at all. Screen blanking, on the other hand, belongs to the desktop session, so keeping the display lit
/// needs <c>gnome-session-inhibit</c> where it exists.
/// </para>
/// <para>
/// Both are held as child processes; see <see cref="ChildProcessHold"/> for why that is the safe shape.
/// </para>
/// </remarks>
[SupportedOSPlatform("linux")]
public sealed class LinuxSleepBlocker : ISleepBlocker
{
	private const string SystemdInhibit = "systemd-inhibit";
	private const string GnomeSessionInhibit = "gnome-session-inhibit";

	/// <summary>
	/// The directory systemd creates when it booted the machine, which is what <c>sd_booted()</c> checks.
	/// </summary>
	private const string SystemdRunDirectory = "/run/systemd/system";

	/// <summary>The name reported to <c>systemd-inhibit --list</c>.</summary>
	private const string InhibitorIdentity = "NoSleep";

	private readonly Lock gate = new();
	private readonly List<ChildProcessHold> holds = [];
	private readonly string? systemdInhibitPath;
	private readonly string? gnomeSessionInhibitPath;
	private bool disposed;
	private volatile bool sessionCannotHoldDisplay;

	/// <summary>
	/// Initializes a new instance of the <see cref="LinuxSleepBlocker"/> class, resolving the inhibitor
	/// helpers available on this machine.
	/// </summary>
	public LinuxSleepBlocker()
		: this(RequireLogind(ExecutableLocator.Find(SystemdInhibit), SystemdRunDirectory), ExecutableLocator.Find(GnomeSessionInhibit))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="LinuxSleepBlocker"/> class with the given helper paths.
	/// </summary>
	/// <param name="systemdInhibitPath">The <c>systemd-inhibit</c> executable, or <see langword="null"/> when there is none.</param>
	/// <param name="gnomeSessionInhibitPath">The <c>gnome-session-inhibit</c> executable, or <see langword="null"/> when there is none.</param>
	internal LinuxSleepBlocker(string? systemdInhibitPath, string? gnomeSessionInhibitPath)
	{
		this.systemdInhibitPath = systemdInhibitPath;
		this.gnomeSessionInhibitPath = gnomeSessionInhibitPath;
	}

	/// <summary>
	/// Keeps a <c>systemd-inhibit</c> path only when systemd is running the machine.
	/// </summary>
	/// <remarks>
	/// <c>systemd-inhibit</c> is often installed where logind is not running - WSL without systemd, containers,
	/// distros booted without it - and there every call fails at once with "Failed to connect to bus"
	/// (ktsu-dev/NoSleep#52). Checking for <paramref name="systemdRunDirectory"/>, as <c>sd_booted()</c> does,
	/// tells the two apart without launching a process, which keeps support reporting as cheap as the
	/// <see cref="ExecutableLocator"/> lookup it follows.
	/// </remarks>
	/// <param name="systemdInhibitPath">The <c>systemd-inhibit</c> found on <c>PATH</c>, or <see langword="null"/>.</param>
	/// <param name="systemdRunDirectory">The directory that exists only when systemd booted the machine.</param>
	/// <returns><paramref name="systemdInhibitPath"/> when systemd is running, otherwise <see langword="null"/>.</returns>
	internal static string? RequireLogind(string? systemdInhibitPath, string systemdRunDirectory) =>
		systemdInhibitPath is not null && Directory.Exists(systemdRunDirectory) ? systemdInhibitPath : null;

	/// <inheritdoc/>
	public string Mechanism
	{
		get
		{
			List<string> available = [];

			if (systemdInhibitPath is not null)
			{
				available.Add(SystemdInhibit);
			}

			if (gnomeSessionInhibitPath is not null)
			{
				available.Add(GnomeSessionInhibit);
			}

			return available.Count == 0 ? "no inhibitor available" : string.Join(" + ", available);
		}
	}

	/// <inheritdoc/>
	public bool IsSupported => systemdInhibitPath is not null || gnomeSessionInhibitPath is not null;

	/// <summary>
	/// Gets a value indicating whether this machine can keep the display lit as well as awake.
	/// </summary>
	/// <remarks>
	/// A logind lock stops the machine suspending but says nothing about the screen, so a box with
	/// <c>systemd-inhibit</c> and no session inhibitor can honour a system-sleep request and not a display one.
	/// <c>gnome-session-inhibit</c> being on <c>PATH</c> is not enough either: on KDE, XFCE or a headless box with
	/// <c>gnome-session-bin</c> installed, nothing owns <c>org.gnome.SessionManager</c> and the helper exits at once.
	/// Once a display hold has failed that way this turns <see langword="false"/> for the rest of the blocker's life
	/// (ktsu-dev/NoSleep#63).
	/// </remarks>
	public bool SupportsDisplay => gnomeSessionInhibitPath is not null && !sessionCannotHoldDisplay;

	/// <inheritdoc/>
	public bool IsBlocking
	{
		get
		{
			lock (gate)
			{
				return holds.Count > 0;
			}
		}
	}

	/// <inheritdoc/>
	public void Acquire(SleepBlockRequest request)
	{
		Ensure.NotNull(request);
		ObjectDisposedException.ThrowIf(disposed, this);

		if (!IsSupported)
		{
			throw new PlatformNotSupportedException(
				$"Neither {SystemdInhibit} nor {GnomeSessionInhibit} is installed, so there is no way to take an inhibitor lock on this machine.");
		}

		lock (gate)
		{
			// Checked again under the lock: an Acquire that passed the check above and then queued behind
			// Dispose would otherwise start holds on a disposed blocker that nothing would ever release.
			ObjectDisposedException.ThrowIf(disposed, this);

			ReleaseCore();

			try
			{
				// gnome-session-inhibit's "suspend" alone stops idle suspend: gnome-settings-daemon gates the
				// suspend action on the SUSPEND flag. Its "idle" clears the dim, blank and lock watches, which is
				// the display, so it is added only when the request asks for the display. Adding it for system
				// sleep too kept the screen lit on a system-only request (ktsu-dev/NoSleep#49).
				List<string> sessionInhibits = [];
				SleepBlockException? systemdFailure = null;

				if (systemdInhibitPath is null || !TryAddSystemdHold(systemdInhibitPath, request, out systemdFailure))
				{
					sessionInhibits.Add("suspend");
				}

				// When the logind lock is carrying system sleep, the session hold is only the display extra.
				bool displayOnly = sessionInhibits.Count == 0;

				if (request.KeepDisplayAwake && gnomeSessionInhibitPath is not null && !(displayOnly && sessionCannotHoldDisplay))
				{
					sessionInhibits.Add("idle");
				}

				if (sessionInhibits.Count > 0 && gnomeSessionInhibitPath is not null)
				{
					string[] arguments =
					[
						"--inhibit",
						string.Join(":", sessionInhibits),
						"--reason",
						request.Reason,

						// Not --inhibit-only: that runs no command and never reads standard input, so the helper
						// outlived a killed NoSleep and every release waited out the graceful-exit timeout
						// (ktsu-dev/NoSleep#11). gnome-session-inhibit holds the inhibitor while COMMAND runs and
						// forks it with standard input inherited, so cat ends the hold on end of input, as for
						// systemd-inhibit above.
						"cat",
					];

					if (displayOnly)
					{
						TryAddDisplayHold(gnomeSessionInhibitPath, arguments);
					}
					else
					{
						holds.Add(StartGnomeSessionHold(gnomeSessionInhibitPath, arguments, systemdFailure));
					}
				}
			}
			catch (SleepBlockException)
			{
				// A half-started set of holds would report as blocking while covering only part of what was
				// asked for, so drop everything and let the caller see the failure. A failed display-only hold
				// never gets here: see TryAddDisplayHold.
				ReleaseCore();
				throw;
			}
		}
	}

	/// <inheritdoc/>
	public void Release()
	{
		lock (gate)
		{
			ReleaseCore();
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		lock (gate)
		{
			if (disposed)
			{
				return;
			}

			disposed = true;
			ReleaseCore();
		}

		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Takes the logind lock, or returns <see langword="false"/> when it fails and the session inhibitor can carry
	/// the request instead.
	/// </summary>
	/// <remarks>
	/// The logind check in <see cref="RequireLogind"/> cannot catch every machine where logind refuses the lock, so a
	/// failure here falls back to <c>gnome-session-inhibit</c> when there is one rather than failing a request
	/// that this machine can still honour (ktsu-dev/NoSleep#52).
	/// </remarks>
	private bool TryAddSystemdHold(string path, SleepBlockRequest request, out SleepBlockException? failure)
	{
		failure = null;

		try
		{
			holds.Add(ChildProcessHold.Start(path,
			[
				"--what=idle:sleep",
				$"--who={InhibitorIdentity}",
				$"--why={request.Reason}",
				"--mode=block",

				// A logind lock lives for as long as the process holding it, so the helper needs a
				// command that never returns on its own. cat blocks on the standard input pipe that
				// ChildProcessHold keeps open, which also makes the lock die with NoSleep.
				"cat",
			]));
			return true;
		}
		catch (SleepBlockException ex) when (gnomeSessionInhibitPath is not null)
		{
			failure = ex;
			return false;
		}
	}

	/// <summary>
	/// Starts the display-only <c>gnome-session-inhibit</c> hold next to a logind lock that is already keeping the
	/// system awake, keeping that lock when the display hold fails.
	/// </summary>
	/// <remarks>
	/// The helper fails at once where no GNOME session manager is running (KDE, XFCE, headless boxes with
	/// <c>gnome-session-bin</c> installed). Dropping the working logind lock with it would let the machine suspend
	/// although keeping it awake had just worked, so the system hold stays, and <see cref="SupportsDisplay"/> stops
	/// claiming display support (ktsu-dev/NoSleep#63).
	/// </remarks>
	private void TryAddDisplayHold(string path, IEnumerable<string> arguments)
	{
		try
		{
			holds.Add(ChildProcessHold.Start(path, arguments));
		}
		catch (SleepBlockException)
		{
			sessionCannotHoldDisplay = true;
		}
	}

	/// <summary>
	/// Starts <c>gnome-session-inhibit</c>, naming the earlier <c>systemd-inhibit</c> failure too when this was the
	/// fallback for it and fails as well.
	/// </summary>
	/// <remarks>
	/// Without this the caller would see only gnome's error and go debugging the GNOME session, when the lock it
	/// needed, and the reason it was refused, came from logind (ktsu-dev/NoSleep#60).
	/// </remarks>
	private static ChildProcessHold StartGnomeSessionHold(string path, IEnumerable<string> arguments, SleepBlockException? systemdFailure)
	{
		try
		{
			return ChildProcessHold.Start(path, arguments);
		}
		catch (SleepBlockException ex) when (systemdFailure is not null)
		{
			throw new SleepBlockException(
				$"{SystemdInhibit} failed, and so did the {GnomeSessionInhibit} fallback. {SystemdInhibit}: {systemdFailure.Message} {GnomeSessionInhibit}: {ex.Message}",
				systemdFailure);
		}
	}

	private void ReleaseCore()
	{
		foreach (ChildProcessHold hold in holds)
		{
			hold.Dispose();
		}

		holds.Clear();
	}
}
