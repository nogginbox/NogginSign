using NogginSign.Emulator;
using NogginSign.Protocols;
using NogginSign.Protocols.Alpha;
using NogginSign.Protocols.Alpha.Constants;
using System;
using System.Linq;
using System.Text;
using Xunit;

namespace NogginSign.Tests;

public class SignDisplayTests
{
	private const int Red = 1;
	private const int Green = 2;
	private const int Amber = 3;

	private readonly EmulatedSign _sign = new(() => new DateTime(2026, 12, 31, 10, 5, 0));
	private readonly SignDisplay _display;

	public SignDisplayTests()
	{
		_display = new SignDisplay(_sign, 40, 16);
	}

	[Fact]
	public void Held_text_is_in_the_middle()
	{
		Send(new SignText($"{Colors.RED}Hi", mode: Mode.NormalHold, priority: true));

		AssertRows(4, """
			...............#...#..#..................
			...............#...#.....................
			...............#...#.##..................
			...............#####..#..................
			...............#...#..#..................
			...............#...#..#..................
			...............#...#.###.................
			""", Draw(0));
	}

	[Theory]
	[InlineData("Hi")]
	[InlineData("HI")]
	public void Five_high_font_only_has_capitals(string text)
	{
		// The normal font's code is 3, and the 5 high one's is 1
		Send(new SignText($"{Colors.RED}\u001a1{text}", mode: Mode.NormalHold, priority: true));

		AssertRows(4, """
			........................................
			........................................
			................#..#.###................
			................#..#..#.................
			................####..#.................
			................#..#..#.................
			................#..#.###................
			""", Draw(0));
	}

	[Theory]
	[InlineData('1')]
	[InlineData('2')]
	[InlineData(';')]
	[InlineData('>')]
	[InlineData('W')]
	public void Every_five_high_font_is_five_high(char font)
	{
		foreach (var character in Enumerable.Range('!', '~' - '!' + 1).Select(c => (char)c).Where(c => c != '_'))
		{
			Send(new SignText($"{Colors.RED}\u001a{font}{character}", mode: Mode.NormalHold, priority: true));

			Assert.False(IsLit(Draw(0), 0, 6), $"{character} is too high");
			Assert.True(IsLit(Draw(0), 6, 11), $"{character} is blank");
			Assert.False(IsLit(Draw(0), 11, 16), $"{character} is too low");
		}
	}

	[Fact]
	public void Nothing_is_shown_without_a_message()
	{
		Send(new ClearMemory());

		Assert.All(Draw(0), pixel => Assert.Equal(0, pixel));
	}

	[Fact]
	public void Two_lines_show_together_with_their_own_colors()
	{
		Send(SignText.FromSections(
		[
			new TextSection($"{Speeds.NO_HOLD}{Colors.RED}Top", Position.TopLine, Mode.NormalHold),
			new TextSection($"{Colors.GREEN}Low", Position.BottomLine, Mode.NormalHold)
		], priority: true));
		Draw(0);

		var frame = Draw(1);
		Assert.Equal([0, Red], GetColors(frame, 0, 8));
		Assert.Equal([0, Green], GetColors(frame, 8, 16));
	}

	[Fact]
	public void Heading_stays_while_the_bottom_line_changes()
	{
		Send(SignText.FromSections(
		[
			new TextSection($"{Colors.RED}Top", Position.TopLine, Mode.NormalHold),
			new TextSection($"{Colors.GREEN}One", Position.BottomLine, Mode.NormalHold),
			new TextSection($"{Colors.AMBER}Two", Position.BottomLine, Mode.NormalHold)
		], priority: true));

		// Each one is held for 3 seconds
		Assert.Equal([0], GetColors(Draw(0), 8, 16));
		Assert.Equal([0, Green], GetColors(Draw(4), 8, 16));
		Assert.Equal([0, Amber], GetColors(Draw(7), 8, 16));
		Assert.Equal([0, Red], GetColors(Draw(7), 0, 8));
	}

	[Fact]
	public void Long_text_is_split_between_words()
	{
		// Each word fits on a line, and two lines fit on the sign
		Send(new SignText("Every word shown", mode: Mode.NormalHold, priority: true));

		var first = Draw(0);
		var second = Draw(4);
		Assert.True(IsLit(first, 0, 8) && IsLit(first, 8, 16));
		Assert.True(!IsLit(second, 0, 4) && IsLit(second, 4, 11) && !IsLit(second, 12, 16));
	}

