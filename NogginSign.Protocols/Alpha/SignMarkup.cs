using NogginSign.Protocols.Alpha.Constants;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace NogginSign.Protocols.Alpha;

/// <summary>
/// Converts tags in a message to the codes the sign uses, such as <c>&lt;color value="red"&gt;Hello&lt;/color&gt;</c>.
/// <see cref="SignText"/> and <see cref="SignString"/> do this to their text, so you only need this class to
/// <see cref="Escape"/> text.
/// <para>
/// The value is the name of a color or six hex digits. Tags can be nested. Closing a tag goes back to the color
/// around it, to the last color code in the text, or to <see cref="Colors.AUTOCOLOR"/>. The end of a line also closes the
/// tags that are open.
/// </para>
/// <para>
/// Anything that isn't recognized is left in the text. Use <c>&amp;lt;</c>, <c>&amp;gt;</c> and <c>&amp;amp;</c>
/// to show a tag as text.
/// </para>
/// </summary>
public class SignMarkup
{
	private static readonly Dictionary<string, string> NamedColors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["red"] = Colors.RED,
		["green"] = Colors.GREEN,
		["amber"] = Colors.AMBER,
		["dimred"] = Colors.DIM_RED,
		["dimgreen"] = Colors.DIM_GREEN,
		["brown"] = Colors.BROWN,
		["orange"] = Colors.ORANGE,
		["yellow"] = Colors.YELLOW,
		["rainbow1"] = Colors.RAINBOW_1,
		["rainbow2"] = Colors.RAINBOW_2,
		["mix"] = Colors.COLOR_MIX,
		["auto"] = Colors.AUTOCOLOR,
	};

	/// <summary>
	/// Everything that needs converting. Text between the matches is copied as it is.
	/// </summary>
	private static readonly Regex Tokens = new Regex(
		@"(?<open><color(?:\s[^<>]*)?(?<!/)>)|(?<close></color\s*>)|(?<escape>&(?:lt|gt|amp);)|(?<lineEnd>[\r\n\f])",
		RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex ColorValue = new Regex(
		@"\A<color\s+value\s*=\s*(?:""(?<value>[^""]*)""|'(?<value>[^']*)')\s*>\z",
		RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	/// <summary>
	/// A color code that is already in the text, such as <see cref="Colors.RED"/>
	/// </summary>
	private static readonly Regex ColorCode = new Regex(@"\x1C(?:Z[0-9A-Fa-f]{6}|[1-9A-C])", RegexOptions.CultureInvariant);

	private readonly string _defaultColor;

	/// <param name="defaultColor">
	/// The color to go back to after the outermost tag is closed, from <see cref="Colors"/>.
	/// A color code in the text before the tag is used instead of this.
	/// It is not added to text before the first tag.
	/// </param>
	internal SignMarkup(string defaultColor = Colors.AUTOCOLOR)
	{
		if (defaultColor == null || !(NamedColors.ContainsValue(defaultColor) || IsRgbCode(defaultColor)))
		{
			throw new ArgumentException($"Use a color from {nameof(Colors)}, such as {nameof(Colors)}.{nameof(Colors.GREEN)}", nameof(defaultColor));
		}

		_defaultColor = defaultColor;
	}

	/// <summary>
	/// Converts the tags in some text
	/// </summary>
	/// <param name="text">The text. Null stays null, as that clears a priority message.</param>
	internal string Convert(string text)
	{
		return Convert(text, new ColorState());
	}

	/// <summary>
	/// Changes text so that the sign shows it exactly as it is, even if it looks like a tag.
	/// Use this for text that you didn't write, such as from a user or another system.
	/// </summary>
	/// <param name="text">The text. Null stays null.</param>
	public static string Escape(string text)
	{
		return text?.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
	}

	/// <summary>
	/// Converts the tags in sections that will be used together in <see cref="SignText.FromSections"/>.
	/// A color from a tag doesn't carry on into the next section.
	/// </summary>
	internal IReadOnlyList<TextSection> ConvertSections(IEnumerable<TextSection> sections)
	{
		if (sections == null)
		{
			throw new ArgumentNullException(nameof(sections));
		}

		var state = new ColorState();
		return sections
			.Select(s => new TextSection(Convert(s.Text, state), s.Position, s.Mode))
			.ToList();
	}

	/// <param name="text">The text to convert</param>
	/// <param name="state">The colors so far, which are updated</param>
	private string Convert(string text, ColorState state)
	{
		if (text == null)
		{
			return null;
		}

		var result = new StringBuilder(text.Length);
		var tags = new Stack<ColorTag>();
		var position = 0;

		foreach (Match token in Tokens.Matches(text))
		{
			AppendText(result, text.Substring(position, token.Index - position), tags, state);
			position = token.Index + token.Length;

			if (token.Groups["open"].Success)
			{
				var tag = new ColorTag(ParseColor(token.Value));
				if (!tag.IsValid)
				{
					AppendText(result, token.Value, tags, state);
				}
				tags.Push(tag);
			}
			else if (token.Groups["close"].Success)
			{
				// Keep this with its opening tag, if that was left in the text or is missing
				if (tags.Count == 0 || !tags.Peek().IsValid)
				{
					AppendText(result, token.Value, tags, state);
				}
				if (tags.Count > 0)
				{
					tags.Pop();
				}
			}
			else if (token.Groups["escape"].Success)
			{
				AppendText(result, Unescape(token.Value), tags, state);
			}
			else
			{
				result.Append(token.Value);
				// These stay in the stack so that their closing tags are still recognized on a later line
				foreach (var tag in tags)
				{
					tag.HasEnded = true;
				}
			}
		}

		AppendText(result, text.Substring(position), tags, state);
		return result.ToString();
	}

	/// <summary>
	/// Adds text, after a color code if the color has changed. Waiting until there is text avoids sending codes that do nothing.
	/// </summary>
	private void AppendText(StringBuilder result, string text, Stack<ColorTag> tags, ColorState state)
	{
		if (text.Length == 0)
		{
			return;
		}

		var tag = tags.FirstOrDefault(t => t.IsValid && !t.HasEnded);
		var color = tag?.Color;
		if (color == null && state.Sent != null)
		{
			color = state.Outside ?? _defaultColor;
		}

		var codes = ColorCode.Matches(text);
		var startsWithCode = codes.Count > 0 && codes[0].Index == 0;
		if (color != null && color != state.Sent && !startsWithCode)
		{
			result.Append(color);
			state.Sent = color;
		}

		result.Append(text);

		if (codes.Count > 0)
		{
			// This is now the color to go back to, until the tag around it is closed
			state.Sent = codes[codes.Count - 1].Value;
			if (tag != null)
			{
				tag.Color = state.Sent;
			}
			else
			{
				state.Outside = state.Sent;
			}
		}
	}

	/// <summary>
	/// The code for the color in an opening tag, or null if it isn't valid
	/// </summary>
	private static string ParseColor(string tag)
	{
		var match = ColorValue.Match(tag);
		if (!match.Success)
		{
			return null;
		}

		var value = match.Groups["value"].Value;
		if (NamedColors.TryGetValue(value, out var code))
		{
			return code;
		}
		return Colors.IsRgb(value) ? Colors.Rgb(value) : null;
	}

	private static bool IsRgbCode(string code)
	{
		var prefixLength = Colors.RGB_PREFIX.Length;
		return code.Length == prefixLength + 6
			&& code.StartsWith(Colors.RGB_PREFIX, StringComparison.Ordinal)
			&& Colors.IsRgb(code.Substring(prefixLength));
	}

	private static string Unescape(string escape)
	{
		return escape.ToUpperInvariant() switch
		{
			"&LT;" => "<",
			"&GT;" => ">",
			_ => "&",
		};
	}

	private sealed class ColorState
	{
		/// <summary>
		/// The last color code sent, or null if there hasn't been one
		/// </summary>
		public string Sent { get; set; }

		/// <summary>
		/// The last color code that was in the text outside any tags, or null if there hasn't been one
		/// </summary>
		public string Outside { get; set; }
	}

	private sealed class ColorTag
	{
		public ColorTag(string color)
		{
			Color = color;
		}

		/// <summary>
		/// The code for this color, or null if the tag has a bad value and was left in the text
		/// </summary>
		public string Color { get; set; }

		public bool IsValid => Color != null;

		/// <summary>
		/// Has the end of a line already closed this
		/// </summary>
		public bool HasEnded { get; set; }
	}
}
