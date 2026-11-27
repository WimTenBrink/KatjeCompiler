namespace KatjeCompiler.Forms;

public sealed class FolderFavoritesDocument : Form
{
    private readonly BrowserSessionService _storage;
    private readonly Action<string> _openFolder;
    private readonly Action<Exception, string> _report;
    private readonly Func<IReadOnlyList<BrowserFolderFavoriteSummary>, CancellationToken, Task<IReadOnlyList<BrowserFolderFavoritePagePlan>>>? _analyzeFavorites;
    private readonly TabControl _pages = new() { Dock = DockStyle.Fill };
    private readonly TextBox _pageName = new() { Width = 220, PlaceholderText = "Page name" };
    private readonly ComboBox _favoritePage = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
    private readonly Button _analyzeButton = new() { Text = "Analyze unassigned with AI", AutoSize = true };
    private readonly TextBox _favoriteName = new() { Width = 220, PlaceholderText = "Favorite name" };
    private readonly TextBox _favoritePath = new() { Width = 420, PlaceholderText = "Folder path" };
    private readonly ToolStripStatusLabel _status = new("Ready") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly CancellationTokenSource _lifetime = new();
    private long? _selectedFavoriteId;
    private long? _selectedPageId;
    private bool _loading;

    private sealed record FavoritePageOption(long? Id, string Name);

