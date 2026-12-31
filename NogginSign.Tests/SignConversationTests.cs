using NogginSign.Protocols.Alpha;
using NogginSign.Protocols.Exceptions;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace NogginSign.Tests;

public class SignConversationTests
{
	private const string FridayReply = "\u0001000\u0002E&6\u000300A6\u0004";

	private readonly TestLink _link = new();
	private readonly SignConversation _conversation;

	public SignConversationTests()
	{
		_conversation = new SignConversation(_link);
	}

	[Fact]
	public void Command_is_sent_in_one_go()
	{
		var command = new SignText("Hello", priority: true);

		Assert.Equal(command.ToString(), _conversation.Send(command));
		Assert.Equal([command.ToString()], _link.Written.Select(w => w.Packet));
	}

	[Fact]
	public void Picture_has_a_pause_before_its_first_row()
	{
		var picture = new SignPicture(["11", "22"], label: "B");
		_conversation.Send(picture);

		Assert.Equal(["_01Z00_02IB0202", "11_0D22_0D_04"], _link.Written.Select(w => w.Packet));
		Assert.InRange(_link.Written[1].Time - _link.Written[0].Time, 100, 2000);
	}

	[Fact]
	public void Request_ignores_what_was_received_before_it()
	{
		_link.Received.Enqueue(0x04);
		_link.ReplyWith = FridayReply;

		Assert.Equal(DayOfWeek.Friday, _conversation.Read(new ReadDayOfWeek()));
		Assert.Equal("\0\0\0\0\0\u0001Z00\u0002F&\u0004", Assert.Single(_link.Written).Packet);
		Assert.All(_link.Timeouts, t => Assert.Equal(TimeSpan.FromSeconds(3), t));
	}

	[Fact]
	public void First_byte_can_have_a_longer_timeout()
	{
		var request = new ReadSignIdentity(highestAddress: 10);
		_link.ReplyWith = "\u0001";

		Assert.Throws<NogginSignReplyException>(() => _conversation.Read(request));
		Assert.Equal([request.ReplyTimeout, TimeSpan.FromSeconds(3)], _link.Timeouts);
	}

	[Theory]
	[InlineData("", "did not reply")]
	[InlineData("\u0001000", "did not finish its reply")]
	public void Missing_or_partial_reply_throws(string reply, string expected)
	{
		_link.ReplyWith = reply;

		var ex = Assert.Throws<NogginSignReplyException>(() => _conversation.Read(new ReadDayOfWeek()));
		Assert.Contains($"The sign on TEST {expected}", ex.Message);
	}

	[Fact]
	public void Link_problems_are_connection_exceptions()
	{
		_link.Error = new IOException("Unplugged");

		var ex = Assert.Throws<NogginSignConnectionException>(() => _conversation.Send(new SoftReset()));
		Assert.Equal("Could not send to TEST. Unplugged", ex.Message);
	}

	private sealed class TestLink : ISignLink
	{
		public string Name => "TEST";

		public bool IsOpen => true;

		public Exception Error { get; set; }

		public Queue<byte> Received { get; } = new();

		public string ReplyWith { get; set; } = "";

		public List<TimeSpan> Timeouts { get; } = new();

		public List<(string Packet, long Time)> Written { get; } = new();

		public void Write(string packet)
		{
			if (Error != null)
			{
				throw Error;
			}

			Written.Add((packet, Environment.TickCount64));
			foreach (var value in Encoding.Latin1.GetBytes(ReplyWith))
			{
				Received.Enqueue(value);
			}
		}

		public void DiscardReceived()
		{
			Received.Clear();
		}

		public byte ReadByte(TimeSpan timeout)
		{
			Timeouts.Add(timeout);
			return Received.TryDequeue(out var value) ? value : throw new TimeoutException();
		}

		public void Dispose()
		{
		}
	}
}
