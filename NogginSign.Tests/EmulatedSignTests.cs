using NogginSign.Emulator;
using NogginSign.Protocols;
using NogginSign.Protocols.Alpha;
using NogginSign.Protocols.Alpha.Constants;
using NogginSign.Protocols.Exceptions;
using System;
using System.Linq;
using System.Text;
using Xunit;
using ProtocolPacket = NogginSign.Protocols.Alpha.Packet;

namespace NogginSign.Tests;

/// <summary>
/// Sends the library's commands to the emulator, and reads the replies with the library
/// </summary>
public class EmulatedSignTests
{
	private DateTime _now = new(2026, 12, 31, 10, 0, 0);
	private readonly EmulatedSign _sign;

	public EmulatedSignTests()
	{
		_sign = new EmulatedSign(() => _now);
	}

	[Fact]
	public void Priority_message_reads_back_the_same()
	{
		var text = $"{Colors.RED}a_b {Charsets.WIDE_ON}c";
		Send(new SignText(text, position: Position.TopLine, mode: Mode.SpecialSnow, priority: true));

		var read = Read(new ReadText(priority: true));
		Assert.Equal(text, read.Text);
		Assert.Equal(Position.TopLine, read.Position);
		Assert.Equal(Mode.SpecialSnow, read.Mode);
	}

	[Fact]
	public void Priority_message_hides_the_others_until_it_is_cleared()
	{
		Send(new SignText("Stored", mode: Mode.NormalHold));
		Send(new SignText("Priority", mode: Mode.NormalHold, priority: true));
		Assert.Equal(["\u001B0bPriority"], _sign.GetTextsToShow());

		Send(new SignText(null, priority: true));
		Assert.Equal(["\u001B0bStored"], _sign.GetTextsToShow());
	}

	[Fact]
	public void Stores_texts_and_shows_them_in_the_run_sequence()
	{
		var first = new SignText("First", "A", mode: Mode.NormalHold);
		var second = new SignText("Second", "B", mode: Mode.NormalRollLeft);
		Send(new AllocateMemory(first, second));
		Send(first);
		Send(second);
		Send(new SetRunSequence(new[] { second, first }));

		Assert.Equal(["\u001B0gSecond", "\u001B0bFirst"], _sign.GetTextsToShow());
		Assert.Equal(["B", "A"], Read(new ReadRunSequence()).Labels);

		// A text is 4 bytes bigger, for its position and mode
		var files = Read(new ReadMemoryConfiguration());
		Assert.Equal(["A", "B"], files.Select(f => f.Label));
		Assert.All(files, f => Assert.Equal((MemoryFileType.Text, 68, true), (f.Type, f.Size, f.Locked)));
	}

	[Fact]
	public void String_can_change_without_restarting_the_display()
	{
		var value = new SignString("20", size: 10);
		var text = new SignText($"Now {value.InsertCode}");
		Send(new AllocateMemory(text, value));
		Send(value);
		Send(text);

		var version = _sign.Version;
		Send(new SignString("21", size: 10));

		Assert.Equal("21", Read(new ReadString()).Text);
		Assert.Equal(version, _sign.Version);
	}

	[Fact]
	public void Picture_is_stored_in_three_colors()
	{
		var picture = new SignPicture(["01234", "56780"], label: "B");
		Send(new AllocateMemory(new SignText("x"), picture));
		Send(picture);

		Assert.Equal(["01231", "23330"], _sign.FindFile('B', 'D').Rows);
		var file = Read(new ReadMemoryConfiguration()).Single(f => f.Label == "B");
		Assert.Equal((MemoryFileType.Picture, 0x0205), (file.Type, file.Size));
	}

	[Fact]
	public void Largest_picture_is_stored()
	{
		var picture = new SignPicture(Enumerable.Repeat(new string('3', 255), 31), label: "B");
		Send(new AllocateMemory(picture));
		Send(picture);

		Assert.Equal(picture.Rows, _sign.FindFile('B', 'D').Rows);
	}

	[Fact]
	public void Clock_can_be_set_and_moves_on()
	{
		Assert.Null(Read(new ReadDate()));

		var time = new DateTime(2027, 2, 6, 23, 59, 0); // Saturday
		Send(new SetTime(time));
		Send(new SetDate(time));
		Send(new SetDayOfWeek(time.DayOfWeek));
		Send(new SetTimeFormat(TimeFormat.TwentyFourHour));

		Assert.Equal(new TimeSpan(23, 59, 0), Read(new ReadTime()));
		Assert.Equal(time.Date, Read(new ReadDate()));
		Assert.Equal(DayOfWeek.Saturday, Read(new ReadDayOfWeek()));
		Assert.Equal(TimeFormat.TwentyFourHour, Read(new ReadTimeFormat()));
		Assert.Equal("23:59", _sign.FormatTime());
		Assert.Equal("06/02/27", _sign.FormatDate('1'));

		_now = _now.AddMinutes(1);
		Assert.Equal(TimeSpan.Zero, Read(new ReadTime()));
		Assert.Equal(DayOfWeek.Sunday, Read(new ReadDayOfWeek()));
		// The date has to be set each day
		Assert.Equal(time.Date, Read(new ReadDate()));
	}

