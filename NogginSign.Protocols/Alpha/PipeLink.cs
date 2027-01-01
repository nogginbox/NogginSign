using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading.Tasks;

namespace NogginSign.Protocols.Alpha;

/// <summary>
/// Carries bytes to and from the sign emulator on a named pipe
/// </summary>
internal sealed class PipeLink : ISignLink
{
	private static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(3);

	private readonly NamedPipeClientStream _pipe;
	private readonly byte[] _buffer = new byte[4096];
	private int _count;
	private int _position;

	/// <summary>
	/// The read that is in progress. A pipe has no read timeout, so this carries on after one and the next read uses it.
	/// </summary>
	private Task<int> _reading;

	/// <summary>
	/// Connects to the pipe. Throws a <see cref="TimeoutException"/> if nothing is listening on it.
	/// </summary>
	public PipeLink(string pipeName, TimeSpan timeout)
	{
		_pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
		try
		{
			_pipe.Connect((int)timeout.TotalMilliseconds);
		}
		catch
		{
			_pipe.Dispose();
			throw;
		}
	}

	public string Name => "the sign emulator";

	/// <summary>
	/// The pipe only notices that the emulator has closed when it is used, so this keeps a read waiting to find out
	/// </summary>
	public bool IsOpen
	{
		get
		{
			if (!_pipe.IsConnected)
			{
				return false;
			}

			if (_position < _count)
			{
				return true;
			}

			_reading ??= StartReading();
			return !_reading.IsCompleted || (_reading.Status == TaskStatus.RanToCompletion && _reading.Result > 0);
		}
	}

	public void Write(string packet)
	{
		var bytes = Encoding.ASCII.GetBytes(packet);
		var writing = _pipe.WriteAsync(bytes, 0, bytes.Length);
		Wait(writing, WriteTimeout);
		writing.GetAwaiter().GetResult();
	}

	public void DiscardReceived()
	{
		_position = _count = 0;
		while (_reading != null && _reading.IsCompleted)
		{
			FinishReading();
			_position = _count = 0;
			_reading = StartReading();
		}
	}

	public byte ReadByte(TimeSpan timeout)
	{
		if (_position == _count)
		{
			_reading ??= StartReading();
			Wait(_reading, timeout);
			FinishReading();
		}

		return _buffer[_position++];
	}

	public void Dispose()
	{
		_pipe.Dispose();
	}

	private Task<int> StartReading()
	{
		return _pipe.ReadAsync(_buffer, 0, _buffer.Length);
	}

	private void FinishReading()
	{
		var reading = _reading;
		_reading = null;
		_position = 0;
		_count = 0;
		_count = reading.GetAwaiter().GetResult();
		if (_count == 0)
		{
			throw new IOException("It has closed");
		}
	}

	/// <summary>
	/// Waits without throwing the task's own exception, which would be wrapped in another one
	/// </summary>
	private static void Wait(Task task, TimeSpan timeout)
	{
		if (!((IAsyncResult)task).AsyncWaitHandle.WaitOne(timeout))
		{
			throw new TimeoutException("It didn't respond in time");
		}
	}
}
