using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using NogginSign.Emulator;
using NogginSign.Emulator.Components;

// Browsers treat any name that ends in .localhost as this computer
const string HostName = "nogginsign-emulator.localhost";

// Usually the same, so that the page can be bookmarked or reloaded
const int PreferredPort = 5210;

var options = EmulatorOptions.Parse(args, out var error);
if (options == null)
{
	Console.Error.WriteLine(error);
	return 1;
}

if (options.ShowHelp)
{
	Console.WriteLine(EmulatorOptions.Usage);
	return 0;
}

if (await EmulatorServer.IsRunningAsync())
{
	Console.Error.WriteLine("The emulator is already running. Close that one first.");
	return 1;
}

// The files for the page are with the app, but a tool runs in whichever folder the user is in
var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
builder.WebHost.UseStaticWebAssets();
builder.Logging.SetMinimumLevel(LogLevel.Warning);

// Only this computer can connect, and other websites can't pretend to be this one. Port 0 means any that is free.
var port = IsPortFree(PreferredPort) ? PreferredPort : 0;
builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, port));
builder.Configuration["AllowedHosts"] = $"{HostName};127.0.0.1;localhost";

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<EmulatedSign>(_ => new EmulatedSign());
builder.Services.AddSingleton(services => new SignDisplay(services.GetRequiredService<EmulatedSign>(), options.Width, options.Height));
builder.Services.AddSingleton(services => new EmulatorServer(services.GetRequiredService<EmulatedSign>()));

var app = builder.Build();
app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

await app.StartAsync();
var plainAddress = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
var address = $"http://{HostName}:{new Uri(plainAddress).Port}";
Console.WriteLine($"The sign is at {address}");
Console.WriteLine($"If your browser can't open that, use {plainAddress}");
Console.WriteLine("Press Ctrl+C to stop it.");
if (options.OpenBrowser)
{
	OpenBrowser(address);
}

var serving = app.Services.GetRequiredService<EmulatorServer>().RunAsync(app.Lifetime.ApplicationStopping);
await Task.WhenAny(serving, app.WaitForShutdownAsync());
if (!app.Lifetime.ApplicationStopping.IsCancellationRequested)
{
	// Apps can't connect any more, so stop instead of looking like it still works
	await app.StopAsync();
}
await serving;
await app.DisposeAsync();
return 0;

static bool IsPortFree(int port)
{
	using var listener = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true };
	try
	{
		listener.Start();
		return true;
	}
	catch (SocketException)
	{
		return false;
	}
}

static void OpenBrowser(string address)
{
	try
	{
		using var _ = Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
	}
	catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or PlatformNotSupportedException)
	{
		Console.WriteLine("Open that address in a browser to see it.");
	}
}
