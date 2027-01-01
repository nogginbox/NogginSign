using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace NogginSign.Emulator;

/// <summary>
/// Splits a packet into parts and says what each one means. See docs/protocol.md.
/// This only describes the packet. <see cref="EmulatedSign"/> decides whether to accept it.
/// </summary>
internal static class PacketTokenizer
{
	private static readonly Dictionary<char, string> Positions = new()
	{
		[' '] = "Middle line", ['"'] = "Top line", ['&'] = "Bottom line", ['0'] = "Fill", ['1'] = "Left", ['2'] = "Right",
	};

	private static readonly Dictionary<string, string> Modes = new()
	{
		["a"] = "Rotate", ["b"] = "Hold", ["c"] = "Flash", ["e"] = "Roll up", ["f"] = "Roll down", ["g"] = "Roll left",
		["h"] = "Roll right", ["i"] = "Wipe up", ["j"] = "Wipe down", ["k"] = "Wipe left", ["l"] = "Wipe right", ["m"] = "Scroll",
		["o"] = "Automatic", ["p"] = "Roll in", ["q"] = "Roll out", ["r"] = "Wipe in", ["s"] = "Wipe out",
		["t"] = "Compressed rotate", ["u"] = "Explode", ["v"] = "Clock",
		["n0"] = "Twinkle", ["n1"] = "Sparkle", ["n2"] = "Snow", ["n3"] = "Interlock", ["n4"] = "Switch", ["n5"] = "Slide",
		["n6"] = "Spray", ["n7"] = "Starburst", ["n8"] = "Welcome", ["n9"] = "Slot machine", ["nA"] = "News flash",
		["nB"] = "Trumpet", ["nC"] = "Cycle colours", ["nS"] = "Thank you", ["nU"] = "No smoking",
		["nV"] = "Don't drink and drive", ["nW"] = "Running animal or fish", ["nX"] = "Fireworks",
		["nY"] = "Turbo car or balloons", ["nZ"] = "Cherry bomb",
	};

	private static readonly Dictionary<char, (string Name, string? Led)> Colors = new()
	{
		['1'] = ("Red", "red"), ['2'] = ("Green", "green"), ['3'] = ("Amber", "amber"), ['4'] = ("Dim red", "red"),
		['5'] = ("Dim green", "green"), ['6'] = ("Brown", "amber"), ['7'] = ("Orange", "amber"), ['8'] = ("Yellow", "amber"),
		['9'] = ("Rainbow 1", null), ['A'] = ("Rainbow 2", null), ['B'] = ("Mixed colours", null), ['C'] = ("Automatic colour", null),
		['Y'] = ("RGB shadow, not supported", null), ['Z'] = ("RGB, not supported", null),
	};

	private static readonly Dictionary<char, string> Fonts = new()
	{
		['1'] = "5 high", ['2'] = "5 high stroke", ['3'] = "7 high", ['4'] = "7 high stroke", ['5'] = "7 high fancy",
		['6'] = "10 high", ['7'] = "7 high shadow", ['8'] = "Full height fancy", ['9'] = "Full height", [':'] = "7 high fancy shadow",
		[';'] = "5 high wide", ['<'] = "7 high wide", ['='] = "7 high fancy wide", ['>'] = "5 high wide stroke",
		['W'] = "5 high custom", ['X'] = "7 high custom", ['Y'] = "10 high custom", ['Z'] = "15 high custom",
	};

	private static readonly Dictionary<char, string> Styles = new()
	{
		['0'] = "Wide", ['1'] = "Double wide", ['2'] = "Double high", ['3'] = "True descenders", ['4'] = "Fixed width",
		['5'] = "Fancy", ['6'] = "Auxiliary port", ['7'] = "Shadow",
	};

	/// <summary>The symbols from d to y</summary>
	private static readonly string[] Symbols =
	[
		"up arrow", "down arrow", "left arrow", "right arrow", "pacman", "sail boat", "ball", "telephone", "heart", "car", "handicap",
		"rhino", "mug", "satellite dish", "copyright", "male", "female", "bottle", "diskette", "printer", "musical note", "infinity",
	];

	/// <summary>The special functions, which are used for both writing and reading</summary>
	private static readonly Dictionary<string, string> Functions = new()
	{
		[" "] = "Time", [";"] = "Date", ["&"] = "Day of the week", ["'"] = "Time format", ["!"] = "Speaker", ["$"] = "Memory",
		["."] = "Run sequence", ["("] = "Beep", [","] = "Reset", ["4"] = "Clear serial errors", ["\""] = "Sign details",
		["#"] = "Memory size", ["*"] = "Serial errors", ["U1"] = "Sign size", ["v"] = "Firmware versions", ["-"] = "Type and address",
	};

