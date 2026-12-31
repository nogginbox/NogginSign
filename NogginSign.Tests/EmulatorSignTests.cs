using NogginSign.Emulator;
using NogginSign.Protocols.Alpha;
using NogginSign.Protocols.Alpha.Constants;
using NogginSign.Protocols.Exceptions;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace NogginSign.Tests;

/// <summary>
/// Connects the library to the emulator through a real named pipe
/// </summary>
public sealed class EmulatorSignTests : IAsyncLifetime
{
	// Short, because macOS limits the length of the path
	private readonly string _pipeName = $"NS.{Guid.NewGuid():N}"[..15];
	private readonly CancellationTokenSource _stop = new();
	private readonly EmulatorServer _server;
	private Task _running;

	public EmulatorSignTests()
	{
		_server = new EmulatorServer(new EmulatedSign(), _pipeName);
	}

	public Task InitializeAsync()
	{
		_running = _server.RunAsync(_stop.Token);
		return Task.CompletedTask;
	}

	public async Task DisposeAsync()
	{
		_stop.Cancel();
		await _running;
	}

	[Fact]
	public void Sends_and_reads()
	{
		using var sign = Connect();
		sign.Send(new SignText("a_b", mode: Mode.NormalHold, priority: true));

		Assert.Equal("a_b", sign.Read(new ReadText(priority: true)).Text);
		Assert.Equal("EMULATOR", sign.Read(new ReadSignInfo()).Firmware);
		Assert.True(_server.IsAppConnected);
		Assert.Equal(["Z00_02F\"", "Z00_02B0", "Z00_02A0_1B0ba_5Fb"], _server.GetLog().Select(e => e.Packet.Contents));
	}

	[Fact]
	public void Stores_the_largest_picture()
	{
		var picture = new SignPicture(Enumerable.Repeat(new string('3', 255), 31), label: "B");
		var text = new SignText(picture.InsertCode);
		using var sign = Connect();
		sign.Send(new AllocateMemory(text, picture));
		sign.Send(picture);

		Assert.Equal(SerialErrors.None, sign.Read(new ReadSerialErrors()));
		Assert.Equal(picture.Rows, _server.Sign.FindFile('B', 'D').Rows);
	}

	[Fact]
	public void Reads_after_a_request_that_gets_no_reply()
	{
		using var sign = Connect();

		Assert.Contains("did not reply", Assert.Throws<NogginSignReplyException>(() => sign.Read(new ReadSignIdentity())).Message);
		Assert.Equal("EMULATOR", sign.Read(new ReadSignInfo()).Firmware);
	}

	[Fact]
	public void Second_app_is_told_that_the_emulator_is_in_use()
	{
		using var first = Connect();
		using var second = new EmulatorSign(_pipeName);

		Assert.Contains("Another app", Assert.Throws<NogginSignConnectionException>(second.Connect).Message);
		Assert.False(second.Connected);

		// The first one still works, and the second one can connect after it has finished
		Assert.Equal("EMULATOR", first.Read(new ReadSignInfo()).Firmware);
		first.Disconnect();
		second.Connect();
		Assert.True(second.Connected);
	}

	[Fact]
	public void Can_connect_many_times_in_a_row()
	{
		for (var i = 0; i < 20; i++)
		{
			using var sign = Connect();
			sign.Send(new SignText($"{i}", priority: true));
		}

		using var last = Connect();
		Assert.Equal("19", last.Read(new ReadText(priority: true)).Text);
	}

	[Fact]
	public async Task Sending_fails_after_the_emulator_closes()
	{
		using var sign = Connect();
		_stop.Cancel();
		await _running;

		Assert.Throws<NogginSignConnectionException>(() =>
		{
			// The first one could be sent before the pipe has finished closing
			for (var i = 0; i < 10; i++)
			{
				sign.Send(new SoftReset());
				Thread.Sleep(50);
			}
		});
		Assert.False(sign.Connected);
	}

	[Fact]
	public void Connecting_without_an_emulator_says_it_is_not_running()
	{
		using var sign = new EmulatorSign("NS.None");

		Assert.Contains("isn't running", Assert.Throws<NogginSignConnectionException>(sign.Connect).Message);
		Assert.Throws<NogginSignConnectionException>(() => sign.Send(new SoftReset()));
	}

	[Fact]
	public async Task Knows_if_an_emulator_is_running()
	{
		Assert.True(await EmulatorServer.IsRunningAsync(_pipeName));
		Assert.False(await EmulatorServer.IsRunningAsync("NS.None"));
	}

	private EmulatorSign Connect()
	{
		var sign = new EmulatorSign(_pipeName);
		sign.Connect();
		return sign;
	}
}
