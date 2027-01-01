using System;

namespace NogginSign.Emulator;

/// <summary>
/// A 5 x 7 pixel font, and a smaller one that is 5 high and only has capitals
/// </summary>
internal static class Font
{
	public const int Height = 7;

	/// <summary>Five columns for each character from space to ~. The lowest bit is the top pixel.</summary>
	private static readonly byte[] Columns = Convert.FromHexString(
		"0000000000" + "00005F0000" + "0007000700" + "147F147F14" + "242A7F2A12" + "2313086462" + "3649562050" + "0005030000" + // space to '
		"001C224100" + "0041221C00" + "2A1C7F1C2A" + "08083E0808" + "0050300000" + "0808080808" + "0060600000" + "2010080402" + // ( to /
		"3E5149453E" + "00427F4000" + "4261514946" + "2141454B31" + "1814127F10" + "2745454539" + "3C4A494930" + "0171090503" + // 0 to 7
		"3649494936" + "064949291E" + "0036360000" + "0056360000" + "0008142241" + "1414141414" + "4122140800" + "0201510906" + // 8 to ?
		"324979413E" + "7E1111117E" + "7F49494936" + "3E41414122" + "7F4141221C" + "7F49494941" + "7F09090901" + "3E4149497A" + // @ to G
		"7F0808087F" + "00417F4100" + "2040413F01" + "7F08142241" + "7F40404040" + "7F020C027F" + "7F0408107F" + "3E4141413E" + // H to O
		"7F09090906" + "3E4151215E" + "7F09192946" + "4649494931" + "01017F0101" + "3F4040403F" + "1F2040201F" + "3F4038403F" + // P to W
		"6314081463" + "0708700807" + "6151494543" + "007F414100" + "0204081020" + "0041417F00" + "0402010204" + "4040404040" + // X to _
		"0001020400" + "2054545478" + "7F48444438" + "3844444420" + "384444487F" + "3854545418" + "087E090102" + "0C5252523E" + // ` to g
		"7F08040478" + "00447D4000" + "2040443D00" + "7F10284400" + "00417F4000" + "7C04180478" + "7C08040478" + "3844444438" + // h to o
		"7C14141408" + "081414187C" + "7C08040408" + "4854545420" + "043F444020" + "3C4040207C" + "1C2040201C" + "3C4030403C" + // p to w
		"4428102844" + "0C5050503C" + "4464544C44" + "0008364100" + "00007F0000" + "0041360800" + "1008081008"); // x to ~

	/// <summary>
	/// The 5 high characters from space to `, then { to ~. They use the bottom 5 of the 7 rows, so they line up with the
	/// bottom of the others.
	/// </summary>
	private static readonly byte[] SmallColumns = Convert.FromHexString(
		"0000000000" + "00005C0000" + "000C000C00" + "287C287C28" + "48547C5424" + "4420100844" + "2854284060" + "00000C0000" + // space to '
		"0038440000" + "0044380000" + "54387C3854" + "10107C1010" + "0040200000" + "1010101000" + "0060600000" + "4020100804" + // ( to /
		"3844443800" + "00487C4000" + "6454544800" + "4454542800" + "1C10107C00" + "5C54542400" + "3854542000" + "0464140C00" + // 0 to 7
		"2854542800" + "0854543800" + "0000280000" + "0040340000" + "0010284400" + "0028282800" + "0044281000" + "0454140800" + // 8 to ?
		"38445C5418" + "7814147800" + "7C54542800" + "3844444400" + "7C44443800" + "7C54544400" + "7C14140400" + "3844547400" + // @ to G
		"7C10107C00" + "00447C4400" + "2040443C00" + "7C10284400" + "7C40404000" + "7C0810087C" + "7C0810207C" + "3844443800" + // H to O
		"7C14140800" + "3844643840" + "7C14344800" + "4854542400" + "04047C0404" + "3C40403C00" + "1C2040201C" + "7C2010207C" + // P to W
		"4428102844" + "0408700804" + "6454544C00" + "007C440000" + "0408102040" + "00447C0000" + "0008040800" + "4040404000" + // X to _
		"0004080000" + "00107C4400" + "00007C0000" + "00447C1000" + "3008102018"); // ` to ~

	/// <summary>
	/// The columns of a character, without the blank ones at each side unless it is fixed width
	/// </summary>
	public static ReadOnlySpan<byte> GetColumns(char character, bool fixedWidth, bool isSmall)
	{
		if (character < ' ' || character > '~')
		{
			character = '?';
		}

		var columns = isSmall ? GetSmallColumns(character) : Columns.AsSpan((character - ' ') * 5, 5);
		if (fixedWidth)
		{
			return columns;
		}

		return character == ' ' ? columns[..3] : columns.Trim((byte)0);
	}

	private static ReadOnlySpan<byte> GetSmallColumns(char character)
	{
		character = char.ToUpperInvariant(character);
		var index = character < '{' ? character - ' ' : character - '{' + ('a' - ' ');
		return SmallColumns.AsSpan(index * 5, 5);
	}
}
