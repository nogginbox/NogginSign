using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace NogginSign.Emulator;

/// <summary>
/// Behaves like an Aspect TeleCaster, as described in docs/protocol.md. It can be used from more than one thread.
/// </summary>
public class EmulatedSign
{
	private const string AllTypeCodes = "Z?!b2A";
	private const string NotSupported = " *** NOT SUPPORTED *** ";
	private const int PriorityLimit = 125;
	private const int StringLimit = 125;
	private const int IllegalCommandError = 0x20;

	/// <summary>The size of text A before any memory is allocated. We don't know what a real sign uses.</summary>
	private const int DefaultTextSize = 0x1000;

	private readonly Func<DateTime> _getNow;
	private readonly PacketReader _reader = new();

	private TimeSpan _clockOffset;
	private string? _date;
	private int _errors;
	private List<SignFile> _files = [];
	private string _runOrder = "T";
	private bool _runLocked;
	private string _runLabels = "A";
	private bool _speakerOn;
	private bool _twentyFourHour;

	/// <param name="getNow">The time to use for the sign's clock, which is the computer's time if this isn't set</param>
	public EmulatedSign(Func<DateTime>? getNow = null)
	{
		_getNow = getNow ?? (() => DateTime.Now);
		ClearMemory();
		_files[0].Data = "\u001B0b\u001C2NogginSign \u001C1Emulator";
	}

	internal object SyncRoot { get; } = new();

	/// <summary>Changes when the display should start again from the beginning</summary>
	internal int Version { get; private set; }

	internal string PriorityText { get; private set; } = "";

	internal DateTime Clock => _getNow() + _clockOffset;

	/// <summary>
	/// Handles bytes from the serial port, which can have part of a packet or several of them
	/// </summary>
	public IReadOnlyList<ReceivedPacket> Receive(ReadOnlySpan<byte> bytes)
	{
		var received = new List<ReceivedPacket>();
		lock (SyncRoot)
		{
			foreach (var value in bytes)
			{
				if (_reader.Add(value) is { } packet)
				{
					received.Add(Handle(packet));
				}
			}
		}
		return received;
	}

	internal SignFile? FindFile(char label, char type)
	{
		return _files.Find(f => f.Label == label && f.Type == type);
	}

	/// <summary>
	/// The texts to show, in order
	/// </summary>
	internal List<string> GetTextsToShow()
	{
		return PriorityText.Length > 0
			? [PriorityText]
			: _runLabels.Select(label => FindFile(label, SignFile.Text)?.Data ?? "").Where(text => text.Length > 0).ToList();
	}

	internal string FormatTime()
	{
		return Clock.ToString(_twentyFourHour ? "HH:mm" : "h:mm tt", CultureInfo.InvariantCulture);
	}

	/// <summary>
	/// The date for one of the codes from 0 to 9
	/// </summary>
	internal string FormatDate(char code)
	{
		if (code == '9')
		{
			return Clock.DayOfWeek.ToString().ToUpperInvariant();
		}

		var date = DateTime.ParseExact((_date ?? "010100").Insert(4, "20"), "MMddyyyy", CultureInfo.InvariantCulture);
		var format = code switch
		{
			'0' => "MM'/'dd'/'yy",
			'1' => "dd'/'MM'/'yy",
			'2' => "MM-dd-yy",
			'3' => "dd-MM-yy",
			'4' => "MM.dd.yy",
			'5' => "dd.MM.yy",
			'6' => "MM dd yy",
			'7' => "dd MM yy",
			'8' => "MMM.dd, yyyy",
			_ => "",
		};
		return format.Length == 0 ? "" : date.ToString(format, CultureInfo.InvariantCulture);
	}

	private ReceivedPacket Handle(Packet packet)
	{
		var shown = ToThreeByteFormat(packet.Contents);
		if (packet.Malformed)
		{
			_errors |= IllegalCommandError;
			return new ReceivedPacket(shown, "An underscore doesn't start a control code. Send it as _5F.", null);
		}

		// A type code, an address that this sign ignores, then one or more commands
		var parts = packet.Contents.Split('\u0002');
		if (parts.Length < 2 || !parts[0].Split(',').Any(IsForThisSign))
		{
			return new ReceivedPacket(shown, "Not for this type of sign", null);
		}

		string? error = null;
		var reply = new List<byte>();
		foreach (var part in parts.Skip(1))
		{
			// There can be a checksum after the end of text, but it isn't checked
			var command = part.Split('\u0003')[0];
			var isRead = command.Length > 0 && "BHJF".Contains(command[0]);
			var data = isRead ? Read(command) : null;
			var commandError = isRead ? (data == null ? "The sign can't read this" : null) : Write(command);
			if (data != null)
			{
				reply.AddRange(CreateReply(data, packet.ThreeByte));
			}
			if (commandError != null)
			{
				_errors |= IllegalCommandError;
				error ??= commandError;
			}
		}

		return new ReceivedPacket(shown, error, reply.Count > 0 ? reply.ToArray() : null);
	}