	/// <param name="contents">Everything between the start of header and the end of transmission</param>
	public static IReadOnlyList<PacketToken> Split(string contents)
	{
		var parts = contents.Split('\u0002');
		var tokens = new List<PacketToken>();
		if (parts[0].Length > 0)
		{
			tokens.Add(DescribeAddress(parts[0]));
		}

		foreach (var part in parts.Skip(1))
		{
			var end = part.IndexOf('\u0003');
			tokens.AddRange(DescribeCommand(end < 0 ? part : part[..end]));
			if (end >= 0)
			{
				tokens.Add(Create(TokenKind.Value, part[end..], "Checksum, not checked"));
			}
		}
		return tokens;
	}

	private static PacketToken DescribeAddress(string address)
	{
		if (address == "Z00")
		{
			return Create(TokenKind.Address, address, "All signs");
		}

		return address.Length == 3
			? Create(TokenKind.Address, address, $"Type {address[0]}, address {address[1..]}")
			: Create(TokenKind.Address, address, "Type and address");
	}

	private static IEnumerable<PacketToken> DescribeCommand(string command)
	{
		if (command.Length == 0)
		{
			return [];
		}

		var data = command[1..];
		return command[0] switch
		{
			'A' => [Create(TokenKind.Command, "A", "Write text"), .. DescribeFile(data, isText: true, DescribeText)],
			'B' => [Create(TokenKind.Command, "B", "Read text"), .. DescribeFile(data, isText: true, DescribeExtra)],
			'G' => [Create(TokenKind.Command, "G", "Write string"), .. DescribeFile(data, isText: false, DescribeText)],
			'H' => [Create(TokenKind.Command, "H", "Read string"), .. DescribeFile(data, isText: false, DescribeExtra)],
			'I' => [Create(TokenKind.Command, "I", "Write picture"), .. DescribeFile(data, isText: false, DescribePicture)],
			'J' => [Create(TokenKind.Command, "J", "Read picture"), .. DescribeFile(data, isText: false, DescribeExtra)],
			'E' => [Create(TokenKind.Command, "E", "Write special"), .. DescribeSpecial(data, isWrite: true)],
			'F' => [Create(TokenKind.Command, "F", "Read special"), .. DescribeSpecial(data, isWrite: false)],
			_ => [Create(TokenKind.Unknown, command, "Unknown command")],
		};
	}

	private static IEnumerable<PacketToken> DescribeFile(string data, bool isText, Func<string, IEnumerable<PacketToken>> describeRest)
	{
		if (data.Length == 0)
		{
			return [];
		}

		var meaning = isText && data[0] == '0' ? "Priority" : "Label";
		return [Create(TokenKind.Label, data[..1], meaning), .. describeRest(data[1..])];
	}

	private static IEnumerable<PacketToken> DescribeExtra(string data)
	{
		return data.Length == 0 ? [] : [Create(TokenKind.Unknown, data, "Not expected")];
	}

	private static IEnumerable<PacketToken> DescribeText(string text)
	{
		return TextPart.Split(text).Select(part => part.IsCode ? DescribeCode(part) : new PacketToken(TokenKind.Text, part.Raw));
	}

	private static PacketToken DescribeCode(TextPart part)
	{
		if (part.Code == Packet.BadUnderscore)
		{
			return Create(TokenKind.Unknown, part.Raw, "Not a control code");
		}

		var next = part.FirstArgument;
		var color = part.Code == '\u001C' && Colors.TryGetValue(next, out var found) ? found : default;
		var meaning = part.Code switch
		{
			'\u0007' => next is '0' or '1' ? $"Flash {GetOnOrOff(next)}" : null,
			'\u0008' => next is >= 'd' and <= 'y' ? $"Symbol: {Symbols[next - 'd']}" : next is >= 'z' and <= '~' ? $"Counter {next - 'z' + 1}" : null,
			'\u0009' => "No hold",
			'\u000B' => next == '9' ? "Day of the week" : next is >= '0' and <= '8' ? "Date" : null,
			'\u000C' => "New page",
			'\r' => "New line",
			'\u0010' => next == '\0' ? null : $"String {next}",
			'\u0013' => "Time",
			'\u0014' => next == '\0' ? null : $"Picture {next}",
			>= '\u0015' and <= '\u0019' => $"Speed {part.Code - '\u0014'}",
			'\u001A' => Fonts.GetValueOrDefault(next),
			'\u001B' => DescribeMode(part),
			'\u001C' => color.Name,
			'\u001D' => part.Argument.Length == 2 && Styles.TryGetValue(next, out var style) ? $"{style} {GetOnOrOff(part.Argument[1])}" : null,
			'\u001E' => next == '0' ? "Proportional" : next == '1' ? "Fixed width" : null,
			_ => null,
		};
		return meaning == null
			? Create(TokenKind.Unknown, part.Raw, "Unknown code")
			: Create(TokenKind.Format, part.Raw, meaning) with { Color = color.Led };
	}

