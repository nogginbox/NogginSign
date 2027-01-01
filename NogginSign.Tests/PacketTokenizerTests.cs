using NogginSign.Emulator;
using NogginSign.Protocols;
using NogginSign.Protocols.Alpha;
using NogginSign.Protocols.Alpha.Constants;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Xunit;

namespace NogginSign.Tests;

public class PacketTokenizerTests
{
	[Fact]
	public void Two_line_message()
	{
		AssertTokens("[Z00 All signs] [A Write text] [0 Priority] [_1B\"b Top line, hold] [_09 No hold] [_1C1 Red] [Top] "
			+ "[_1B&b Bottom line, hold] [_1C2 Green] [Low line]",
			SignText.FromSections(
			[
				new TextSection($"{Speeds.NO_HOLD}{Colors.RED}Top", Position.TopLine, Mode.NormalHold),
				new TextSection($"{Colors.GREEN}Low line", Position.BottomLine, Mode.NormalHold)
			], priority: true));
	}

	[Fact]
	public void Text_is_shown_as_it_was_written()
	{
		var tokens = Split(new SignText("a_b", mode: Mode.NormalHold).ToString());

		Assert.Equal(new PacketToken(TokenKind.Text, "a_b"), tokens[^1]);
	}

	[Fact]
	public void Memory_strings_and_pictures()
	{
		var value = new SignString("20", size: 10);
		var picture = new SignPicture(["123", "010"], label: "B");
		var text = new SignText($"{value.InsertCode}{picture.InsertCode}", mode: Mode.SpecialSnow);

		AssertTokens("[Z00 All signs] [E Write special] [$ Set up memory] [AAU0044FFFF Text A, 68 bytes] [1BL000A0000 String 1, 10 bytes] "
			+ "[BDU02034000 Picture B, 2 high, 3 wide]", new AllocateMemory(text, value, picture));
		AssertTokens("[Z00 All signs] [G Write string] [1 Label] [20]", value);
		AssertTokens("[Z00 All signs] [I Write picture] [B Label] [0203 2 high, 3 wide] [123_0D010_0D Pixels]", picture);
		AssertTokens("[Z00 All signs] [A Write text] [A Label] [_1B0n2 Fill, snow] [_101 String 1] [_14B Picture B]", text);
		AssertTokens("[Z00 All signs] [E Write special] [. Run sequence] [T By time] [U Unlocked] [A Text]", new SetRunSequence(new[] { text }));
		AssertTokens("[Z00 All signs] [E Write special] [$ Clear memory]", new ClearMemory());
	}

	[Fact]
	public void Settings()
	{
		var time = new DateTime(2026, 12, 31, 20, 45, 0);
		AssertTokens("[Z00 All signs] [E Write special] [  Time] [2045 20:45]", new SetTime(time));
		AssertTokens("[Z00 All signs] [E Write special] [; Date] [123126 31 Dec 2026]", new SetDate(time));
		AssertTokens("[Z00 All signs] [E Write special] [& Day of the week] [5 Thursday]", new SetDayOfWeek(time.DayOfWeek));
		AssertTokens("[Z00 All signs] [E Write special] [' Time format] [M 24-hour]", new SetTimeFormat(TimeFormat.TwentyFourHour));
		AssertTokens("[Z00 All signs] [E Write special] [( Beep] [28052 Pitch 128, 0.5 seconds, 2 repeats]", new Beep(128, 0.5, 2));
		AssertTokens("[Z00 All signs] [E Write special] [, Reset]", new SoftReset());
	}

	[Fact]
	public void Every_request_is_known()
	{
		ISignCommand[] requests =
		[
			new ReadText(), new ReadString(), new ReadMemoryConfiguration(), new ReadRunSequence(), new ReadTime(), new ReadDate(),
			new ReadDayOfWeek(), new ReadTimeFormat(), new ReadSpeakerEnabled(), new ReadSignInfo(), new ReadMemoryPool(),
			new ReadSerialErrors(), new ReadDimensions(), new ReadFirmwareVersions(), new ReadSignIdentity()
		];

		Assert.All(requests, request => AssertKnown(Split(request.ToString()), 3));
	}

	[Fact]
	public void Every_mode_and_position_is_known()
	{
		foreach (var mode in Enum.GetValues<Mode>())
		{
			foreach (var position in Enum.GetValues<Position>())
			{
				AssertKnown(Split(new SignText("x", position: position, mode: mode).ToString()), 5);
			}
		}
	}

