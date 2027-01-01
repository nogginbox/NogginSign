using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;

namespace NogginSign.Emulator;

/// <summary>
/// Lets one app at a time connect to an <see cref="EmulatedSign"/>, using a named pipe
/// </summary>
public class EmulatorServer
{
	/// <summary>This must be the same as the name in EmulatorSign. macOS has a limit of about 100 characters for its path.</summary>
	public const string DefaultPipeName = "NogginSign.Emulator";

	/// <summary>Sent when an app connects, if it can use the sign</summary>
	private const byte Ready = 0x06;

	/// <summary>Sent when an app connects, if another one is using the sign</summary>
	private const byte Busy = 0x15;

	private const int MaxLogLength = 200;

	/// <summary>How long a new app waits for the one before it, which may have only just closed its connection</summary>
	private static readonly TimeSpan BusyTimeout = TimeSpan.FromSeconds(1);

	private readonly LinkedList<LogEntry> _log = new();
	private readonly string _pipeName;
	private readonly SemaphoreSlim _signInUse = new(1, 1);

	public EmulatorServer(EmulatedSign sign, string pipeName = DefaultPipeName)
	{
		Sign = sign;
		_pipeName = pipeName;
	}

	/// <summary>
	/// An app connected or disconnected, or something was added to the log. This can be raised on any thread.
	/// </summary>
	public event Action? Changed;

	public bool IsAppConnected { get; private set; }

	public EmulatedSign Sign { get; }

	/// <summary>
	/// The latest packets, with the newest first
	/// </summary>
	public IReadOnlyList<LogEntry> GetLog()
	{
		lock (_log)
		{
			return [.. _log];
		}
	}

	/// <summary>
	/// Empties the log. The sign keeps its messages.
	/// </summary>
	public void ClearLog()
	{
		lock (_log)
		{
			_log.Clear();
		}
		Changed?.Invoke();
	}

	/// <summary>
	/// Is there an emulator that already uses the pipe
	/// </summary>
	public static async Task<bool> IsRunningAsync(string pipeName = DefaultPipeName)
	{
		using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
		try
		{
			await pipe.ConnectAsync(200).ConfigureAwait(false);
			return true;
		}
		catch (Exception ex) when (ex is TimeoutException or IOException)
		{
			return false;
		}
		catch (UnauthorizedAccessException)
		{
			// Another user's emulator has the pipe
			return true;
		}
	}

	/// <summary>
	/// Accepts connections until this is cancelled
	/// </summary>
	public async Task RunAsync(CancellationToken cancellation)
	{
		var pipe = CreatePipe();
		try
		{
			while (true)
			{
				try
				{
					await pipe.WaitForConnectionAsync(cancellation).ConfigureAwait(false);
				}
				catch (IOException)
				{
					// The app closed its connection before it was accepted
					await pipe.DisposeAsync().ConfigureAwait(false);
					pipe = CreatePipe();
					continue;
				}

				// There is always another pipe waiting, so that a second app can be told that the sign is in use
				var connected = pipe;
				pipe = CreatePipe();
				_ = ServeAsync(connected, cancellation);
			}
		}
		catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
		{
		}
		finally
		{
			await pipe.DisposeAsync().ConfigureAwait(false);
		}
	}

	private NamedPipeServerStream CreatePipe()
	{
		return new NamedPipeServerStream(_pipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
			PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
	}

	private async Task ServeAsync(NamedPipeServerStream pipe, CancellationToken cancellation)
	{
		await using var _ = pipe.ConfigureAwait(false);
		try
		{
			if (!await _signInUse.WaitAsync(BusyTimeout, cancellation).ConfigureAwait(false))
			{
				await pipe.WriteAsync(new[] { Busy }, cancellation).ConfigureAwait(false);
				return;
			}

			try
			{
				await pipe.WriteAsync(new[] { Ready }, cancellation).ConfigureAwait(false);
				SetAppConnected(true);
				await ReceiveAsync(pipe, cancellation).ConfigureAwait(false);
			}
			finally
			{
				SetAppConnected(false);
				_signInUse.Release();
			}
		}
		catch (Exception ex) when (ex is IOException or OperationCanceledException)
		{
			// The app has gone, or the emulator is closing
		}
	}

	private async Task ReceiveAsync(NamedPipeServerStream pipe, CancellationToken cancellation)
	{
		var buffer = new byte[4096];
		int count;
		while ((count = await pipe.ReadAsync(buffer, cancellation).ConfigureAwait(false)) > 0)
		{
			foreach (var packet in Sign.Receive(buffer.AsSpan(0, count)))
			{
				AddToLog(packet);
				if (packet.Reply != null)
				{
					await pipe.WriteAsync(packet.Reply, cancellation).ConfigureAwait(false);
				}
			}
		}
	}

	private void AddToLog(ReceivedPacket packet)
	{
		lock (_log)
		{
			_log.AddFirst(new LogEntry(DateTime.Now, packet));
			if (_log.Count > MaxLogLength)
			{
				_log.RemoveLast();
			}
		}
		Changed?.Invoke();
	}

	private void SetAppConnected(bool isConnected)
	{
		if (IsAppConnected != isConnected)
		{
			IsAppConnected = isConnected;
			Changed?.Invoke();
		}
	}
}

public record LogEntry(DateTime Time, ReceivedPacket Packet);