	[Fact]
	public void Sign_details_can_be_read()
	{
		var info = Read(new ReadSignInfo());
		Assert.Equal("EMULATOR", info.Firmware);
		Assert.Equal(new TimeSpan(10, 0, 0), info.Time);
		Assert.False(info.SpeakerEnabled);
		Assert.False(Read(new ReadSpeakerEnabled()));
		Assert.Equal(0xFFFF, Read(new ReadMemoryPool()).Total);
		Assert.Null(Read(new ReadDimensions()));
		Assert.Null(Read(new ReadFirmwareVersions()));
	}

	[Fact]
	public void Sign_identity_gets_no_reply()
	{
		Assert.Null(Receive(new ReadSignIdentity().ToString()).Reply);
	}

	[Fact]
	public void Reset_and_beep_keep_the_messages_but_clearing_memory_does_not()
	{
		Send(new SignText("Hello", mode: Mode.NormalHold));
		Send(new Beep(frequency: 128, duration: 0.5, repeat: 2));
		Send(new SoftReset());
		Assert.Single(_sign.GetTextsToShow());

		Send(new ClearMemory());
		Assert.Empty(_sign.GetTextsToShow());
		Assert.Equal("", Read(new ReadText()).Text);
	}

	[Theory]
	[InlineData("_01Z00_02ABNot allocated_04")]
	[InlineData("_01Z00_02G1Not allocated_04")]
	[InlineData("_01Z00_02IB010110_0D_04")]
	[InlineData("_01Z00_02E$AAU00_04")]
	[InlineData("_01Z00_02E$AAU0044FFFFABL000A0000_04")]
	[InlineData("_01Z00_02E 2560_04")]
	[InlineData("_01Z00_02K_04")]
	[InlineData("_01Z00_02_04")]
	[InlineData("_01Z00_02A0a_z_04")] // A plain underscore
	[InlineData("_01Z00_02A0a__04")]
	public void Mistakes_are_reported_as_an_illegal_command_once(string packet)
	{
		Assert.NotNull(Receive(packet).Error);
		Assert.Equal(SerialErrors.IllegalCommand, Read(new ReadSerialErrors()));
		Assert.Equal(SerialErrors.None, Read(new ReadSerialErrors()));
	}

	[Fact]
	public void Text_that_is_too_long_is_left_empty()
	{
		var text = new SignText("Short", size: 10);
		Send(new AllocateMemory(text));
		Send(text);

		Assert.NotNull(Receive(new SignText(new string('x', 20)).ToString()).Error);
		Assert.Equal("", Read(new ReadText()).Text);
	}

	[Fact]
	public void Picture_must_be_the_size_that_was_allocated()
	{
		Send(new AllocateMemory(new SignPicture(["11", "11"], label: "B")));

		Assert.NotNull(Receive(new SignPicture(["111", "111"], label: "B").ToString()).Error);
	}

	[Theory]
	[InlineData("Z", true)]
	[InlineData("b", true)]
	[InlineData("2", true)]
	[InlineData("C", false)]
	public void Only_answers_to_its_own_type_codes(string type, bool answers)
	{
		var received = Receive($"_01{type}05_02F&_04");

		Assert.Equal(answers, received.Reply != null);
		Assert.Equal(SerialErrors.None, Read(new ReadSerialErrors()));
	}

	[Fact]
	public void Packets_can_arrive_in_pieces_or_together_with_noise_between()
	{
		var bytes = Encoding.ASCII.GetBytes($"noise{new SignText("One", priority: true)}\r\n{new SignText("Two", priority: true)}");

		Assert.Equal(2, _sign.Receive(bytes).Count);
		Assert.Equal(2, bytes.Sum(b => _sign.Receive([b]).Count));
		Assert.Equal("Two", Read(new ReadText(priority: true)).Text);
	}

	[Fact]
	public void Unfinished_packet_is_dropped_when_another_starts()
	{
		_sign.Receive(Encoding.ASCII.GetBytes("_01Z00_02A0Unfin"));
		Send(new SignText("Next", priority: true));

		Assert.Equal("Next", Read(new ReadText(priority: true)).Text);
	}

	[Fact]
	public void Reply_uses_the_format_of_the_request()
	{
		// 2026-12-31 is a Thursday
		Assert.Equal("_01000_02E&5_0300A5_04", Encoding.Latin1.GetString(Receive("_01Z00_02F&_04").Reply));
		Assert.Equal(new string('\0', 20) + "\u0001000\u0002E&5\u000300A5\u0004",
			Encoding.Latin1.GetString(Receive("\0\0\0\0\0\u0001Z00\u0002F&\u0004").Reply));
	}

	private void Send(ISignCommand command)
	{
		Assert.Null(Receive(command.ToString()).Error);
	}

	/// <summary>
	/// Sends a request in the same way as <see cref="Sign.Read"/>
	/// </summary>
	private TResult Read<TResult>(ISignRequest<TResult> request)
	{
		var reply = Receive(ProtocolPacket.ToOneByteFormat(request.ToString())).Reply;
		return request.ParseReply(reply ?? throw new NogginSignReplyException("The sign did not reply"));
	}

	private ReceivedPacket Receive(string packet)
	{
		return Assert.Single(_sign.Receive(Encoding.ASCII.GetBytes(packet)));
	}
}
