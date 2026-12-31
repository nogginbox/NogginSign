using NogginSign.Protocols.Exceptions;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace NogginSign.Protocols.Alpha;

/// <summary>
/// Sends commands to a sign and reads its replies, with the pauses that a real sign needs
/// </summary>
internal sealed class SignConversation : IDisposable
{
	/// <summary>
	/// How long to wait for each byte of a reply after it has started
	/// </summary>
	private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(3);

	/// <summary>
	/// How long the sign needs after its memory is cleared or allocated, before anything else is sent
	/// </summary>
	private const int ClearMemoryDelayMilliseconds = 1000;

	/// <summary>
	/// How long the sign needs between the size of a picture and its first row. The manual says at least 100.
	/// </summary>
	private const int PictureDelayMilliseconds = 150;

	private readonly ISignLink _link;

	public SignConversation(ISignLink link)
	{
		_link = link;
	}

	public bool IsOpen => _link.IsOpen;

	/// <summary>
	/// Does the same as <see cref="ISign.Send"/>
	/// </summary>
	public string Send(ISignCommand command)
	{
		var commandText = command.ToString();
		if (command is SignPicture picture)
		{
			Write(commandText.Substring(0, picture.RowsIndex));
			Thread.Sleep(PictureDelayMilliseconds);
			Write(commandText.Substring(picture.RowsIndex));
		}
		else
		{
			Write(commandText);
		}

		if (command is ClearMemory || command is AllocateMemory)
		{
			Thread.Sleep(ClearMemoryDelayMilliseconds);
		}

		return commandText;
	}

	/// <summary>
	/// Does the same as <see cref="ISign.Read"/>
	/// </summary>
	public TResult Read<TResult>(ISignRequest<TResult> request)
	{
		try
		{
			// Anything already received is not the reply to this request
			_link.DiscardReceived();
		}
		catch (Exception ex) when (IsLinkException(ex))
		{
			throw new NogginSignConnectionException($"Could not read from {_link.Name}. {ex.Message}", ex);
		}

		// The sign replies in the format of the request. In the 1-byte format, an underscore in a message can't be mistaken for a control code.
		Write(Packet.ToOneByteFormat(request.ToString()));
		return request.ParseReply(ReceiveReply(request.ReplyTimeout));
	}

	public void Dispose()
	{
		_link.Dispose();
	}

	/// <summary>
	/// Is this one of the exceptions that a link throws when it is missing, in use or not responding
	/// </summary>
	public static bool IsLinkException(Exception ex)
	{
		return ex is IOException
			|| ex is UnauthorizedAccessException
			|| ex is TimeoutException
			|| ex is InvalidOperationException
			|| ex is ArgumentException
			|| ex is PlatformNotSupportedException;
	}

	private void Write(string packet)
	{
		try
		{
			_link.Write(packet);
		}
		catch (Exception ex) when (IsLinkException(ex))
		{
			throw new NogginSignConnectionException($"Could not send to {_link.Name}. {ex.Message}", ex);
		}
	}

	/// <summary>
	/// Reads bytes until the end of a packet
	/// </summary>
	/// <param name="startTimeout">How long to wait for the first byte</param>
	private byte[] ReceiveReply(TimeSpan startTimeout)
	{
		var reply = new List<byte>();
		try
		{
			var timeout = startTimeout;
			byte value;
			do
			{
				value = _link.ReadByte(timeout);
				reply.Add(value);
				timeout = ReadTimeout;
			}
			while (value != Reply.EndOfTransmission);
		}
		catch (TimeoutException ex)
		{
			throw new NogginSignReplyException(reply.Count == 0
				? $"The sign on {_link.Name} did not reply"
				: $"The sign on {_link.Name} did not finish its reply. {Reply.Describe(reply.ToArray())}", ex);
		}
		catch (Exception ex) when (IsLinkException(ex))
		{
			throw new NogginSignConnectionException($"Could not read from {_link.Name}. {ex.Message}", ex);
		}

		return reply.ToArray();
	}
}
