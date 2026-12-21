// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.NoSleep.Tool;

using ktsu.NoSleep;

/// <summary>
/// The "Keep awake" switch: what the user has asked for, and when that becomes what the controller does.
/// </summary>
/// <remarks>
/// <para>
/// A run applies the remembered tray state first, then the command line, and only then <see cref="Start"/>.
/// Until then the setter records intent rather than enabling, because enabling straight away would leave
/// <see cref="Start"/> to override a remembered "off", or an explicit <c>--off</c>, a moment later.
/// </para>
/// <para>
/// The getter reports that same intent until the run has started, and the controller's actual state after.
/// <c>ktsu.TrayApp</c> restores a remembered toggle only when its getter disagrees with it. Before the run
/// starts the controller is always inactive, so a getter that reported <see cref="KeepAwakeController.IsActive"/>
/// would match a remembered "off", the restore would be skipped, and the default intent of "on" would win:
/// the machine kept awake on every launch against the user's last choice (#47).
/// </para>
/// </remarks>
/// <param name="controller">The controller the switch drives once the run has started.</param>
internal sealed class KeepAwakeSwitch(KeepAwakeController controller)
{
	private bool wanted = true;
	private bool started;

	/// <summary>
	/// Gets a value indicating whether keep-awake is on: what was asked for before the run starts, and what
	/// the controller is doing after.
	/// </summary>
	public bool IsOn => started ? controller.IsActive : wanted;

	/// <summary>
	/// Switches keep-awake on or off. Before the run starts this only records the choice.
	/// </summary>
	/// <param name="value">Whether to keep the machine awake.</param>
	public void Set(bool value)
	{
		wanted = value;

		if (!started)
		{
			return;
		}

		if (value)
		{
			controller.Enable();
		}
		else
		{
			controller.Disable();
		}
	}

	/// <summary>
	/// Starts the run, turning the recorded choice into a held inhibitor if it is "on".
	/// </summary>
	public void Start()
	{
		started = true;

		if (wanted)
		{
			controller.Enable();
		}
	}
}