    public FolderFavoritesDocument(BrowserSessionService storage, Action<string> openFolder,
        Action<Exception, string> exceptionReporter,
        Func<IReadOnlyList<BrowserFolderFavoriteSummary>, CancellationToken, Task<IReadOnlyList<BrowserFolderFavoritePagePlan>>>? analyzeFavorites = null)
    {
        _storage = storage;
        _openFolder = openFolder;
        _report = exceptionReporter;
        _analyzeFavorites = analyzeFavorites;
        _favoritePage.DisplayMember = nameof(FavoritePageOption.Name);
        Text = "Folder Favorites";
        Size = new Size(1000, 700);
        MinimumSize = new Size(700, 500);

        var pageTools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(6) };
        pageTools.Controls.Add(new Label { Text = "Page:", AutoSize = true, Margin = new Padding(2, 6, 2, 0) });
        pageTools.Controls.Add(_pageName);
        pageTools.Controls.Add(CreateButton("Add page", async (_, _) => await CreatePageAsync()));
        pageTools.Controls.Add(CreateButton("Rename page", async (_, _) => await RenamePageAsync()));
        pageTools.Controls.Add(CreateButton("Delete page", (_, _) => ConfirmDeletePage()));
        var entryTools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(6) };
        entryTools.Controls.Add(new Label { Text = "Save to page:", AutoSize = true, Margin = new Padding(2, 6, 2, 0) });
        entryTools.Controls.Add(_favoritePage);
        entryTools.Controls.Add(_favoriteName);
        entryTools.Controls.Add(_favoritePath);
        entryTools.Controls.Add(CreateButton("Add / update", async (_, _) => await SaveFavoriteAsync()));
        entryTools.Controls.Add(CreateButton("Delete favorite", (_, _) => ConfirmDeleteFavorite()));
        entryTools.Controls.Add(CreateButton("Open folder", (_, _) => OpenSelectedFavorite()));
        _analyzeButton.Click += async (_, _) => await AnalyzeUnassignedFavoritesAsync();
        _analyzeButton.AccessibleDescription = "Send favorite names and folder names (not full paths) to the configured AI provider for grouping.";
        entryTools.Controls.Add(_analyzeButton);
        _pages.SelectedIndexChanged += (_, _) => SelectPage();
        var status = new StatusStrip();
        status.Items.Add(_status);
        var about = new TabPage("About");
        about.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18),
            Text = "Organize folder shortcuts into pages. Favorites can remain unassigned until you organize them. The AI action sends favorite names and folder names, but not full paths, to your configured text-generation provider and only assigns unpaged favorites to suggested pages. Duplicate folder paths are not allowed. Select a favorite to edit or open it in the Folder Browser tree; opening a favorite does not create a separate File Browser. Removing a page also removes all folder favorites on that page."
        });
        var outerTabs = new TabControl { Dock = DockStyle.Fill };
        var favoritesPage = new TabPage("Favorites");
        favoritesPage.Controls.Add(_pages);
        favoritesPage.Controls.Add(entryTools);
        favoritesPage.Controls.Add(pageTools);
        favoritesPage.Controls.Add(status);
        outerTabs.TabPages.Add(favoritesPage);
        outerTabs.TabPages.Add(about);
        Controls.Add(outerTabs);
        Shown += async (_, _) => await ReloadAsync();
        FormClosing += (_, _) => _lifetime.Cancel();
        FormClosed += (_, _) => _lifetime.Dispose();
    }

    private static Button CreateButton(string label, EventHandler handler)
    {
        var button = new Button { Text = label, AutoSize = true };
        button.Click += handler;
        return button;
    }

    private void AddFavoritesTab(string title, FavoritePageOption option, IEnumerable<BrowserFolderFavoriteSummary> favorites)
    {
        var list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false, MultiSelect = false };
        list.Columns.Add("Name", 240);
        list.Columns.Add("Folder path", 650);
        foreach (BrowserFolderFavoriteSummary favorite in favorites)
        {
            var row = new ListViewItem(favorite.Name) { Tag = favorite };
            row.SubItems.Add(favorite.Path);
            list.Items.Add(row);
        }
        list.SelectedIndexChanged += (_, _) => SelectFavorite(list);
        list.DoubleClick += (_, _) => OpenFavorite(list);
        var tab = new TabPage(title) { Tag = option };
        tab.Controls.Add(list);
        _pages.TabPages.Add(tab);
    }

    private async Task ReloadAsync(long? preferredPageId = null, long? preferredFavoriteId = null)
    {
        try
        {
            _loading = true;
            IReadOnlyList<BrowserFolderFavoritePageSummary> pages = await _storage.GetFolderFavoritePagesAsync(_lifetime.Token);
            IReadOnlyList<BrowserFolderFavoriteSummary> favorites = await _storage.GetFolderFavoritesAsync(_lifetime.Token);
            _pages.TabPages.Clear();
            _favoritePage.Items.Clear();
            _favoritePage.Items.Add(new FavoritePageOption(null, "Unassigned (no page)"));
            foreach (BrowserFolderFavoritePageSummary page in pages)
            {
                FavoritePageOption option = new(page.Id, page.Name);
                _favoritePage.Items.Add(option);
                AddFavoritesTab(page.Name, option, favorites.Where(item => item.PageId == page.Id));
            }
            FavoritePageOption unassigned = (FavoritePageOption)_favoritePage.Items[0]!;
            AddFavoritesTab(unassigned.Name, unassigned, favorites.Where(item => item.PageId is null));
            BrowserFolderFavoritePageSummary? targetPage = pages.FirstOrDefault(item => item.Id == preferredPageId);
            FavoritePageOption target = targetPage is null ? unassigned :
                _favoritePage.Items.Cast<FavoritePageOption>().Single(item => item.Id == targetPage.Id);
            _favoritePage.SelectedItem = target;
            _pages.SelectedTab = _pages.TabPages.Cast<TabPage>().Single(tab => ((FavoritePageOption)tab.Tag!).Id == target.Id);
            _selectedPageId = target.Id;
            _pageName.Text = target.Id is null ? string.Empty : target.Name;
            _favoriteName.Clear();
            _favoritePath.Clear();
            _selectedFavoriteId = null;
            if (preferredFavoriteId is long favoriteId)
            {
                foreach (TabPage tab in _pages.TabPages)
                {
                    if (tab.Controls.OfType<ListView>().FirstOrDefault() is not { } list) continue;
                    ListViewItem? row = list.Items.Cast<ListViewItem>().FirstOrDefault(item => (item.Tag as BrowserFolderFavoriteSummary)?.Id == favoriteId);
                    if (row?.Tag is BrowserFolderFavoriteSummary favorite)
                    {
                        row.Selected = true;
                        row.EnsureVisible();
                        SetSelectedFavorite(favorite);
                        break;
                    }
                }
            }
            _analyzeButton.Enabled = _analyzeFavorites is not null && favorites.Any(item => item.PageId is null);
            _status.Text = $"{pages.Count:N0} page(s), {favorites.Count:N0} favorite(s), {favorites.Count(item => item.PageId is null):N0} unassigned";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception) { _report(exception, "Load folder favorites"); }
        finally { _loading = false; }
    }

    private async Task CreatePageAsync()
    {
        try
        {
            BrowserFolderFavoritePageSummary page = await _storage.CreateFolderFavoritePageAsync(_pageName.Text, _lifetime.Token);
            await ReloadAsync(page.Id);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or IOException)
        {
            _status.Text = $"Could not create page: {exception.Message}";
            _report(exception, "Create folder favorites page");
        }
    }

    private async Task RenamePageAsync()
    {
        if (_selectedPageId is not long id) { _status.Text = "Select a page to rename."; return; }
        try
        {
            await _storage.RenameFolderFavoritePageAsync(id, _pageName.Text, _lifetime.Token);
            await ReloadAsync(id);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or KeyNotFoundException or IOException)
        {
            _status.Text = $"Could not rename page: {exception.Message}";
            _report(exception, "Rename folder favorites page");
        }
    }

    private void ConfirmDeletePage()
    {
        if (_selectedPageId is not long id) { _status.Text = "Select a page to delete."; return; }
        string name = _pageName.Text;
        ShowConfirmation($"Delete the '{name}' page and all folder favorites on it?", async () =>
        {
            await _storage.DeleteFolderFavoritePageAsync(id, _lifetime.Token);
            await ReloadAsync();
        });
    }

    private async Task SaveFavoriteAsync()
    {
        if (_favoritePage.SelectedItem is not FavoritePageOption page)
        {
            _status.Text = "Select a favorites page or the unassigned option.";
            return;
        }
        try
        {
            if (_selectedFavoriteId is long id)
            {
                await _storage.UpdateFolderFavoriteAsync(id, page.Id, _favoriteName.Text, _favoritePath.Text, _lifetime.Token);
                await ReloadAsync(page.Id, id);
            }
            else
            {
                BrowserFolderFavoriteSummary added = await _storage.AddFolderFavoriteAsync(page.Id, _favoriteName.Text, _favoritePath.Text, _lifetime.Token);
                await ReloadAsync(page.Id, added.Id);
            }
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or IOException or KeyNotFoundException)
        {
            _status.Text = $"Could not save favorite: {exception.Message}";
            _report(exception, "Save folder favorite");
        }
    }

    private void ConfirmDeleteFavorite()
    {
        if (_selectedFavoriteId is not long id) { _status.Text = "Select a favorite to delete."; return; }
        ShowConfirmation($"Delete the folder favorite '{_favoriteName.Text}'?", async () =>
        {
            await _storage.DeleteFolderFavoriteAsync(id, _lifetime.Token);
            await ReloadAsync(_selectedPageId);
        });
    }

    private void ShowConfirmation(string message, Func<Task> confirmed)
    {
        var document = new BrowserConfirmationDocument(message, async () =>
        {
            try { await confirmed(); }
            catch (Exception exception) { _report(exception, "Delete folder favorite"); }
        }) { MdiParent = MdiParent };
        document.Show();
        document.Activate();
    }

    private void SelectPage()
    {
        if (_loading || _pages.SelectedTab?.Tag is not FavoritePageOption page) return;
        _selectedPageId = page.Id;
        _pageName.Text = page.Id is null ? string.Empty : page.Name;
        _favoritePage.SelectedItem = _favoritePage.Items.Cast<FavoritePageOption>().FirstOrDefault(item => item.Id == page.Id);
        _selectedFavoriteId = null;
        _favoriteName.Clear();
        _favoritePath.Clear();
    }

    private void SelectFavorite(ListView list)
    {
        if (_loading || list.SelectedItems.Count == 0 || list.SelectedItems[0].Tag is not BrowserFolderFavoriteSummary favorite) return;
        SetSelectedFavorite(favorite);
    }

    private void SetSelectedFavorite(BrowserFolderFavoriteSummary favorite)
    {
        _selectedFavoriteId = favorite.Id;
        _selectedPageId = favorite.PageId;
        _favoritePage.SelectedItem = _favoritePage.Items.Cast<FavoritePageOption>().FirstOrDefault(item => item.Id == favorite.PageId);
        _pageName.Text = favorite.PageId is null ? string.Empty : favorite.PageName;
        _favoriteName.Text = favorite.Name;
        _favoritePath.Text = favorite.Path;
    }

    private void OpenFavorite(ListView list)
    {
        if (list.SelectedItems.Count > 0 && list.SelectedItems[0].Tag is BrowserFolderFavoriteSummary favorite)
            _openFolder(favorite.Path);
    }

    private void OpenSelectedFavorite()
    {
        if (_selectedFavoriteId is null || string.IsNullOrWhiteSpace(_favoritePath.Text))
        {
            _status.Text = "Select a folder favorite to open.";
            return;
        }
        _openFolder(_favoritePath.Text);
    }

    private async Task AnalyzeUnassignedFavoritesAsync()
    {
        if (_analyzeFavorites is null) return;
        try
        {
            IReadOnlyList<BrowserFolderFavoriteSummary> favorites = (await _storage.GetFolderFavoritesAsync(_lifetime.Token))
                .Where(item => item.PageId is null).ToArray();
            if (favorites.Count == 0)
            {
                _status.Text = "There are no unassigned favorites to organize.";
                _analyzeButton.Enabled = false;
                return;
            }
            _analyzeButton.Enabled = false;
            _status.Text = $"Analyzing {favorites.Count:N0} unassigned favorite(s)…";
            IReadOnlyList<BrowserFolderFavoritePagePlan> plan = await _analyzeFavorites(favorites, _lifetime.Token);
            await _storage.ApplyFolderFavoriteOrganizationAsync(plan, _lifetime.Token);
            await ReloadAsync(plan.FirstOrDefault()?.Name is { } pageName
                ? (await _storage.GetFolderFavoritePagesAsync(_lifetime.Token)).FirstOrDefault(item => item.Name.Equals(pageName, StringComparison.OrdinalIgnoreCase))?.Id
                : null);
            _status.Text = $"Organized {favorites.Count:N0} favorite(s) into {plan.Count:N0} page(s).";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception)
        {
            _status.Text = $"Could not organize favorites: {exception.Message}";
            _report(exception, "Analyze and organize folder favorites");
        }
        finally
        {
            if (!IsDisposed)
            {
                ListView? unassignedList = _pages.TabPages.Cast<TabPage>().LastOrDefault()?.Controls.OfType<ListView>().FirstOrDefault();
                _analyzeButton.Enabled = _analyzeFavorites is not null && unassignedList?.Items.Count > 0;
            }
        }
    }
}

internal sealed class BrowserConfirmationDocument : Form
{
    public BrowserConfirmationDocument(string message, Action confirm)
    {
        Text = "Confirm folder favorite removal";
        Size = new Size(480, 190);
        MinimumSize = new Size(400, 160);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 2 };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Dock = DockStyle.Fill, Text = message, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        var cancel = new Button { Text = "Cancel", AutoSize = true };
        cancel.Click += (_, _) => Close();
        var delete = new Button { Text = "Delete", AutoSize = true };
        delete.Click += (_, _) => { confirm(); Close(); };
        buttons.Controls.AddRange([cancel, delete]);
        layout.Controls.Add(buttons, 0, 1);
        Controls.Add(layout);
    }
}