	[Fact]
	public void Rotating_text_goes_from_right_to_left()
	{
		Send(new SignText("Hi", mode: Mode.NormalRotate, priority: true));

		Assert.False(IsLit(Draw(0), 0, 16));
		Assert.True(GetLeft(Draw(0.25)) > GetLeft(Draw(0.4)));
		// It crosses the 40 columns, and its own 9, at 80 a second
		Assert.True(IsLit(Draw(0.58), 0, 16));
	}

	[Theory]
	[MemberData(nameof(Modes))]
	public void Every_mode_starts_and_ends_properly(Mode mode)
	{
		Send(SignText.FromSections(
		[
			new TextSection($"{Colors.RED}AAAAA", Position.Fill, Mode.NormalHold),
			new TextSection($"{Colors.GREEN}BBBBB", Position.Fill, mode)
		], priority: true));

		Draw(0);
		if (mode is Mode.NormalRotate or Mode.NormalCompressedRotate)
		{
			Assert.Equal([0, Red], GetColors(Draw(3), 0, 16));
			return;
		}

		if (mode is not (Mode.NormalHold or Mode.NormalFlash))
		{
			Assert.Contains(Red, GetColors(Draw(3.01), 0, 16));
			Draw(3.3);
		}
		// This is after the transition, and before the flash mode turns off
		var time = mode == Mode.NormalFlash ? 3.1 : 3.7;
		Assert.Equal([0, Green], GetColors(Draw(time), 0, 16));
	}

	public static TheoryData<Mode> Modes => new(Enum.GetValues<Mode>());

	[Fact]
	public void Flashing_text_turns_off_and_on()
	{
		Send(new SignText($"{Charsets.FLASH_ON}A{Charsets.FLASH_OFF}B", mode: Mode.NormalHold, priority: true));

		var on = Draw(0.1).Count(p => p > 0);
		var off = Draw(0.6).Count(p => p > 0);
		Assert.True(off > 0 && off < on);
	}

	[Fact]
	public void Picture_is_drawn_between_words()
	{
		var picture = new SignPicture(["123", "010"], label: "B");
		var text = new SignText($"{Colors.RED}I{picture.InsertCode}I", mode: Mode.NormalHold);
		Send(new AllocateMemory(text, picture));
		Send(picture);
		Send(text);

		// Two characters that are 3 wide, a picture that is 3 wide, and two gaps
		var top = Draw(0).Skip(4 * 40).Take(40).ToArray();
		Assert.Equal([1, 1, 1, 0, 1, 2, 3, 0, 1, 1, 1], top.Skip(14).Take(11).Select(p => (int)p));
	}

	[Fact]
	public void Tall_picture_needs_a_full_height_font()
	{
		var picture = new SignPicture(Enumerable.Repeat("1", 16), label: "B");
		var small = new SignText(picture.InsertCode, mode: Mode.NormalHold);
		var tall = new SignText(Charsets.FULL_HEIGHT_STD + picture.InsertCode, mode: Mode.NormalHold);
		Send(new AllocateMemory(small, picture));
		Send(picture);

		Send(small);
		Assert.Equal(8, Draw(0).Count(p => p > 0));
		Send(tall);
		Assert.Equal(16, Draw(1).Count(p => p > 0));
	}

	[Fact]
	public void String_and_clock_are_drawn_in_the_text()
	{
		var value = new SignString("20");
		var text = new SignText($"{Colors.RED}{value.InsertCode}", mode: Mode.NormalHold);
		Send(new AllocateMemory(text, value));
		Send(value);
		Send(text);
		var before = Draw(0);

		Send(new SignString("21"));
		var after = Draw(0.1);
		Assert.NotEqual(before, after);

		// These give the same picture as the plain text
		AssertSame("21", after);
		Send(new SetTimeFormat(TimeFormat.TwentyFourHour));
		Send(new SignText(Colors.RED + ClockCodes.TIME, mode: Mode.NormalHold, priority: true));
		AssertSame("10:05", Draw(1));
	}

	[Fact]
	public void Full_height_and_wide_fonts_are_bigger()
	{
		Send(new SignText($"{Charsets.WIDE_ON}I", mode: Mode.NormalHold, priority: true));
		Assert.Equal(6, 40 - (2 * GetLeft(Draw(0))));

		Send(new SignText($"{Charsets.FULL_HEIGHT_STD}I", mode: Mode.NormalHold, priority: true));
		var frame = Draw(1);
		Assert.True(IsLit(frame, 1, 2) && IsLit(frame, 14, 15));
	}

