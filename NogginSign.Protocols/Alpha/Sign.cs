using NogginSign.Protocols.Exceptions;
using System;
using System.Diagnostics.Contracts;
using System.IO.Ports;

namespace NogginSign.Protocols.Alpha;

public sealed class Sign : ISign, IDisposable
{
	private readonly string _portName;

	private SignConversation _conversation;

	/// <param name="portName">The serial port the sign is on, such as COM6. The first port found is used if this is not set.</param>
	public Sign(string portName = null)
	{
		_portName = portName;
	}

	/// <summary>
	/// Are we connected via USB serial to a sign
	/// </summary>
	public bool Connected => _conversation != null && _conversation.IsOpen;

	/// <inheritdoc />
	public void Connect()
	{
		Disconnect();

		var portName = _portName ?? FindFirstPortName();
		try
		{
			_conversation = new SignConversation(new SerialLink(portName));
		}
		catch (Exception ex) when (SignConversation.IsLinkException(ex))
		{
			throw new NogginSignConnectionException($"Could not open {portName}. {ex.Message}", ex);
		}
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
	/// Closes the connection to the sign. It can be opened again with <see cref="Connect"/>.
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
			throw new NogginSignConnectionException("No sign is connected");
		}
	}

	private static string FindFirstPortName()
	{
		string[] availablePorts;
		try
		{
			availablePorts = SerialPort.GetPortNames();
		}
		catch (PlatformNotSupportedException ex)
		{
			throw new NogginSignConnectionException("Serial ports are not supported on this platform", ex);
		}

		if (availablePorts.Length == 0)
		{
			throw new NogginSignConnectionException("No COM Port devices found");
		}

		return availablePorts[0];
	}
}
