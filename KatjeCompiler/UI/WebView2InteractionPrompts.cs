namespace KatjeCompiler.UI;

public static class WebView2InteractionPrompts
{
    public static async Task InitializeAsync(WebView2 webView, CoreWebView2Environment? environment, IWin32Window owner)
    {
        ArgumentNullException.ThrowIfNull(webView);
        ArgumentNullException.ThrowIfNull(owner);
        await webView.EnsureCoreWebView2Async(environment);
        CoreWebView2 core = webView.CoreWebView2;
        core.Settings.AreDefaultScriptDialogsEnabled = false;
        core.PermissionRequested += (_, args) =>
        {
            args.SavesInProfile = false;
            string host = Uri.TryCreate(args.Uri, UriKind.Absolute, out Uri? uri) ? uri.DnsSafeHost : "this website";
            string permission = args.PermissionKind switch
            {
                CoreWebView2PermissionKind.Notifications => "send notifications",
                CoreWebView2PermissionKind.Geolocation => "access your location",
                CoreWebView2PermissionKind.Microphone => "use your microphone",
                CoreWebView2PermissionKind.Camera => "use your camera",
                CoreWebView2PermissionKind.ClipboardRead => "read clipboard contents",
                CoreWebView2PermissionKind.OtherSensors => "access device sensors",
                CoreWebView2PermissionKind.MidiSystemExclusiveMessages => "send or receive MIDI system-exclusive messages",
                _ => $"use the {args.PermissionKind} permission"
            };
            DialogResult result = MessageBox.Show(owner,
                $"{host} wants to {permission}.\r\n\r\nAllow this request?",
                "Website permission request", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);
            args.State = result == DialogResult.Yes
                ? CoreWebView2PermissionState.Allow
                : CoreWebView2PermissionState.Deny;
        };
        core.ScriptDialogOpening += (_, args) =>
        {
            string host = Uri.TryCreate(args.Uri, UriKind.Absolute, out Uri? uri) ? uri.DnsSafeHost : "This website";
            string message = LimitText(args.Message, 2000);
            switch (args.Kind)
            {
                case CoreWebView2ScriptDialogKind.Alert:
                    MessageBox.Show(owner, message, $"Message from {host}", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    args.Accept();
                    break;
                case CoreWebView2ScriptDialogKind.Confirm:
                    if (MessageBox.Show(owner, message, $"Confirmation from {host}", MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                        args.Accept();
                    break;
                case CoreWebView2ScriptDialogKind.Prompt:
                    if (ShowPrompt(owner, host, message, args.DefaultText, out string response))
                    {
                        args.ResultText = response;
                        args.Accept();
                    }
                    break;
                case CoreWebView2ScriptDialogKind.Beforeunload:
                    if (MessageBox.Show(owner, "This page asks whether you want to leave.", $"Leave {host}?",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                        args.Accept();
                    break;
            }
        };
    }

    private static bool ShowPrompt(IWin32Window owner, string host, string message, string defaultText, out string response)
    {
        using var dialog = new Form
        {
            Text = $"Input requested by {host}",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            ClientSize = new Size(480, 150)
        };
        var prompt = new Label
        {
            AutoSize = false,
            Location = new Point(12, 12),
            Size = new Size(456, 48),
            Text = message
        };
        var input = new TextBox
        {
            Location = new Point(12, 66),
            Size = new Size(456, 23),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            Text = defaultText
        };
        var accept = new Button
        {
            Text = "Allow",
            DialogResult = DialogResult.OK,
            Location = new Point(312, 108),
            Size = new Size(75, 28)
        };
        var cancel = new Button
        {
            Text = "Block",
            DialogResult = DialogResult.Cancel,
            Location = new Point(393, 108),
            Size = new Size(75, 28)
        };
        dialog.Controls.AddRange([prompt, input, accept, cancel]);
        dialog.AcceptButton = accept;
        dialog.CancelButton = cancel;
        dialog.Shown += (_, _) =>
        {
            input.SelectAll();
            input.Focus();
        };
        bool accepted = dialog.ShowDialog(owner) == DialogResult.OK;
        response = accepted ? input.Text : string.Empty;
        return accepted;
    }

    private static string LimitText(string value, int maximumLength) =>
        value.Length <= maximumLength ? value : value[..maximumLength] + "…";
}
