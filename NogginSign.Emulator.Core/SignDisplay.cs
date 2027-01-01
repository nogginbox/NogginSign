using System;
using System.Collections.Generic;
using System.Linq;

namespace NogginSign.Emulator;

/// <summary>
/// Draws what an <see cref="EmulatedSign"/> shows. It can be used from more than one thread.
/// </summary>
public class SignDisplay
{
	public const int DefaultWidth = 192;
	public const int DefaultHeight = 16;

	public const int MinWidth = 16;
	public const int MaxWidth = 512;
	public const int MinHeight = 8;
	public const int MaxHeight = 64;

	/// <summary>The height of a line in the normal font, with the gap below it</summary>
	internal const int LineHeight = 8;

	private const double TransitionSeconds = 0.6;
	private const double FlashSeconds = 0.5;
	private const double ColorSeconds = 1.5;

	/// <summary>How long a page with no pause is shown for, so that there is always some time between pages</summary>
	private const double NoHoldSeconds = 0.05;

	private readonly EmulatedSign _sign;

	/// <summary>What is on the sign from the pages before this one</summary>
	private PixelGrid _screen;

	private double _pageStart;
	private int _pageIndex;
	private int _textIndex;
	private int _topHeight = LineHeight;
	private int _version = -1;

	public SignDisplay(EmulatedSign sign, int width = DefaultWidth, int height = DefaultHeight)
	{
		_sign = sign;
		_screen = CreateScreen(width, height);
	}

	public int Width => _screen.Width;

	public int Height => _screen.Height;

	/// <summary>
	/// Changes the size of the sign. It keeps its messages, and starts showing them from the beginning.
	/// </summary>
	public void Resize(int width, int height)
	{
		var screen = CreateScreen(width, height);
		lock (_sign.SyncRoot)
		{
			_screen = screen;
			_version = -1;
		}
	}

	/// <summary>
	/// Draws the sign
	/// </summary>
	/// <param name="time">The time since the emulator started, which must not go backwards</param>
	public SignFrame Draw(TimeSpan time)
	{
		lock (_sign.SyncRoot)
		{
			var seconds = time.TotalSeconds;
			var page = MoveToPage(seconds);
			var frame = new byte[Width * Height];
			for (var y = 0; y < Height; y++)
			{
				for (var x = 0; x < Width; x++)
				{
					var pixel = page != null && y >= page.Top && y < page.Top + page.Pixels.Height
						? GetPixel(page, x, y - page.Top, seconds - _pageStart)
						: _screen[x, y];
					frame[(y * Width) + x] = ResolveColor(pixel, x, y, seconds);
				}
			}
			return new SignFrame(Width, Height, frame);
		}
	}

