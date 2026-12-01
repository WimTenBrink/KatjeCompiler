namespace KatjeCompiler.Forms;

public sealed class ArduinoProjectHelpPage : TabPage
{
    private sealed record ManualChoice(string Name, string? Fqbn, Func<string> Load)
    {
        public override string ToString() => Name;
    }

    private readonly AiTaskQueueService _tasks;
    private readonly CancellationToken _lifetimeToken;
    private readonly ComboBox _manuals = new() { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly RichTextBox _content = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        WordWrap = true,
        DetectUrls = true,
        BackColor = Color.White,
        BorderStyle = BorderStyle.None,
        Font = new Font("Segoe UI", 10F),
        ScrollBars = RichTextBoxScrollBars.Vertical
    };
    private readonly Label _error = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Visible = false };
    private int _manualSelectionVersion;

    public ArduinoProjectHelpPage(AiTaskQueueService tasks, CancellationToken lifetimeToken) : base("Help")
    {
        _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));
        _lifetimeToken = lifetimeToken;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(8) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(_manuals, 0, 0);
        var contentPanel = new Panel { Dock = DockStyle.Fill };
        contentPanel.Controls.Add(_content);
        contentPanel.Controls.Add(_error);
        layout.Controls.Add(contentPanel, 0, 1);
        Controls.Add(layout);
        _manuals.SelectedIndexChanged += async (_, _) => await ShowSelectedManualAsync();
        _manuals.Items.Add(new ManualChoice("Arduino project workflow", null, LoadProjectWorkflow));
        _manuals.SelectedIndex = 0;
    }

    public void SetBoards(IEnumerable<ArduinoBoard> boards, string? selectedFqbn)
    {
        string? selectedName = (_manuals.SelectedItem as ManualChoice)?.Name;
        var choices = boards
            .DistinctBy(board => board.Fqbn, StringComparer.OrdinalIgnoreCase)
            .OrderBy(board => board.Name, StringComparer.OrdinalIgnoreCase)
            .Select(board => new ManualChoice($"{board.Name} ({board.Fqbn})", board.Fqbn, () => LoadBoardManual(board)))
            .ToArray();
        _manuals.BeginUpdate();
        try
        {
            _manuals.Items.Clear();
            _manuals.Items.Add(new ManualChoice("Arduino project workflow", null, LoadProjectWorkflow));
            _manuals.Items.AddRange(choices.Cast<object>().ToArray());
            ManualChoice? selected = choices.FirstOrDefault(choice => choice.Name.Equals(selectedName, StringComparison.OrdinalIgnoreCase))
                ?? choices.FirstOrDefault(choice => choice.Fqbn?.Equals(selectedFqbn, StringComparison.OrdinalIgnoreCase) == true);
            _manuals.SelectedItem = selected ?? _manuals.Items[0];
        }
        finally { _manuals.EndUpdate(); }
    }

    private async Task ShowSelectedManualAsync()
    {
        if (_manuals.SelectedItem is not ManualChoice choice) return;
        int selectionVersion = ++_manualSelectionVersion;
        _error.Visible = false;
        try
        {
            string renderedRtf = await _tasks.Enqueue($"Render {choice.Name}", context =>
            {
                context.AddMessage("System", $"Loading the {choice.Name} manual.");
                return Task.FromResult(MarkdownRichTextRenderer.Render(choice.Load()));
            }, _lifetimeToken);
            if (IsDisposed || selectionVersion != _manualSelectionVersion) return;
            _content.Rtf = renderedRtf;
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed && selectionVersion == _manualSelectionVersion) ShowError("Manual loading cancelled.");
        }
        catch (Exception exception)
        {
            if (!IsDisposed && selectionVersion == _manualSelectionVersion) ShowError($"Could not load {choice.Name}: {exception.Message}");
        }
    }

    private void ShowError(string message)
    {
        _error.Text = message;
        _error.Visible = true;
        _error.BringToFront();
    }

    private static string LoadProjectWorkflow() => """
        # Arduino projects in KatjeCompiler

        Arduino project sources are stored as separate `.c` sections in the project's `src` folder. `setup.c` is combined first, then `main.c`, then other sections in filename order. The IDE writes a combined-source preview and stages the same text as an Arduino `.ino` sketch. Arduino CLI compiles the staged sketch with the selected board's core; Arduino libraries and board APIs commonly use C++ even though the editor files use a `.c` extension.

        Choose the board in the project toolbar. The board list combines installed Arduino CLI definitions with the application's board catalog and is cached in memory until **Refresh boards** is used. Catalog entries are only choices; the corresponding Arduino core and libraries must be installed before compiling.

        **Generate combined code** saves the sections, creates the combined preview and staged sketch, and does not compile. **Compile** shows the full Arduino CLI command line and streams verbose board-compiler commands and output into **Build Output** while the compiler runs. After a successful build, the sketch's board-specific assembly is generated from Arduino CLI's compilation database and shown in **Assembly Output** (also saved under `obj`). **Upload** compiles first, then uploads the compiled binaries from the project's board-specific `bin` folder to the selected detected port. Build products are stored in the project's `bin` and `obj` folders.

        The **Project Files** tab indexes the project folder. Double-click a file to open it. The **Serial Monitor** tab reads and writes text on the selected port and baud rate. The **Board Simulation Log** records manually entered events; it does not emulate firmware, pins, or electrical behavior.

        Use **Arduino > Board Manager...** to add and remove application-local board choices. Managing a catalog entry does not install or remove a board core from Arduino CLI.
        """;

    private static string LoadBoardManual(ArduinoBoard board)
    {
        string fqbn = board.Fqbn;
        string description;
        string hardware;
        string communication;
        string cautions;

        if (fqbn.Contains("rpipicow", StringComparison.OrdinalIgnoreCase))
        {
            description = "The Raspberry Pi Pico W is a compact development board built around the RP2040 dual-core microcontroller. It adds 2.4 GHz Wi-Fi (and Bluetooth support on supported firmware/core versions) through its wireless module; radio APIs depend on the Arduino core installed for this FQBN.";
            hardware = "The board provides 26 exposed 3.3 V GPIO pins with digital I/O, PWM, SPI, I2C, and UART functions, plus onboard LED and USB device support. The RP2040 has 264 KB SRAM; the Pico W board includes external flash, commonly 2 MB.";
            communication = "USB serial is available through the board's USB connection. Wi-Fi can provide network communication when supported by the selected core and its libraries.";
            cautions = "GPIO is 3.3 V only and is not 5 V tolerant. Confirm the selected core's Wi-Fi and Bluetooth library APIs; examples written for another Pico core may not compile unchanged.";
        }
        else if (fqbn.Contains("rpipico", StringComparison.OrdinalIgnoreCase))
        {
            description = "The Raspberry Pi Pico is a compact development board built around the RP2040 dual-core microcontroller. It has no onboard Wi-Fi; choose the Pico W when wireless networking is required.";
            hardware = "The board provides 26 exposed 3.3 V GPIO pins with digital I/O, PWM, SPI, I2C, and UART functions, plus an onboard LED and USB device support. The RP2040 has 264 KB SRAM; the board includes external flash, commonly 2 MB.";
            communication = "Use USB serial for communication with KatjeCompiler or another host. Network access requires an external network module or a different board.";
            cautions = "GPIO is 3.3 V only and is not 5 V tolerant. Pin functions and core-specific APIs should be checked against the board pinout and selected RP2040 core.";
        }
        else if (fqbn.Contains("nodemcuv2", StringComparison.OrdinalIgnoreCase) || fqbn.Contains("nodemcu", StringComparison.OrdinalIgnoreCase))
        {
            description = "NodeMCU ESP8266 is a Wi-Fi development board based on the ESP8266 SoC. The development-board module typically combines the ESP8266, USB-to-UART bridge, 3.3 V regulator, and flash memory.";
            hardware = "The board exposes ESP8266 GPIO and commonly labels pins with D-numbers (for example, D4 maps to GPIO 2 on many NodeMCU revisions). It also provides a USB connection for power, programming, and serial data.";
            communication = "The ESP8266 provides 2.4 GHz Wi-Fi. USB serial is available through the USB-to-UART bridge; network APIs are supplied by the ESP8266 Arduino core.";
            cautions = "GPIO is 3.3 V only. D-number labels vary by board convention, and some GPIO pins affect boot mode or are reserved. Verify the exact board revision's pinout before connecting hardware.";
        }
        else if (fqbn.Contains("esp8266:esp8266:generic", StringComparison.OrdinalIgnoreCase) && fqbn.Contains("eesz=1M", StringComparison.OrdinalIgnoreCase))
        {
            description = "This application entry represents the ESP-01 module using the ESP8266 core's Generic ESP8266 Module target with a 1 MB flash layout. ESP-01 is a small Wi-Fi module rather than a NodeMCU-style development board.";
            hardware = "The module exposes very few usable GPIO pins, principally GPIO0 and GPIO2, alongside UART TX/RX. It has no onboard USB connector; programming and serial access generally require a suitable USB-to-UART adapter.";
            communication = "The ESP8266 provides 2.4 GHz Wi-Fi. The UART is used for programming and serial communication; Wi-Fi APIs come from the ESP8266 Arduino core.";
            cautions = "Use a stable 3.3 V supply capable of the ESP8266's current peaks. All pins are 3.3 V only. GPIO0/GPIO2 and UART pins participate in boot/programming behavior; do not assume the NodeMCU pin layout.";
        }
        else if (fqbn.Contains("attinyx5", StringComparison.OrdinalIgnoreCase) || fqbn.Contains("attiny85", StringComparison.OrdinalIgnoreCase))
        {
            description = "The ATtiny85 is a small 8-bit AVR microcontroller intended for compact, low-resource embedded tasks. The application catalog entry targets the ATTinyCore package; the exact board configuration and clock settings depend on that core.";
            hardware = "The ATtiny85 provides 8 KB flash, 512 bytes SRAM, 512 bytes EEPROM, and a small set of multifunction pins. Several pins have alternate analog, timer, or serial functions; RESET shares a pin unless fuse settings are changed.";
            communication = "The chip has no built-in Wi-Fi or native USB. Serial-style protocols can be implemented through available pins and core/library support; programming typically requires an ISP programmer or a supported bootloader.";
            cautions = "Check supply voltage, clock, pin mapping, and programming method for the actual package and core options. Changing fuses can disable ordinary ISP recovery if the configuration is incorrect.";
        }
        else
        {
            description = $"{board.Name} is the board name reported for this Arduino CLI target. Its fully qualified board name is `{fqbn}`. The FQBN identifies a software board definition, not necessarily every hardware revision sold under the same name.";
            hardware = "Hardware capabilities, pin mapping, voltage limits, memory sizes, and onboard components are specific to the physical board revision and its installed Arduino core. Check the manufacturer's documentation and the board package's reference before wiring hardware.";
            communication = "Supported USB, serial, and network features depend on the physical board and its installed core. Use the connected-board detector and project port selector to inspect ports recognized by the system.";
            cautions = "The catalog or installed board list cannot verify the exact physical revision. Do not infer voltage tolerance or pinout from an FQBN alone; consult the board datasheet before connecting external circuits.";
        }

        return $"""
            # {board.Name}

            ## Arduino CLI target

            `{fqbn}`

            ## What it is

            {description}

            ## Hardware and capabilities

            {hardware}

            ## Communication

            {communication}

            ## Safe use and compatibility

            {cautions}

            ## KatjeCompiler workflow

            Choose this board in the Arduino project toolbar. Make sure its Arduino core is installed, then use **Generate combined code** to inspect the sketch, **Compile** to build it, and **Upload** to flash it to a detected port. The project's **Serial Monitor** is useful for device logs and host communication.
            """;
    }
}