	[Theory]
	[InlineData(typeof(Colors))]
	[InlineData(typeof(Charsets))]
	[InlineData(typeof(Speeds))]
	[InlineData(typeof(Characters))]
	[InlineData(typeof(Counters))]
	public void Every_code_in_the_library_is_known(Type constants)
	{
		var codes = constants.GetFields(BindingFlags.Public | BindingFlags.Static).Select(field => (string)field.GetValue(null)).ToList();

		Assert.NotEmpty(codes);
		Assert.All(codes, code => AssertKnown(Split(new SignText(code + "x", mode: Mode.NormalHold).ToString()), 6));
	}

	[Theory]
	[InlineData("_01Z00_02A0a_z_04", "[Z00 All signs] [A Write text] [0 Priority] [a] [_ Not a control code] [z]", "Z00_02A0a_z")]
	[InlineData("_01Z00_02A0a_1z_04", "[Z00 All signs] [A Write text] [0 Priority] [a] [_ Not a control code] [1z]", "Z00_02A0a_1z")]
	[InlineData("_01Z00_02A0a__04", "[Z00 All signs] [A Write text] [0 Priority] [a] [_ Not a control code]", "Z00_02A0a_")]
	[InlineData("_01Z00_02A0_1B9bHi_04", "[Z00 All signs] [A Write text] [0 Priority] [_1B9b Unknown code] [Hi]", "Z00_02A0_1B9bHi")]
	[InlineData("_01b05_02K1_04", "[b05 Type b, address 05] [K1 Unknown command]", "b05_02K1")]
	[InlineData("_01Z00_02E 2560_04", "[Z00 All signs] [E Write special] [  Time] [2560 Not valid]", "Z00_02E 2560")]
	[InlineData("_01Z00_02E$AAU00_04", "[Z00 All signs] [E Write special] [$ Set up memory] [AAU00 Not valid]", "Z00_02E$AAU00")]
	[InlineData("_01Z00_02A0Hi_03012C_04", "[Z00 All signs] [A Write text] [0 Priority] [Hi] [_03012C Checksum, not checked]", "Z00_02A0Hi_03012C")]
	public void Mistakes_and_unusual_packets(string sent, string expected, string contents)
	{
		var packet = Receive(sent);

		Assert.Equal(expected, Format(packet.Tokens));
		Assert.Equal(contents, packet.Contents);
	}

	[Fact]
	public void Packets_that_end_early_do_not_fail()
	{
		var packets = new ISignCommand[]
		{
			SignText.FromSections([new TextSection($"{Colors.RED}a{Charsets.WIDE_ON}b{ClockCodes.TIME}"), new TextSection("b", mode: Mode.SpecialSnow)]),
			new SignPicture(["12"]), new AllocateMemory(new SignText("x"), new SignString("y")), new Beep(), new SetRunSequence(new[] { new SignText("x") })
		};
		foreach (var contents in packets.Select(p => Receive(p.ToString()).Contents))
		{
			var decoded = contents.Replace("_02", "\u0002").Replace("_1B", "\u001B").Replace("_1C", "\u001C").Replace("_1D", "\u001D");
			for (var length = 0; length <= decoded.Length; length++)
			{
				var sign = new EmulatedSign();
				sign.Receive(Encoding.Latin1.GetBytes($"\u0001{decoded[..length]}\u0004"));
				new SignDisplay(sign).Draw(TimeSpan.Zero);
			}
		}
	}

	private static void AssertTokens(string expected, ISignCommand command)
	{
		Assert.Equal(expected, Format(Split(command.ToString())));
	}

	private static void AssertKnown(IReadOnlyList<PacketToken> tokens, int count)
	{
		Assert.DoesNotContain(tokens, t => t.Kind == TokenKind.Unknown);
		Assert.True(tokens.Count >= count, Format(tokens));
	}

	private static string Format(IEnumerable<PacketToken> tokens)
	{
		return string.Join(" ", tokens.Select(t => t.Meaning == null ? $"[{t.Code}]" : $"[{t.Code} {t.Meaning}]"));
	}

	private static IReadOnlyList<PacketToken> Split(string packet)
	{
		return Receive(packet).Tokens;
	}

	private static ReceivedPacket Receive(string packet)
	{
		return Assert.Single(new EmulatedSign().Receive(Encoding.ASCII.GetBytes(packet)));
	}
}
