using System;
using System.Collections.Generic;
using System.Linq;

namespace NogginSign.Emulator;

/// <summary>
/// A character or picture
/// </summary>
/// <param name="Pixels">What it looks like, without the gap after it</param>
/// <param name="LineHeight">The height of a line that this fits on</param>
internal record Cell(PixelGrid Pixels, int LineHeight, bool IsSpace, bool Flashes);

/// <summary>
/// Part of a text, with its own position and mode
/// </summary>
internal class Section
{
	public required char Position { get; init; }

	/// <summary>The mode's code, such as b for hold or n0 for twinkle</summary>
	public required string Mode { get; init; }

	/// <summary>The lines of each page, which start with a new page code</summary>
	public List<List<List<Cell>>> Pages { get; } = [[[]]];

	/// <summary>From 1 (slowest) to 5 (fastest)</summary>
	public int Speed { get; set; }

	public bool NoHold { get; set; }
}

/// <summary>
/// Turns the text and codes stored on the sign into characters and pictures to draw. See docs/protocol.md.
/// </summary>
internal class TextLayout
{
	public const int CharacterGap = 1;

	private const string AutoMode = "o";
	private const char FillPosition = '0';

	private readonly List<Section> _sections = [];
	private readonly EmulatedSign _sign;
	private readonly int _signHeight;

	// These carry on from one section to the next
	private bool _bold;
	private int _characters;
	private char _color = 'C';
	private bool _doubleHigh;
	private bool _fixedWidth;
	private bool _flashes;
	private char _font = '3';
	private int _speed = 3;
	private bool _wide;

	private TextLayout(EmulatedSign sign, int signHeight)
	{
		_sign = sign;
		_signHeight = signHeight;
	}

	public static List<Section> Create(EmulatedSign sign, string text, int signHeight)
	{
		var layout = new TextLayout(sign, signHeight);
		layout.Add(text, isString: false);
		return layout._sections;
	}

	private Section Current
	{
		get
		{
			if (_sections.Count == 0)
			{
				StartSection(FillPosition, AutoMode);
			}
			return _sections[^1];
		}
	}

	private void StartSection(char position, string mode)
	{
		_sections.Add(new Section { Position = position, Mode = mode, Speed = _speed });
	}

	private void Add(string text, bool isString)
	{
		for (var i = 0; i < text.Length; i++)
		{
			var character = text[i];
			if (character >= ' ')
			{
				AddCharacter(character);
				continue;
			}

			// The codes that are followed by another character
			var next = i + 1 < text.Length ? text[i + 1] : '\0';
			switch (character)
			{
				case '\u0007':
					_flashes = next == '1';
					i++;
					break;

				case '\u0008':
					// A TeleCaster shows nothing for the symbols. The emulator doesn't have counters, so they stay at zero.
					if (next >= 'z')
					{
						AddCharacter('0');
					}
					i++;
					break;

				case '\u0009':
					Current.NoHold = true;
					break;

				case '\u000B':
					AddCharacters(_sign.FormatDate(next));
					i++;
					break;

				case '\u000C':
					Current.Pages.Add([[]]);
					break;

				case '\r':
					Current.Pages[^1].Add([]);
					break;

				case '\u0010':
					if (!isString && _sign.FindFile(next, SignFile.String) is { } value)
					{
						Add(value.Data, isString: true);
					}
					i++;
					break;

				case '\u0013':
					AddCharacters(_sign.FormatTime());
					break;

				case '\u0014':
					AddPicture(next);
					i++;
					break;

				case >= '\u0015' and <= '\u0019':
					_speed = character - '\u0014';
					Current.Speed = _speed;
					break;

				case '\u001A':
					_font = next;
					_bold = next is '2' or '4' or '>';
					i++;
					break;

				case '\u001B' when !isString:
					var modeLength = i + 2 < text.Length && text[i + 2] == 'n' ? 2 : 1;
					if (i + 1 + modeLength < text.Length)
					{
						StartSection(next, text.Substring(i + 2, modeLength));
					}
					i += 1 + modeLength;
					break;

				case '\u001C':
					// A TeleCaster ignores an RGB code, and shows its digits as text
					if (next is not ('Y' or 'Z'))
					{
						_color = next;
					}
					i++;
					break;

				case '\u001D':
					var isOn = i + 2 < text.Length && text[i + 2] == '1';
					SetStyle(next, isOn);
					i += 2;
					break;

				case '\u001E':
					_fixedWidth = next == '1';
					i++;
					break;
			}
		}
	}

	private void SetStyle(char style, bool isOn)
	{
		switch (style)
		{
			case '0':
			case '1':
				_wide = isOn;
				break;
			case '2':
				_doubleHigh = isOn;
				break;
			case '4':
				_fixedWidth = isOn;
				break;
		}
	}

