namespace KatjeCompiler.Forms;

public sealed class ArduinoBoardManagerDocument : Form
{
    private readonly ArduinoBoardManagerService _catalog;
    private readonly AiTaskQueueService _tasks;
    private readonly Action<Exception, string> _report;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Dictionary<string, ListBox> _boardsByCategory = new(StringComparer.OrdinalIgnoreCase);
    private readonly TextBox _boardName = new() { Width = 260, PlaceholderText = "Board name" };
    private readonly TextBox _boardFqbn = new() { Width = 300, PlaceholderText = "FQBN, e.g. esp8266:esp8266:nodemcuv2" };
    private readonly ToolStripStatusLabel _status = new("Manage the board list stored by this application") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };

    public ArduinoBoardManagerDocument(ArduinoBoardManagerService catalog, AiTaskQueueService tasks, Action<Exception, string> report)
    {
        _catalog = catalog;
        _tasks = tasks;
        _report = report;
        Text = "Arduino Board Manager";
        Width = 900;
        Height = 650;
        MinimumSize = new Size(700, 500);

        var pages = new TabControl { Dock = DockStyle.Fill };
        foreach (string category in ArduinoBoardManagerService.Categories)
        {
            var page = new TabPage(category);
            var list = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, DisplayMember = nameof(ArduinoManagedBoard.DisplayName) };
            _boardsByCategory.Add(category, list);
            var editor = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(6) };
            editor.Controls.Add(new Label { Text = "Board name:", AutoSize = true, Padding = new Padding(0, 7, 0, 0) });
            editor.Controls.Add(_boardName);
            editor.Controls.Add(new Label { Text = "FQBN:", AutoSize = true, Padding = new Padding(0, 7, 0, 0) });
            editor.Controls.Add(_boardFqbn);
            var add = new Button { Text = "Add to application", AutoSize = true };
            add.Click += async (_, _) => await AddBoardAsync(category);
            var remove = new Button { Text = "Remove selected", AutoSize = true };
            remove.Click += async (_, _) => await RemoveBoardAsync(category);
            editor.Controls.AddRange([add, remove]);
            var content = new Panel { Dock = DockStyle.Fill };
            content.Controls.Add(list);
            content.Controls.Add(editor);
            page.Controls.Add(content);
            pages.TabPages.Add(page);
        }

        var information = new TabPage("About this catalog");
        information.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20),
            Text = "This is the Arduino board list managed by KatjeCompiler. Adding or removing an entry only changes this application's catalog and project-creation choices. It does not install or uninstall Arduino CLI board packages or change system configuration. To compile a board, its matching core must still be installed using Arduino CLI. The purpose tabs group boards for easier selection; they do not restrict which Arduino libraries or project features can be used."
        });
        pages.TabPages.Add(information);
        var status = new StatusStrip();
        status.Items.Add(_status);
        Controls.Add(pages);
        Controls.Add(status);
        Shown += async (_, _) => await LoadBoardsAsync();
        FormClosing += (_, _) => _lifetime.Cancel();
        FormClosed += (_, _) => _lifetime.Dispose();
    }

    private async Task LoadBoardsAsync()
    {
        try
        {
            _status.Text = "Loading the application board catalog...";
            IReadOnlyList<ArduinoManagedBoard> boards = await _tasks.Enqueue("Load application Arduino board catalog",
                context => _catalog.LoadAsync(context.CancellationToken), _lifetime.Token);
            foreach ((string category, ListBox list) in _boardsByCategory)
            {
                list.BeginUpdate();
                list.Items.Clear();
                list.Items.AddRange(boards.Where(board => board.Category.Equals(category, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(board => board.Name, StringComparer.OrdinalIgnoreCase).Cast<object>().ToArray());
                list.EndUpdate();
            }
            _status.Text = $"Loaded {boards.Count} application board(s). Changes here do not install or remove system board packages.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception)
        {
            _status.Text = "Could not load the application board catalog.";
            _report(exception, "Load application Arduino board catalog");
        }
    }

    private async Task AddBoardAsync(string category)
    {
        string name = _boardName.Text.Trim();
        string fqbn = _boardFqbn.Text.Trim();
        try
        {
            _status.Text = $"Adding {name} to the application catalog...";
            IReadOnlyList<ArduinoManagedBoard> boards = await _tasks.Enqueue("Add board to application catalog",
                context => _catalog.AddAsync(new ArduinoManagedBoard(name, fqbn, category), context.CancellationToken), _lifetime.Token);
            _boardName.Clear();
            _boardFqbn.Clear();
            PopulateLists(boards);
            _status.Text = $"Added {name} to the application's {category} list. No system package was installed.";
        }
        catch (OperationCanceledException) { _status.Text = "Adding board cancelled."; }
        catch (Exception exception)
        {
            _status.Text = "Board was not added to the application catalog.";
            _report(exception, "Add board to application catalog");
        }
    }

    private async Task RemoveBoardAsync(string category)
    {
        if (_boardsByCategory[category].SelectedItem is not ArduinoManagedBoard selected)
        {
            _status.Text = "Select a board in this tab first.";
            return;
        }
        try
        {
            IReadOnlyList<ArduinoManagedBoard> boards = await _tasks.Enqueue("Remove board from application catalog",
                context => _catalog.RemoveAsync(selected.Fqbn, context.CancellationToken), _lifetime.Token);
            PopulateLists(boards);
            _status.Text = $"Removed {selected.Name} from this application's catalog. No system package was changed.";
        }
        catch (OperationCanceledException) { _status.Text = "Removing board cancelled."; }
        catch (Exception exception)
        {
            _status.Text = "Board was not removed from the application catalog.";
            _report(exception, "Remove board from application catalog");
        }
    }

    private void PopulateLists(IReadOnlyList<ArduinoManagedBoard> boards)
    {
        foreach ((string category, ListBox list) in _boardsByCategory)
        {
            list.BeginUpdate();
            list.Items.Clear();
            list.Items.AddRange(boards.Where(board => board.Category.Equals(category, StringComparison.OrdinalIgnoreCase))
                .OrderBy(board => board.Name, StringComparer.OrdinalIgnoreCase).Cast<object>().ToArray());
            list.EndUpdate();
        }
    }
}
