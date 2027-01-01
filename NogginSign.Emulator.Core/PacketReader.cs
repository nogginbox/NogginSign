using System;
using System.Text;
using System.Text.RegularExpressions;

namespace NogginSign.Emulator;

/// <summary>
/// Finds packets in the bytes that arrive, in the 1-byte or 3-byte format. See docs/protocol.md.
/// </summary>
internal class PacketReader
{
	private const char StartOfHeader = '\u0001';
	private const char EndOfTransmission = '\u0004';

	/// <summary>More than the largest picture or text needs</summary>
	private const int MaxLength = 100_000;

	private readonly StringBuilder _contents = new();
	private string _escape = "";
	private bool _inPacket;
	private bool _malformed;
	private bool _threeByte;

	/// <summary>
	/// Adds a byte, and returns the packet if this was the end of one
	/// </summary>
	public Packet? Add(byte value)
	{
		var character = (char)value;

		// In the 1-byte format, an underscore in a packet is only an underscore
		if (_inPacket && !_threeByte)
		{
			return AddDecoded(character, isControl: character < ' ');
		}

		if (_escape.Length > 0)
		{
			if (!Uri.IsHexDigit(character))
			{
				// Keep what was sent, so that the log can show where the mistake is
				_malformed = true;
				AddDecoded(Packet.BadUnderscore, isControl: false);
				foreach (var digit in _escape[1..])
				{
					AddDecoded(digit, isControl: false);
				}
				_escape = "";
				if (character == '_')
				{
					_escape = "_";
					// This one could still start a control code, such as the end of the packet
					return null;
				}

				return AddDecoded(character, isControl: character < ' ');
			}

			_escape += character;
			if (_escape.Length < 3)
			{
				return null;
			}

			var decoded = (char)Convert.ToInt32(_escape[1..], 16);
			_escape = "";
			if (decoded == StartOfHeader)
			{
				_threeByte = true;
			}
			return AddDecoded(decoded, isControl: decoded < ' ');
		}

		if (character == '_')
		{
			_escape = "_";
			return null;
		}

		if (character == StartOfHeader)
		{
			_threeByte = false;
		}
		return AddDecoded(character, isControl: character < ' ');
	}

	private Packet? AddDecoded(char character, bool isControl)
	{
		if (isControl && character == StartOfHeader)
		{
			// This also drops an earlier packet that never finished
			_contents.Clear();
			_escape = "";
			_inPacket = true;
			_malformed = false;
			return null;
		}

		if (!_inPacket)
		{
			return null;
		}

		if (isControl && character == EndOfTransmission)
		{
			_inPacket = false;
			return new Packet(_contents.ToString(), _threeByte, _malformed);
		}

		_contents.Append(character);
		if (_contents.Length > MaxLength)
		{
			_inPacket = false;
		}
		return null;
	}
}

/// <param name="Contents">Everything between the start of header and the end of transmission</param>
/// <param name="ThreeByte">Was it in the 3-byte format, which the reply should use too</param>
/// <param name="Malformed">Was there an underscore that didn't start a control code</param>
internal record Packet(string Contents, bool ThreeByte, bool Malformed)
{
	/// <summary>
	/// Stands for an underscore that didn't start a control code. An underscore that was sent properly is only an underscore.
	/// </summary>
	public const char BadUnderscore = '\uE000';

	/// <summary>
	/// Shows control codes and underscores like _1B, and a bad underscore as it was sent
	/// </summary>
	public static string ToThreeByteFormat(string text)
	{
		return Regex.Replace(text, @"[\x00-\x1F_]", match => $"_{(int)match.Value[0]:X2}").Replace(BadUnderscore, '_');
	}
}
