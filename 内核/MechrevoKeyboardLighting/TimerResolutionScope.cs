using System;
using System.Runtime.InteropServices;

namespace MechrevoKeyboardLighting;

internal sealed class TimerResolutionScope : IDisposable
{
	private readonly uint milliseconds;

	private readonly bool active;

	public TimerResolutionScope(uint milliseconds)
	{
		this.milliseconds = milliseconds;
		active = timeBeginPeriod(milliseconds) == 0;
	}

	public void Dispose()
	{
		if (active)
		{
			timeEndPeriod(milliseconds);
		}
	}

	[DllImport("winmm.dll")]
	private static extern uint timeBeginPeriod(uint periodMilliseconds);

	[DllImport("winmm.dll")]
	private static extern uint timeEndPeriod(uint periodMilliseconds);
}