	private static string? DescribeMode(TextPart part)
	{
		return part.TryGetMode(out var position, out var mode)
			&& Positions.TryGetValue(position, out var positionName)
			&& Modes.TryGetValue(mode, out var modeName)
				? $"{positionName}, {modeName.ToLowerInvariant()}"
				: null;
	}

	private static string GetOnOrOff(char value)
	{
		return value == '1' ? "on" : "off";
	}

	private static IEnumerable<PacketToken> DescribePicture(string data)
	{
		if (data.Length < 4 || !TryParseHex(data[..4], out var size))
		{
			return DescribeExtra(data);
		}

		var token = Create(TokenKind.Value, data[..4], DescribeSize(size));
		return data.Length == 4 ? [token] : [token, Create(TokenKind.Pixels, data[4..], "Pixels")];
	}

	private static string DescribeSize(int size)
	{
		return $"{size >> 8} high, {size & 0xFF} wide";
	}

	private static IEnumerable<PacketToken> DescribeSpecial(string data, bool isWrite)
	{
		if (data.Length == 0)
		{
			return [];
		}

		// Only one function has two characters
		var code = data.StartsWith("U1", StringComparison.Ordinal) ? "U1" : data[..1];
		var value = data[code.Length..];
		if (!Functions.TryGetValue(code, out var name))
		{
			return [Create(TokenKind.Unknown, data, "Unknown function")];
		}

		if (!isWrite)
		{
			return [Create(TokenKind.Command, code, name), .. DescribeExtra(value)];
		}

		if (code == "$")
		{
			return value.Length == 0
				? [Create(TokenKind.Command, code, "Clear memory")]
				: [Create(TokenKind.Command, code, "Set up memory"), .. value.Chunk(11).Select(entry => DescribeMemory(new string(entry)))];
		}

		var function = Create(TokenKind.Command, code, name);
		if (value.Length == 0)
		{
			return [function];
		}

		return code == "." && value.Length >= 2
			? [function, .. DescribeRunSequence(value)]
			: [function, CreateValue(value, DescribeValue(code, value))];
	}

	private static string? DescribeValue(string code, string value)
	{
		switch (code)
		{
			case " ":
				return TryParseDate(value, "HHmm", out var time) ? time.ToString("HH:mm", CultureInfo.InvariantCulture) : null;
			case ";":
				return value.Length == 6 && TryParseDate(value.Insert(4, "20"), "MMddyyyy", out var date)
					? date.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : null;
			case "&":
				return value.Length == 1 && value[0] is >= '1' and <= '7' ? ((DayOfWeek)(value[0] - '1')).ToString() : null;
			case "'":
				return value == "S" ? "12-hour" : value == "M" ? "24-hour" : null;
			case "!":
				return value == "00" ? "On" : value == "FF" ? "Off" : null;
			case "(" when value.Length == 5 && value[0] == '2' && TryParseHex(value[1..], out var beep):
				return string.Create(CultureInfo.InvariantCulture, $"Pitch {beep >> 8}, {(beep >> 4 & 0xF) / 10.0} seconds, {beep & 0xF} repeats");
			case "(" when value.Length == 1:
				return "Another kind of beep";
			default:
				return null;
		}
	}

	private static PacketToken DescribeMemory(string entry)
	{
		if (entry.Length != 11 || !TryParseHex(entry.Substring(3, 4), out var size))
		{
			return CreateValue(entry, null);
		}

		return CreateValue(entry, entry[1] switch
		{
			'A' => $"Text {entry[0]}, {size} bytes",
			'B' => $"String {entry[0]}, {size} bytes",
			'C' or 'D' => $"Picture {entry[0]}, {DescribeSize(size)}",
			_ => null,
		});
	}

	private static IEnumerable<PacketToken> DescribeRunSequence(string value)
	{
		var order = value[0] switch { 'T' => "By time", 'S' => "In order", 'D' => "By time, then delete", _ => null };
		var token = CreateValue(value[..1], order);
		var isLockValid = value[1] is 'L' or 'U';
		var lockToken = CreateValue(value[1..2], isLockValid ? (value[1] == 'L' ? "Locked" : "Unlocked") : null);
		return [token, lockToken, .. value.Skip(2).Select(label => Create(TokenKind.Label, label.ToString(), "Text"))];
	}

	private static PacketToken CreateValue(string code, string? meaning)
	{
		return Create(meaning == null ? TokenKind.Unknown : TokenKind.Value, code, meaning ?? "Not valid");
	}

	private static PacketToken Create(TokenKind kind, string code, string meaning)
	{
		return new PacketToken(kind, Packet.ToThreeByteFormat(code), meaning);
	}

	private static bool TryParseDate(string text, string format, out DateTime date)
	{
		return DateTime.TryParseExact(text, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
	}

	private static bool TryParseHex(string text, out int value)
	{
		return int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
	}
}
