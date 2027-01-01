using System;
using System.Collections.Generic;

namespace NogginSign.Emulator;

/// <summary>
/// Some characters to show, or one code with the characters that belong to it. The display and the log both use this, so
/// that they always agree about what a text means.
/// </summary>
/// <param name="Raw">The characters, or the code and what follows it</param>
internal record TextPart(string Raw)
{
	public bool IsCode => Raw[0] is < ' ' or Packet.BadUnderscore;

	public char Code => Raw[0];

	/// <summary>What follows the code. This is too short if the text ends early.</summary>
	public string Argument => Raw[1..];

	/// <summary>The first character after the code, or a null if there isn't one</summary>
	public char FirstArgument => Raw.Length > 1 ? Raw[1] : '\0';

	public static IEnumerable<TextPart> Split(string text)
	{
		var start = 0;
		while (start < text.Length)
		{
			var end = start + 1;
			if (new TextPart(text[start..end]).IsCode)
			{
				end = Math.Min(text.Length, end + GetArgumentLength(text, start));
			}
			else
			{
				while (end < text.Length && text[end] is >= ' ' and not Packet.BadUnderscore)
				{
					end++;
				}
			}
			yield return new TextPart(text[start..end]);
			start = end;
		}
	}

	/// <summary>
	/// For a position and mode, finds whether both of them are there
	/// </summary>
	public bool TryGetMode(out char position, out string mode)
	{
		position = FirstArgument;
		mode = Argument.Length > 1 ? Argument[1..] : "";
		return mode.Length > 0 && mode != "n";
	}

	private static int GetArgumentLength(string text, int index)
	{
		switch (text[index])
		{
			case '\u0007': // Flash
			case '\u0008': // Symbol or counter
			case '\u000B': // Date
			case '\u0010': // String
			case '\u0014': // Picture
			case '\u001A': // Font
			case '\u001C': // Colour
			case '\u001E': // Spacing
				return 1;
			case '\u001D': // Style, then on or off
				return 2;
			case '\u001B': // Position, then a mode. Special modes have two characters and start with n.
				return index + 2 < text.Length && text[index + 2] == 'n' ? 3 : 2;
			default:
				return 0;
		}
	}
}