	private static PixelGrid CreateScreen(int width, int height)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(width, MinWidth);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(width, MaxWidth);
		ArgumentOutOfRangeException.ThrowIfLessThan(height, MinHeight);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(height, MaxHeight);
		return new PixelGrid(width, height);
	}

	/// <summary>
	/// Finds the page to show now, and moves past the ones that have finished
	/// </summary>
	private Page? MoveToPage(double seconds)
	{
		if (_version != _sign.Version)
		{
			_version = _sign.Version;
			_pageStart = seconds;
			_pageIndex = 0;
			_textIndex = 0;
			_topHeight = LineHeight;
			_screen.Clear();
		}

		// If nothing has been drawn for a while there could be a lot to catch up with, so give up and carry on from here
		for (var moves = 0; moves < 50; moves++)
		{
			// These are made each time because a string or the clock could have changed
			var texts = _sign.GetTextsToShow();
			if (texts.Count == 0)
			{
				return null;
			}

			_textIndex %= texts.Count;
			var pages = CreatePages(TextLayout.Create(_sign, texts[_textIndex], Height));
			if (pages.Count == 0)
			{
				// The text only has codes in it
				_textIndex++;
				continue;
			}

			_pageIndex = Math.Min(_pageIndex, pages.Count - 1);
			var page = pages[_pageIndex];
			if (seconds - _pageStart < page.Seconds)
			{
				return page;
			}

			Finish(page);
			_pageStart += page.Seconds;
			_pageIndex++;
			if (_pageIndex == pages.Count)
			{
				_pageIndex = 0;
				_textIndex++;
			}
		}

		_pageStart = seconds;
		return null;
	}

	private void Finish(Page page)
	{
		for (var y = 0; y < page.Pixels.Height; y++)
		{
			for (var x = 0; x < Width; x++)
			{
				_screen[x, page.Top + y] = page.IsRotating ? Pixel.Off : page.Pixels[x, y];
			}
		}
	}

	private List<Page> CreatePages(List<Section> sections)
	{
		var pages = new List<Page>();
		foreach (var section in sections)
		{
			// A one-line sign ignores the position
			var isTop = section.Position == '"' && Height >= 2 * LineHeight;
			var isBottom = section.Position == '&' && Height >= 2 * LineHeight;
			var isTooTall = section.Pages.SelectMany(p => p).Any(line => TextLayout.GetLineHeight(line) > Height - LineHeight);
			if (isTooTall || (!isTop && !isBottom))
			{
				isTop = isBottom = false;
				_topHeight = LineHeight;
			}

			var isRotating = section.Mode is "a" or "t";
			if (section.Mode == "o")
			{
				// The sign chooses a mode, so only move the text if it doesn't fit
				isRotating = section.Pages.SelectMany(p => p).Any(line => TextLayout.GetWidth(line) > Width);
			}

			if (isTop)
			{
				_topHeight = section.Pages
					.SelectMany(p => isRotating ? [[JoinLines(p)]] : TextLayout.Wrap(p, Width, Height - LineHeight))
					.Max(lines => lines.Sum(TextLayout.GetLineHeight));
			}

			var top = isBottom ? _topHeight : 0;
			var height = isTop ? _topHeight : Height - top;
			foreach (var lines in section.Pages)
			{
				if (isRotating)
				{
					var line = JoinLines(lines);
					var strip = DrawLines([line], Math.Max(1, TextLayout.GetWidth(line)), height, isTop || isBottom);
					pages.Add(new Page(strip, top, section.Mode, IsRotating: true, (Width + strip.Pixels.Width) / GetColumnsPerSecond(section)));
					continue;
				}

				foreach (var fitted in TextLayout.Wrap(lines, Width, height))
				{
					var mode = section.Mode == "o" ? "e" : section.Mode;
					var seconds = (section.NoHold ? NoHoldSeconds : 6 - section.Speed) + (Transition.Has(mode) ? TransitionSeconds : 0);
					pages.Add(new Page(DrawLines(fitted, Width, height, isTop || isBottom), top, mode, IsRotating: false, seconds));
				}
			}
		}
		return pages;
	}

	/// <summary>
	/// Puts lines side by side, because text that rotates is always on one line
	/// </summary>
	private static List<Cell> JoinLines(List<List<Cell>> lines)
	{
		var space = new Cell(new PixelGrid(3, 1), LineHeight, true, false);
		return lines.Aggregate((joined, line) => [.. joined, space, .. line]);
	}

	private static double GetColumnsPerSecond(Section section)
	{
		return 20 * (section.Speed + 1);
	}

	private static Drawing DrawLines(List<List<Cell>> lines, int width, int height, bool fromTop)
	{
		var pixels = new PixelGrid(width, height);
		var flashing = new HashSet<(int X, int Y)>();
		var y = fromTop ? 0 : Math.Max(0, (height - lines.Sum(TextLayout.GetLineHeight)) / 2);
		foreach (var line in lines)
		{
			var lineHeight = TextLayout.GetLineHeight(line);
			var x = Math.Max(0, (width - TextLayout.GetWidth(line)) / 2);
			foreach (var cell in line)
			{
				// Full height characters can be a little shorter than their line
				var offset = cell.LineHeight > LineHeight ? (cell.LineHeight - cell.Pixels.Height) / 2 : 0;
				for (var cellY = 0; cellY < cell.Pixels.Height; cellY++)
				{
					for (var cellX = 0; cellX < cell.Pixels.Width; cellX++)
					{
						var pixel = cell.Pixels[cellX, cellY];
						pixels[x + cellX, y + offset + cellY] = pixel;
						if (cell.Flashes && pixel != Pixel.Off)
						{
							flashing.Add((x + cellX, y + offset + cellY));
						}
					}
				}
				x += cell.Pixels.Width + TextLayout.CharacterGap;
			}
			y += lineHeight;
		}
		return new Drawing(pixels, flashing);
	}

	private byte GetPixel(Page page, int x, int y, double seconds)
	{
		var isFlashOff = seconds % (2 * FlashSeconds) >= FlashSeconds;
		if (page.IsRotating)
		{
			// The text comes in from the right, and pushes out what was there before
			var moved = (int)(seconds / page.Seconds * (Width + page.Pixels.Width));
			var stripX = x + moved - Width;
			return stripX < 0 ? _screen[x + moved, page.Top + y]
				: isFlashOff && page.Drawing.Flashing.Contains((stripX, y)) ? Pixel.Off
				: page.Pixels[stripX, y];
		}

		if (Transition.Has(page.Mode) && seconds < TransitionSeconds)
		{
			page.Before ??= CopyScreen(page.Top, page.Pixels.Height);
			return Transition.GetPixel(page.Mode, page.Before, page.Pixels, x, y, seconds / TransitionSeconds);
		}

		var isFlashing = page.Mode == "c" || page.Drawing.Flashing.Contains((x, y));
		return isFlashing && isFlashOff ? Pixel.Off : page.Pixels[x, y];
	}

	private PixelGrid CopyScreen(int top, int height)
	{
		var copy = new PixelGrid(Width, height);
		for (var y = 0; y < height; y++)
		{
			for (var x = 0; x < Width; x++)
			{
				copy[x, y] = _screen[x, top + y];
			}
		}
		return copy;
	}

	private static byte ResolveColor(byte pixel, int x, int y, double seconds)
	{
		return pixel switch
		{
			Pixel.Auto => (byte)(Pixel.Red + ((int)(seconds / ColorSeconds) % 3)),
			Pixel.Rainbow1 => (byte)(Pixel.Red + (x / 8 % 3)),
			Pixel.Rainbow2 => (byte)(Pixel.Red + (y / 3 % 3)),
			_ => pixel,
		};
	}

	private record Drawing(PixelGrid Pixels, HashSet<(int X, int Y)> Flashing);

	private record Page(Drawing Drawing, int Top, string Mode, bool IsRotating, double Seconds)
	{
		/// <summary>The part of the sign under this page, before it was shown</summary>
		public PixelGrid? Before { get; set; }

		public PixelGrid Pixels => Drawing.Pixels;
	}
}
