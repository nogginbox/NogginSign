using NogginSign.Protocols.Exceptions;
using System;
using System.Diagnostics.Contracts;

namespace NogginSign.Protocols.Alpha;

/// <summary>
/// Connects to the NogginSign emulator, which shows a sign on this computer's screen. Use it in place of <see cref="Sign"/>
/// to try things without a real sign. The emulator is a separate app, and needs to be running.
/// </summary>
public sealed class EmulatorSign : ISign, IDisposable
{
	/// <summary>This must be the same as the name in the emulator</summary>
	private const string DefaultPipeName = "NogginSign.Emulator";

	/// <summary>What the emulator sends first if it is free, and not in use by another app</summary>
	private const byte Ready = 0x06;

	private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(1);

	/// <summary>The emulator waits a little for another app to finish, so this is longer than that</summary>
	private static readonly TimeSpan ReadyTimeout = TimeSpan.FromSeconds(5);

	private readonly string _pipeName;

	private SignConversation _conversation;

	public EmulatorSign()
		: this(DefaultPipeName)
	{
	}

	internal EmulatorSign(string pipeName)
	{
		_pipeName = pipeName;
	}

	/// <summary>
	/// Are we connected to the emulator. If the emulator closes, this can stay true until something is sent.
	/// </summary>
	public bool Connected => _conversation != null && _conversation.IsOpen;

	/// <summary>
	/// Connects to the emulator, which only one app can use at a time
	/// </summary>
	/// <exception cref="NogginSignConnectionException">The emulator isn't running, or another app is using it</exception>
	public void Connect()
	{
		Disconnect();

		PipeLink link;
		try
		{
			link = new PipeLink(_pipeName, ConnectTimeout);
		}
		catch (TimeoutException ex)
		{
			throw new NogginSignConnectionException("The sign emulator isn't running. Start it and try again.", ex);
		}
		catch (Exception ex) when (SignConversation.IsLinkException(ex))
		{
			throw new NogginSignConnectionException($"Could not connect to the sign emulator. {ex.Message}", ex);
		}

		try
		{
			if (link.ReadByte(ReadyTimeout) != Ready)
			{
				throw new NogginSignConnectionException("Another app is using the sign emulator");
			}
		}
		catch (Exception ex)
		{
			link.Dispose();
			if (SignConversation.IsLinkException(ex))
			{
				throw new NogginSignConnectionException($"Could not connect to the sign emulator. {ex.Message}", ex);
			}
			throw;
		}

		_conversation = new SignConversation(link);
	}

	/// <inheritdoc />
	public string Send(ISignCommand command)
	{
		Contract.Requires(command != null);
		CheckConnected();
		return _conversation.Send(command);
	}

	/// <inheritdoc />
	public TResult Read<TResult>(ISignRequest<TResult> request)
	{
		Contract.Requires(request != null);
		CheckConnected();
		return _conversation.Read(request);
	}

	/// <summary>
	/// Closes the connection to the emulator. It can be opened again with <see cref="Connect"/>.
	/// </summary>
	public void Disconnect()
	{
		_conversation?.Dispose();
		_conversation = null;
	}

	/// <inheritdoc />
	public void Dispose()
	{
		Disconnect();
	}

	private void CheckConnected()
	{
		if (!Connected)
		{
			throw new NogginSignConnectionException("The sign emulator is not connected");
		}
	}
}