	[Theory]
	[InlineData(16, 8)]
	[InlineData(24, 8)]
	[InlineData(192, 16)]
	[InlineData(300, 32)]
	public void Works_at_other_sizes(int width, int height)
	{
		var display = new SignDisplay(_sign, width, height);
		var fonts = new[] { "", Charsets.FIVE_HIGH_STD, Charsets.TEN_HIGH_STD, Charsets.FULL_HEIGHT_STD };
		var time = 0.0;
		foreach (var font in fonts)
		{
			foreach (var position in Enum.GetValues<Position>())
			{
				Send(new SignText($"{font}Hello world\r2", position: position, priority: true));
				var isLit = false;
				for (var i = 0; i < 100; i++)
				{
					time += 0.1;
					var frame = display.Draw(TimeSpan.FromSeconds(time)).Pixels;
					Assert.Equal(width * height, frame.Length);
					isLit |= frame.Any(p => p > 0);
				}
				Assert.True(isLit);
			}
		}
	}

	[Fact]
	public void Picture_wider_than_the_sign_is_cut_off()
	{
		var picture = new SignPicture([new string('1', 100)], label: "B");
		var text = new SignText(picture.InsertCode, mode: Mode.NormalHold);
		Send(new AllocateMemory(text, picture));
		Send(picture);
		Send(text);

		Assert.Equal(40, Draw(0).Count(p => p > 0));
	}

	[Fact]
	public void Carries_on_after_not_being_drawn_for_a_long_time()
	{
		Send(new SignText($"{Speeds.NO_HOLD}Hi", mode: Mode.NormalHold, priority: true));
		Draw(0);

		Draw(100_000);
		Assert.True(IsLit(Draw(100_000.01), 0, 16));
	}

	[Fact]
	public void Messages_are_kept_when_the_size_changes()
	{
		Send(new SignText($"{Colors.RED}Hi", mode: Mode.NormalHold, priority: true));
		Draw(0);

		_display.Resize(64, 8);

		var frame = _display.Draw(TimeSpan.FromSeconds(0.1));
		Assert.Equal((64, 8, 64 * 8), (frame.Width, frame.Height, frame.Pixels.Length));
		Assert.Equal(new[] { 0, Red }, frame.Pixels.Select(p => (int)p).Distinct().Order());
	}

	[Fact]
	public void Message_moves_to_the_middle_of_the_new_size()
	{
		Send(new SignText($"{Colors.RED}Hi", mode: Mode.NormalHold, priority: true));
		var before = Draw(0);

		_display.Resize(100, 32);
		_display.Draw(TimeSpan.FromSeconds(1));
		_display.Resize(40, 16);

		Assert.Equal(before, Draw(2));
	}

	[Theory]
	[InlineData(15, 16)]
	[InlineData(513, 16)]
	[InlineData(40, 7)]
	[InlineData(40, 65)]
	public void Size_must_be_in_range(int width, int height)
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => _display.Resize(width, height));
		Assert.Equal((40, 16), (_display.Width, _display.Height));
	}

	private byte[] Draw(double seconds)
	{
		return _display.Draw(TimeSpan.FromSeconds(seconds)).Pixels;
	}

	private void Send(ISignCommand command)
	{
		Assert.Null(Assert.Single(_sign.Receive(Encoding.ASCII.GetBytes(command.ToString()))).Error);
	}

	private static void AssertSame(string text, byte[] frame)
	{
		var sign = new EmulatedSign();
		sign.Receive(Encoding.ASCII.GetBytes(new SignText(Colors.RED + text, mode: Mode.NormalHold, priority: true).ToString()));
		Assert.Equal(new SignDisplay(sign, 40, 16).Draw(TimeSpan.Zero).Pixels, frame);
	}

	private static void AssertRows(int top, string expected, byte[] frame)
	{
		var rows = expected.Split('\n').Select(row => row.Trim());
		var actual = frame.Chunk(40).Skip(top).Take(7).Select(row => string.Concat(row.Select(p => p > 0 ? '#' : '.')));
		Assert.Equal(rows.Select(row => row[..40]), actual);
	}

	private static int[] GetColors(byte[] frame, int top, int bottom)
	{
		return frame.Skip(top * 40).Take((bottom - top) * 40).Select(p => (int)p).Distinct().Order().ToArray();
	}

	private static bool IsLit(byte[] frame, int top, int bottom)
	{
		return GetColors(frame, top, bottom).Any(color => color > 0);
	}

	private static int GetLeft(byte[] frame)
	{
		return Enumerable.Range(0, 40).First(x => Enumerable.Range(0, 16).Any(y => frame[(y * 40) + x] > 0));
	}
}