	private void AddCharacters(string text)
	{
		foreach (var character in text)
		{
			AddCharacter(character);
		}
	}

	private void AddCharacter(char character)
	{
		// Fonts that are 5 high are drawn 7 high, because there is only one font. Taller ones are stretched.
		var isFullHeight = _doubleHigh || _font is '8' or '9' or 'Z';
		var scale = isFullHeight ? Math.Max(1, _signHeight / Font.Height) : 1;
		var isTenHigh = !isFullHeight && _font is '6' or 'Y' && _signHeight >= 10;
		var height = isTenHigh ? 10 : Font.Height * scale;
		var columnScale = scale * (_wide || _font is ';' or '<' or '=' or '>' ? 2 : 1);

		var columns = Font.GetColumns(character, _fixedWidth);
		var pixels = new PixelGrid((columns.Length * columnScale) + (_bold ? 1 : 0), height);
		var color = GetColor();
		for (var x = 0; x < columns.Length * columnScale; x++)
		{
			for (var y = 0; y < height; y++)
			{
				if ((columns[x / columnScale] >> (y * Font.Height / height) & 1) != 0)
				{
					pixels[x, y] = color;
					if (_bold)
					{
						pixels[x + 1, y] = color;
					}
				}
			}
		}

		var lineHeight = isTenHigh ? 10 : scale > 1 ? _signHeight : SignDisplay.LineHeight;
		AddCell(new Cell(pixels, lineHeight, character == ' ', _flashes));
		_characters++;
	}

	private byte GetColor()
	{
		return _color switch
		{
			'1' or '4' => Pixel.Red,
			'2' or '5' => Pixel.Green,
			'3' or '6' or '7' or '8' => Pixel.Amber,
			'9' => Pixel.Rainbow1,
			'A' => Pixel.Rainbow2,
			// A different colour for each character
			'B' => (byte)(Pixel.Red + (_characters % 3)),
			_ => Pixel.Auto,
		};
	}

	private void AddPicture(char label)
	{
		var rows = _sign.FindFile(label, SignFile.Picture)?.Rows ?? [];
		if (rows.Length == 0)
		{
			return;
		}

		// A picture is only as high as the font's line, so a tall one needs a full height font
		var lineHeight = _font is '8' or '9' or 'Z' ? _signHeight : _font is '6' or 'Y' ? 10 : SignDisplay.LineHeight;
		var pixels = new PixelGrid(rows[0].Length, Math.Min(rows.Length, lineHeight));
		for (var y = 0; y < pixels.Height; y++)
		{
			for (var x = 0; x < pixels.Width; x++)
			{
				pixels[x, y] = (byte)(rows[y][x] - '0');
			}
		}
		AddCell(new Cell(pixels, lineHeight, false, _flashes));
	}

	private void AddCell(Cell cell)
	{
		Current.Pages[^1][^1].Add(cell);
	}

	/// <summary>
	/// Splits a page into pages that fit, moving whole words to the next line if they can fit there
	/// </summary>
	public static IEnumerable<List<List<Cell>>> Wrap(List<List<Cell>> page, int width, int height)
	{
		var lines = page.SelectMany(line => WrapLine(line, width));
		var fitted = new List<List<Cell>>();
		var used = 0;
		foreach (var line in lines)
		{
			var lineHeight = GetLineHeight(line);
			if (fitted.Count > 0 && used + lineHeight > height)
			{
				yield return fitted;
				fitted = [];
				used = 0;
			}
			fitted.Add(line);
			used += lineHeight;
		}
		yield return fitted;
	}

	public static int GetLineHeight(List<Cell> line)
	{
		return line.Count == 0 ? SignDisplay.LineHeight : line.Max(cell => cell.LineHeight);
	}

	public static int GetWidth(IReadOnlyCollection<Cell> line)
	{
		return Math.Max(0, line.Sum(cell => cell.Pixels.Width + CharacterGap) - CharacterGap);
	}

	private static IEnumerable<List<Cell>> WrapLine(List<Cell> line, int width)
	{
		var rest = line;
		while (GetWidth(rest) > width)
		{
			// How many fit, which is always at least one so that this finishes
			var count = 1;
			while (count < rest.Count && GetWidth(rest.GetRange(0, count + 1)) <= width)
			{
				count++;
			}

			if (count == rest.Count)
			{
				// One picture that is wider than the sign
				break;
			}

			var space = rest[count].IsSpace ? count : rest.FindLastIndex(count - 1, count, cell => cell.IsSpace);
			var end = space > 0 ? space : count;
			yield return rest.GetRange(0, end);
			rest = rest.Skip(space > 0 ? end + 1 : end).ToList();
			if (rest.Count == 0)
			{
				yield break;
			}
		}
		yield return rest;
	}
}
