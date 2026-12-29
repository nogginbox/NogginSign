using EnumsNET;
using NogginSign;
using NogginSign.Constants;
using NogginSign.Exceptions;
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NogginSign.ExampleWpf;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
	private static readonly Item<string>[] NamedColours =
	{
		new Item<string>("Red", Colours.RED),
		new Item<string>("Green", Colours.GREEN),
		new Item<string>("Amber", Colours.AMBER),
		new Item<string>("Dim red", Colours.DIM_RED),
		new Item<string>("Dim green", Colours.DIM_GREEN),
		new Item<string>("Brown", Colours.BROWN),
		new Item<string>("Orange", Colours.ORANGE),
		new Item<string>("Yellow", Colours.YELLOW),
		new Item<string>("Rainbow 1", Colours.RAINBOW_1),
		new Item<string>("Rainbow 2", Colours.RAINBOW_2),
		new Item<string>("Mix", Colours.COLOR_MIX),
		new Item<string>("Auto", Colours.AUTOCOLOR),
	};

	/// <summary>
	/// Sends the name of each colour in that colour, instead of the text
	/// </summary>
	private static readonly Item<string> AllColours = new Item<string>("All colours (sends their names instead of your text)", "");

	/// <summary>
	/// Opening a port has no timeout of its own, and can hang on a Bluetooth port with nothing connected
	/// </summary>
	private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(10);

	private const int StringSize = 32;

	private Sign _sign;

	private string _signPortName;

	public MainWindow()
	{
		InitializeComponent();

		TextPosition.ItemsSource = Enums.GetValues<Position>().Select(p => new Item<Position>(p.AsString(EnumFormat.Description), p)).ToList();
		//TextPosition.DisplayMemberPath = "Name";

		TextMode.ItemsSource = Enums.GetValues<Mode>().Select(p => new Item<Mode>(p.AsString(EnumFormat.Description), p)).ToList();

		TextColour.ItemsSource = new[] { new Item<string>("None", ""), AllColours }.Concat(NamedColours).ToList();

		Loaded += async (sender, e) => await RefreshPorts();
		Closed += (sender, e) => _sign?.Dispose();
	}

	private async void OnRefreshPorts(object sender, RoutedEventArgs e)
	{
		await RefreshPorts();
	}

	private async Task RefreshPorts()
	{
		var selectedPortName = (SignPort.SelectedItem as SerialPortInfo)?.PortName;

		RefreshButton.IsEnabled = false;
		try
		{
			var ports = await Task.Run(SerialPortInfo.GetAll);
			SignPort.ItemsSource = ports;
			SignPort.SelectedItem = ports.FirstOrDefault(p => p.PortName == selectedPortName) ?? ports.FirstOrDefault();
			ShowStatus(ports.Count == 0 ? "No serial ports found. Plug in the sign and press Refresh." : "");
		}
		catch (Exception ex)
		{
			ShowStatus($"Could not list the serial ports. {ex.Message}", isError: true);
		}
		finally
		{
			RefreshButton.IsEnabled = true;
		}
	}

	private async void OnSend(object sender, RoutedEventArgs e)
	{
		var colour = TextColour.SelectedItem as Item<string>;
		string text;
		if (colour == AllColours)
		{
			text = String.Join(" ", NamedColours.Select(c => c.Value + c.Name));
		}
		else if (String.IsNullOrWhiteSpace(SignText.Text))
		{
			// Empty text clears the message, so don't add a colour code to it
			text = "";
		}
		else
		{
			text = colour?.Value + SignText.Text;
		}

		var position = (TextPosition.SelectedItem as Item<Position>)?.Value
			?? Position.Fill;

		var mode = (TextMode.SelectedItem as Item<Mode>)?.Value
			?? Mode.NormalAutoMode;

		var command = new SignText(text, position: position, mode: mode, priority: true);

		await SendCommands(text.Length == 0 ? "Cleared the message" : "Sent", command);
	}

	private async void OnStringSetup(object sender, RoutedEventArgs e)
	{
		if (!StringTemplate.Text.Contains("{}"))
		{
			ShowStatus("Put {} in the text, where the string should go.", isError: true);
			return;
		}

		if (!TryCreateString(out var value))
		{
			return;
		}

		var answer = MessageBox.Show(this, "This erases all the messages stored on the sign. Do you want to continue?",
			"Set up string example", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
		if (answer != MessageBoxResult.OK)
		{
			return;
		}

		var template = new SignText(StringTemplate.Text.Replace("{}", value.InsertCode), mode: Mode.NormalHold);
		await SendCommands("Set up the text and string",
			new AllocateMemory(template, value),
			value,
			template,
			new SetRunSequence(new[] { template }),
			// A priority message would hide the text
			new SignText(null, priority: true));
	}

	private async void OnStringUpdate(object sender, RoutedEventArgs e)
	{
		if (TryCreateString(out var value))
		{
			await SendCommands("Updated the string", value);
		}
	}

	private bool TryCreateString(out SignString value)
	{
		try
		{
			// The size is fixed when the string is allocated, so setting it here rejects updates that are too long
			value = new SignString(StringValue.Text, size: StringSize);
			return true;
		}
		catch (ArgumentException)
		{
			ShowStatus($"The string can't be longer than {StringSize} characters.", isError: true);
			value = null;
			return false;
		}
	}

	/// <summary>
	/// Sends commands to the chosen port and shows what happened
	/// </summary>
	private async Task SendCommands(string doneMessage, params ISignCommand[] commands)
	{
		if (!(SignPort.SelectedItem is SerialPortInfo port))
		{
			ShowStatus("Choose the port that the sign is on.", isError: true);
			return;
		}

		SetSendingEnabled(false);
		ShowStatus($"Sending to {port.PortName}...");
		try
		{
			var signOutput = await SendInBackground(port.PortName, commands);
			Console.WriteLine($"Sign command: {signOutput}");
			ShowStatus($"{doneMessage} on {port.PortName}.");
		}
		catch (Exception ex) when (ex is NogginSignException || ex is TimeoutException)
		{
			ShowStatus(ex.Message, isError: true);
		}
		finally
		{
			SetSendingEnabled(true);
		}
	}

	private void SetSendingEnabled(bool isEnabled)
	{
		SendButton.IsEnabled = isEnabled;
		StringSetupButton.IsEnabled = isEnabled;
		StringUpdateButton.IsEnabled = isEnabled;
	}

	private async Task<string> SendInBackground(string portName, ISignCommand[] commands)
	{
		if (_sign == null || _signPortName != portName)
		{
			_sign?.Dispose();
			_sign = new Sign(portName);
			_signPortName = portName;
		}

		var sign = _sign;
		var sending = Task.Run(() =>
		{
			if (!sign.Connected)
			{
				sign.Connect();
			}
			return String.Join(" ", commands.Select(sign.Send));
		});

		if (await Task.WhenAny(sending, Task.Delay(SendTimeout)) != sending)
		{
			// The attempt can't be cancelled, so leave it to finish and use a new connection next time
			_sign = null;
			_ = sending.ContinueWith(t =>
			{
				_ = t.Exception;
				sign.Dispose();
			}, TaskScheduler.Default);
			throw new TimeoutException($"{portName} is not responding. Is the sign on a different port?");
		}

		return await sending;
	}

	private void ShowStatus(string message, bool isError = false)
	{
		Status.Text = message;
		Status.Foreground = isError ? Brushes.Firebrick : Brushes.Black;
	}
}