	private static bool IsForThisSign(string header)
	{
		return header.Length == 3 && AllTypeCodes.Contains(header[0]);
	}

	/// <summary>
	/// Returns what is wrong with the command, or null if it worked
	/// </summary>
	private string? Write(string command)
	{
		if (command.Length == 0)
		{
			return "The command is empty";
		}

		var data = command[1..];
		return command[0] switch
		{
			'A' => WriteText(data),
			'G' => WriteString(data),
			'I' => WritePicture(data),
			'E' => WriteSpecial(data),
			_ => $"The emulator doesn't have command {command[0]}",
		};
	}

	private string? WriteText(string data)
	{
		if (data.Length == 0)
		{
			return "The text has no label";
		}

		var label = data[0];
		var text = data[1..];
		var file = FindFile(label, SignFile.Text);
		if (label != '0' && file == null)
		{
			return $"No memory is allocated for text {label}";
		}

		var limit = file?.Size ?? PriorityLimit;
		var tooLong = text.Length > limit;
		if (label == '0')
		{
			PriorityText = tooLong ? "" : text;
		}
		else
		{
			file!.Data = tooLong ? "" : text;
		}
		Version++;
		return tooLong ? $"Text {label} is {text.Length} bytes, but there is only room for {limit}" : null;
	}

	private string? WriteString(string data)
	{
		if (data.Length == 0 || FindFile(data[0], SignFile.String) is not { } file)
		{
			return data.Length == 0 ? "The string has no label" : $"No memory is allocated for string {data[0]}";
		}

		var limit = Math.Min(file.Size, StringLimit);
		var text = data[1..];
		if (text.Length > limit)
		{
			return $"String {file.Label} is {text.Length} bytes, but there is only room for {limit}";
		}

		// The version isn't changed, because a string updates without starting the text again
		file.Data = text;
		return null;
	}

	private string? WritePicture(string data)
	{
		if (data.Length < 5 || !TryParseHex(data.Substring(1, 4), out var size))
		{
			return "The picture has no label or size";
		}

		if (FindFile(data[0], SignFile.Picture) is not { } file)
		{
			return $"No memory is allocated for picture {data[0]}";
		}

		var height = size >> 8;
		var width = size & 0xFF;
		if (size != file.Size)
		{
			return $"Picture {file.Label} is {height} x {width}, but {file.Size >> 8} x {file.Size & 0xFF} is allocated";
		}

		var rows = data[5..].Split('\r');
		if (rows.Length != height + 1 || rows[^1].Length > 0
			|| rows.Take(height).Any(row => row.Length != width || row.Any(pixel => pixel < '0' || pixel > '8')))
		{
			return $"The rows of picture {file.Label} don't match its size, or have a colour that isn't from 0 to 8";
		}

		file.Rows = rows.Take(height).Select(ToThreeColors).ToArray();
		Version++;
		return null;
	}

	/// <summary>
	/// A TeleCaster only has three colours, and stores the nearest one
	/// </summary>
	private static string ToThreeColors(string row)
	{
		return row.Replace('4', '1').Replace('5', '2').Replace('6', '3').Replace('7', '3').Replace('8', '3');
	}

