using System;

namespace NogginSign.Emulator;

/// <summary>
/// The ways that a page replaces the one before it
/// </summary>
internal static class Transition
{
	/// <summary>
	/// Does this mode have a transition, or does the page appear at once
	/// </summary>
	public static bool Has(string mode)
	{
		return mode is not ("a" or "b" or "c" or "t");
	}

	/// <summary>
	/// Finds the colour of one pixel, part of the way through
	/// </summary>
	/// <param name="progress">How far through, from 0 to 1</param>
	public static byte GetPixel(string mode, PixelGrid before, PixelGrid after, int x, int y, double progress)
	{
		var width = after.Width;
		var height = after.Height;
		var columns = (int)(progress * width);
		var rows = (int)(progress * height);
		var halfWidth = (width + 1) / 2;
		var halfColumns = (int)(progress * halfWidth);
		var fromEdge = Math.Min(x, width - 1 - x);
		var isLeft = x < halfWidth;

		switch (mode)
		{
			// Roll and scroll: the new page pushes the old one out
			case "e":
			case "m":
				return y + rows < height ? before[x, y + rows] : after[x, y + rows - height];
			case "f":
				return y >= rows ? before[x, y - rows] : after[x, y - rows + height];
			case "g":
				return x + columns < width ? before[x + columns, y] : after[x + columns - width, y];
			case "h":
				return x >= columns ? before[x - columns, y] : after[x - columns + width, y];

			// Wipe: the new page is drawn over the old one
			case "i":
				return y >= height - rows ? after[x, y] : before[x, y];
			case "j":
				return y < rows ? after[x, y] : before[x, y];
			case "k":
				return x >= width - columns ? after[x, y] : before[x, y];
			case "l":
				return x < columns ? after[x, y] : before[x, y];

			// Roll in: each half of the new page slides in from its edge
			case "p":
				return fromEdge >= halfColumns ? before[x, y]
					: isLeft ? after[x + halfWidth - halfColumns, y] : after[x - halfWidth + halfColumns, y];
			// Roll out: each half of the old page slides away to its edge
			case "q":
				return fromEdge + halfColumns >= halfWidth ? after[x, y]
					: isLeft ? before[x + halfColumns, y] : before[x - halfColumns, y];

			// Wipe in from the edges, and out from the middle. Explode is drawn as a wipe out.
			case "r":
				return fromEdge < halfColumns ? after[x, y] : before[x, y];
			case "s":
			case "u":
				return fromEdge >= halfWidth - halfColumns ? after[x, y] : before[x, y];

			// Clock: goes round clockwise from the top
			case "v":
				var angle = Math.Atan2(x - ((width - 1) / 2.0), ((height - 1) / 2.0) - y) / (2 * Math.PI);
				return (angle < 0 ? angle + 1 : angle) < progress ? after[x, y] : before[x, y];

			// The special effects and graphics all use the same stand-in, where pixels change in a random order
			default:
				var order = (((x * 73856093) ^ (y * 19349663)) & 0x7FFFFFFF) % 997 / 997.0;
				return order < progress ? after[x, y] : before[x, y];
		}
	}
}
