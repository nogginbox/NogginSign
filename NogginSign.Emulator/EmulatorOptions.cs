using System.Globalization;

namespace NogginSign.Emulator;

/// <summary>
/// The options given on the command line
/// </summary>
public record EmulatorOptions
{
	private const int MinWidth = 16;
	private const int MaxWidth = 512;
	private const int MinHeight = 8;
	private const int MaxHeight = 64;

	public static readonly string Usage = $"""
		Shows an LED sign in your browser, for trying out apps that use NogginSign.
		Connect to it with EmulatorSign.

		Options:
		  --width <pixels>     How wide the sign is, from {MinWidth} to {MaxWidth}. The default is {SignDisplay.DefaultWidth}.
		  --height <pixels>    How high the sign is, from {MinHeight} to {MaxHeight}. The default is {SignDisplay.DefaultHeight}, which fits two lines.
		  --no-browser         Don't open the browser
		  --help               Show this
		""";

	public int Width { get; init; } = SignDisplay.DefaultWidth;

	public int Height { get; init; } = SignDisplay.DefaultHeight;

	public bool OpenBrowser { get; init; } = true;

	public bool ShowHelp { get; init; }

	/// <summary>
	/// Returns null and says why if the options aren't valid
	/// </summary>
	public static EmulatorOptions? Parse(string[] args, out string? error)
	{
		var options = new EmulatorOptions();
		error = null;
		for (var i = 0; i < args.Length; i++)
		{
			switch (args[i])
			{
				case "--width" when TryGetSize(args, ++i, MinWidth, MaxWidth, out var width):
					options = options with { Width = width };
					break;

				case "--height" when TryGetSize(args, ++i, MinHeight, MaxHeight, out var height):
					options = options with { Height = height };
					break;

				case "--width":
					error = $"The width must be from {MinWidth} to {MaxWidth}";
					return null;

				case "--height":
					error = $"The height must be from {MinHeight} to {MaxHeight}";
					return null;

				case "--no-browser":
					options = options with { OpenBrowser = false };
					break;

				case "--help" or "-h":
					options = options with { ShowHelp = true };
					break;

				default:
					error = $"Unknown option '{args[i]}'. Use --help to see the options.";
					return null;
			}
		}
		return options;
	}

	private static bool TryGetSize(string[] args, int index, int min, int max, out int size)
	{
		size = 0;
		return index < args.Length
			&& int.TryParse(args[index], NumberStyles.None, CultureInfo.InvariantCulture, out size)
			&& size >= min
			&& size <= max;
	}
}
