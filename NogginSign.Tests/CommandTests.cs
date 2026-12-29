using System;
using Xunit;

namespace NogginSign.Tests
{
	public class CommandTests
	{
		[Fact]
		public void Clear_memory()
		{
			Assert.Equal("_01Z00_02E$_04", new ClearMemory().ToString());
		}

		[Fact]
		public void Soft_reset()
		{
			Assert.Equal("_01Z00_02E,_04", new SoftReset().ToString());
		}

		[Fact]
		public void Beep_defaults()
		{
			Assert.Equal("_01Z00_02E(20010_04", new Beep().ToString());
		}

		[Theory]
		[InlineData(254, 1.5, 15, "FEFF")]
		[InlineData(10, 0.3, 2, "0A32")] // Python sends 0.3 seconds as 0.2
		[InlineData(0, 0.6, 0, "0060")]
		[InlineData(0, 0.7, 0, "0070")]
		public void Beep_settings(int frequency, double duration, int repeat, string expected)
		{
			var command = new Beep(frequency, duration, repeat);

			Assert.Equal($"_01Z00_02E(2{expected}_04", command.ToString());
		}

		[Theory]
		[InlineData(-1, 0.1, 0)]
		[InlineData(255, 0.1, 0)]
		[InlineData(0, 0, 0)]
		[InlineData(0, 1.6, 0)]
		[InlineData(0, double.NaN, 0)]
		[InlineData(0, 0.1, -1)]
		[InlineData(0, 0.1, 16)]
		public void Beep_settings_out_of_range_throw(int frequency, double duration, int repeat)
		{
			Assert.Throws<ArgumentOutOfRangeException>(() => new Beep(frequency, duration, repeat));
		}
	}
}
