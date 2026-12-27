using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace B3RHub.Core;

public sealed class Player : IDisposable
{
	private readonly object _gate = new object();

	private readonly AutoResetEvent _wake = new AutoResetEvent(initialState: false);

	private readonly KeySender _keys = new KeySender();

	private readonly TargetWindow _target = new TargetWindow();

	private readonly Thread _thread;

	private readonly nint _timer;

	private List<PlayEvent> _events = new List<PlayEvent>();

	private int _next;

	private double _duration;

	private double _anchorPosition;

	private long _anchorTicks;

	private double _speed = 1.0;

	private bool _playing;

	private bool _quit;

	public volatile bool RobloxOnly = true;

	public bool IsPlaying
	{
		get
		{
			lock (_gate)
			{
				return _playing;
			}
		}
	}

	public double Position
	{
		get
		{
			lock (_gate)
			{
				return PositionNow();
			}
		}
	}

	public double Speed
	{
		get
		{
			lock (_gate)
			{
				return _speed;
			}
		}
		set
		{
			lock (_gate)
			{
				SetAnchor(PositionNow());
				_speed = Math.Clamp(value, 0.25, 2.0);
			}
		}
	}

	public event Action? Finished;

	public event Action<PauseReason>? Paused;

	public Player()
	{
		_timer = Native.CreateWaitableTimerExW(IntPtr.Zero, null, 2u, 2031619u);
		_thread = new Thread(Run)
		{
			IsBackground = true,
			Priority = ThreadPriority.Highest,
			Name = "Player"
		};
		_thread.Start();
	}

	public void SetEvents(List<PlayEvent> events, double duration, double? position)
	{
		lock (_gate)
		{
			if (!position.HasValue || events.Count == 0)
			{
				_playing = false;
			}
			_events = events;
			_duration = duration;
			MoveTo(Math.Clamp(position.GetValueOrDefault(), 0.0, duration));
		}
		_wake.Set();
	}

	public void Play()
	{
		lock (_gate)
		{
			if (_playing || _events.Count == 0)
			{
				return;
			}
			double position = ((_anchorPosition >= _duration) ? 0.0 : _anchorPosition);
			_playing = true;
			MoveTo(position);
		}
		_wake.Set();
	}

	public void Pause()
	{
		lock (_gate)
		{
			if (!_playing)
			{
				return;
			}
			PauseNow();
		}
		Paused?.Invoke(PauseReason.User);
	}

	public void Stop()
	{
		lock (_gate)
		{
			_playing = false;
			MoveTo(0.0);
		}
	}

	public void Seek(double seconds)
	{
		lock (_gate)
		{
			MoveTo(Math.Clamp(seconds, 0.0, _duration));
		}
		_wake.Set();
	}

	private void Run()
	{
		while (true)
		{
			double seconds = 0.0;
			bool flag = false;
			bool flag2 = false;
			bool flag3 = false;
			lock (_gate)
			{
				if (_quit)
				{
					break;
				}
				if (!_playing)
				{
					flag = true;
				}
				else if (!_target.CanReceiveKeys(RobloxOnly))
				{
					PauseNow();
					flag3 = true;
				}
				else
				{
					double num = PositionNow();
					while (_next < _events.Count && _events[_next].Time <= num)
					{
						int i;
						for (i = _next + 1; i < _events.Count && _events[i].Time == _events[_next].Time; i++)
						{
						}
						_keys.Send(_events, _next, i);
						_next = i;
					}
					if (_next >= _events.Count)
					{
						_playing = false;
						MoveTo(0.0);
						flag2 = true;
					}
					else
					{
						seconds = (_events[_next].Time - PositionNow()) / _speed;
					}
				}
			}
			if (flag2)
			{
				Finished?.Invoke();
			}
			else if (flag3)
			{
				Paused?.Invoke(PauseReason.LostFocus);
			}
			else if (flag)
			{
				_wake.WaitOne();
			}
			else
			{
				WaitPrecisely(seconds);
			}
		}
	}

	private void WaitPrecisely(double seconds)
	{
		double num = Math.Min(seconds - 0.001, 0.01);
		if (num > 0.0005)
		{
			long dueTime = -(long)(num * 10000000.0);
			if (_timer != IntPtr.Zero && Native.SetWaitableTimer(_timer, ref dueTime, 0, IntPtr.Zero, IntPtr.Zero, resume: false))
			{
				Native.WaitForSingleObject(_timer, 100u);
			}
			else
			{
				Thread.Sleep(1);
			}
		}
		else if (seconds > 0.0)
		{
			Thread.SpinWait(50);
		}
	}

	private double PositionNow()
	{
		if (_playing)
		{
			return _anchorPosition + Stopwatch.GetElapsedTime(_anchorTicks).TotalSeconds * _speed;
		}
		return _anchorPosition;
	}

	private void SetAnchor(double position)
	{
		_anchorPosition = position;
		_anchorTicks = Stopwatch.GetTimestamp();
	}

	private void PauseNow()
	{
		double position = PositionNow();
		_playing = false;
		MoveTo(position);
	}

	private void MoveTo(double position)
	{
		_keys.ReleaseAll();
		int num = 0;
		int num2 = _events.Count;
		while (num < num2)
		{
			int num3 = (num + num2) / 2;
			if (_events[num3].Time < position)
			{
				num = num3 + 1;
			}
			else
			{
				num2 = num3;
			}
		}
		_next = num;
		if (_playing)
		{
			for (int num4 = num - 1; num4 >= 0; num4--)
			{
				EventKind kind = _events[num4].Kind;
				if ((uint)(kind - 1) <= 1u)
				{
					if (_events[num4].Kind == EventKind.PedalDown && _target.CanReceiveKeys(RobloxOnly))
					{
						_keys.SetPedalNow(down: true);
					}
					break;
				}
			}
		}
		SetAnchor(position);
	}

	public void Dispose()
	{
		lock (_gate)
		{
			_quit = true;
			_playing = false;
			_keys.ReleaseAll();
		}
		_wake.Set();
		_thread.Join(1000);
		if (_timer != IntPtr.Zero)
		{
			Native.CloseHandle(_timer);
		}
	}
}