	private string? WriteSpecial(string data)
	{
		var code = data.Length > 0 ? data[0] : '\0';
		var value = data.Length > 0 ? data[1..] : "";
		switch (code)
		{
			case ' ' when DateTime.TryParseExact(value, "HHmm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time):
				_clockOffset += time.TimeOfDay - new TimeSpan(Clock.Hour, Clock.Minute, Clock.Second);
				return null;

			case '&' when value.Length == 1 && value[0] >= '1' && value[0] <= '7':
				_clockOffset += TimeSpan.FromDays(value[0] - '1' - (int)Clock.DayOfWeek);
				return null;

			case ';' when value.Length == 6 && DateTime.TryParseExact(value.Insert(4, "20"), "MMddyyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out _):
				_date = value;
				return null;

			case '\'' when value is "S" or "M":
				_twentyFourHour = value == "M";
				return null;

			case '!' when value is "00" or "FF":
				_speakerOn = value == "00";
				return null;

			case '$':
				return AllocateMemory(value);

			case '.' when value.Length >= 2 && "TSD".Contains(value[0]) && "UL".Contains(value[1]):
				_runOrder = value[..1];
				_runLabels = value[2..];
				// A TeleCaster reports this as locked, whatever it was sent
				_runLocked = true;
				Version++;
				return null;

			// The emulator is silent, so there is nothing to do for a beep
			case '(' when Regex.IsMatch(value, @"\A([013-9A-Z]|2[0-9A-F]{4})\z"):
				return null;

			case ',' when value.Length == 0:
				Version++;
				return null;

			case '4' when value.Length == 0:
				_errors = 0;
				return null;

			default:
				return $"The emulator doesn't have special function {ToThreeByteFormat(data)}";
		}
	}

	private string? AllocateMemory(string table)
	{
		if (table.Length == 0)
		{
			ClearMemory();
			return null;
		}

		var entries = Regex.Match(table, @"\A(?:(?<label>[^\x00-\x1F])(?<type>[ABCD])(?<lock>[UL])(?<size>[0-9A-Fa-f]{4})(?<times>[0-9A-Fa-f]{4}))+\z");
		if (!entries.Success)
		{
			return "The memory table isn't valid";
		}

		string Get(string group, int index) => entries.Groups[group].Captures[index].Value;
		var files = Enumerable.Range(0, entries.Groups["label"].Captures.Count).Select(i =>
		{
			var type = Get("type", i)[0];
			return new SignFile
			{
				Label = Get("label", i)[0],
				// The manual has both codes for a picture
				Type = type == 'C' ? SignFile.Picture : type,
				// A TeleCaster reports a text as locked, whatever it was sent
				Locked = type == SignFile.Text || Get("lock", i) == "L",
				Size = Convert.ToInt32(Get("size", i), 16),
				Times = Get("times", i),
			};
		}).ToList();
		if (files.Any(f => f.Label == '0') || files.DistinctBy(f => f.Label).Count() != files.Count)
		{
			return "The memory table uses a label twice, or uses 0";
		}

		_files = files;
		_runLabels = string.Concat(files.Where(f => f.Type == SignFile.Text).Select(f => f.Label));
		Version++;
		return null;
	}

	private void ClearMemory()
	{
		// A sign with nothing allocated still has text A
		_files = [new SignFile { Label = 'A', Type = SignFile.Text, Locked = false, Size = DefaultTextSize, Times = "FFFF" }];
		_runOrder = "T";
		_runLocked = false;
		_runLabels = "A";
		PriorityText = "";
		Version++;
	}

	/// <summary>
	/// Returns the data for the reply, or null if the sign doesn't reply
	/// </summary>
	private string? Read(string command)
	{
		var data = command[1..];
		if (command[0] == 'F')
		{
			return ReadSpecial(data);
		}

		if (data.Length != 1)
		{
			return null;
		}

		// A label that doesn't exist gives the same reply as an empty file
		var label = data[0];
		switch (command[0])
		{
			case 'B':
				return $"A{label}{(label == '0' ? PriorityText : FindFile(label, SignFile.Text)?.Data)}";
			case 'H':
				return $"G{label}{FindFile(label, SignFile.String)?.Data}";
			default:
				var picture = FindFile(label, SignFile.Picture);
				return picture == null ? null : $"I{label}{picture.Size:X4}{string.Concat(picture.Rows.Select(row => row + "\r"))}";
		}
	}

	private string? ReadSpecial(string code)
	{
		switch (code)
		{
			case " ":
				return $"E {Clock:HHmm}";
			case ";":
				return $"E;{_date ?? "0101XX"}";
			case "&":
				return $"E&{(int)Clock.DayOfWeek + 1}";
			case "'":
				return $"E'{(_twentyFourHour ? 'M' : 'S')}";
			case "!":
				return $"E!{(_speakerOn ? "00" : "FF")}";
			case "\"":
				// Eight characters for the name, then the revision, and the month and year
				return $"E\"EMULATORA1226{Clock:HHmm}{(_twentyFourHour ? 'M' : 'S')}{(_speakerOn ? "00" : "FF")}{GetMemoryPool()}";
			case "#":
				return $"E#{GetMemoryPool()}";
			case "$":
				return "E$" + string.Concat(_files.Select(f => $"{f.Label}{f.Type}{(f.Locked ? 'L' : 'U')}{f.Size:X4}{f.Times}"));
			case ".":
				return $"E.{_runOrder}{(_runLocked ? 'L' : 'U')}{_runLabels}";
			case "*":
				var status = (char)(0x40 | _errors);
				_errors = 0;
				return $"E*{status}";
			case "U1":
				return $"E\u007F{NotSupported}";
			case "v":
				return $"Ev{NotSupported}";
			default:
				// This includes F-, which a TeleCaster doesn't reply to
				return null;
		}
	}

	private string GetMemoryPool()
	{
		var used = _files.Sum(f => f.Type == SignFile.Picture ? (f.Size >> 8) * (f.Size & 0xFF) / 2 : f.Size);
		return $"FFFF,{Math.Max(0, 0xFFFF - used):X4}";
	}

	private static byte[] CreateReply(string data, bool threeByte)
	{
		var body = $"\u0002{data}\u0003";
		var reply = $"\u0001000{body}{body.Sum(c => c) & 0xFFFF:X4}\u0004";
		return Encoding.Latin1.GetBytes(threeByte ? ToThreeByteFormat(reply) : new string('\0', 20) + reply);
	}

	private static string ToThreeByteFormat(string text)
	{
		return Regex.Replace(text, @"[\x00-\x1F_]", match => $"_{(int)match.Value[0]:X2}");
	}

	private static bool TryParseHex(string text, out int value)
	{
		return int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
	}
}
