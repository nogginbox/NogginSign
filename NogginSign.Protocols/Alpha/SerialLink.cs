using System;
using System.IO;
using System.IO.Ports;

namespace NogginSign.Protocols.Alpha;

/// <summary>
/// Carries bytes to and from a sign on a serial port
/// </summary>
internal sealed class SerialLink : ISignLink
{
	private const int WriteTimeoutMilliseconds = 3000;

	private readonly SerialPort _port;

	/// <summary>
	/// Opens the port
	/// </summary>
	public SerialLink(string portName)
	{
		_port = new SerialPort(portName, 38400, Parity.None, 8, StopBits.One)
		{
			WriteTimeout = WriteTimeoutMilliseconds
		};

		try
		{
			_port.Open();
		}
		catch
		{
			_port.Dispose();
			throw;
		}
	}

	public string Name => _port.PortName;

	public bool IsOpen => _port.IsOpen;

	public void Write(string packet)
	{
		_port.Write(packet);
	}

	public void DiscardReceived()
	{
		_port.DiscardInBuffer();
	}

	public byte ReadByte(TimeSpan timeout)
	{
		_port.ReadTimeout = (int)timeout.TotalMilliseconds;

		// SerialPort's text methods are not used because they change bytes that are not ASCII
		var value = _port.ReadByte();
		if (value < 0)
		{
			throw new IOException("The port was closed");
		}
		return (byte)value;
	}

	public void Dispose()
	{
		_port.Dispose();
	}
}
