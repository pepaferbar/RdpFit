namespace RdpFit;

internal sealed class ConnectDialog : Form
{
    private enum Mode { None, Group, Server }

    private sealed record GroupChoice(ServerGroup? Group, string Text)
    {
        public override string ToString() => Text;
    }

    private const string PendingServerText = "(nové připojení)";
    private const string NoGroupText = "(bez skupiny)";
    private const string UserPlaceholder = @"DOMÉNA\uživatel";

    private ConnectionTree _data;
    private readonly TreeView _tree = new()
    {
        Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, HideSelection = false,
        ShowLines = false, ShowRootLines = true, ShowPlusMinus = true, FullRowSelect = true, ShowNodeToolTips = true,
        Margin = new Padding(0, 0, 0, 6),
    };

    private readonly TextBox _groupName = new() { Dock = DockStyle.Fill };
    private readonly TextBox _serverName = new() { Dock = DockStyle.Fill, PlaceholderText = "nepovinné" };
    private readonly ComboBox _groupChoice = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _server = new() { Dock = DockStyle.Fill, PlaceholderText = "server" };
    private readonly TextBox _port = new() { Dock = DockStyle.Fill, PlaceholderText = "3389" };
    private readonly TextBox _user = new() { Dock = DockStyle.Fill, PlaceholderText = UserPlaceholder };
    private readonly TextBox _password = new() { Dock = DockStyle.Fill, UseSystemPasswordChar = true };
    private readonly Label _pwdInfo = new() { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 0, 3, 3) };
    private readonly Button _forgetPassword = new() { Text = "Zapomenout heslo", AutoSize = true, Margin = new Padding(3, 0, 3, 3) };
    private readonly CheckBox _printers = new() { Text = "Tiskárny", AutoSize = true };
    private readonly CheckBox _clipboard = new() { Text = "Schránka", AutoSize = true, Checked = true };
    private readonly CheckBox _audio = new() { Text = "Zvuk (přehrávání i mikrofon)", AutoSize = true };
    private readonly Label _hint = new()
    {
        Text = "Vytvořte skupinu nebo připojení tlačítky pod seznamem.", AutoSize = true, ForeColor = SystemColors.GrayText,
    };
    private readonly ToolTip _toolTip = new();
    private readonly Button _moveUp;
    private readonly Button _moveDown;
    private readonly Button _connectButton;
    private readonly Button _saveButton;

    // Which editor controls are visible in which mode.
    private readonly List<Control> _groupOnly = new();
    private readonly List<Control> _serverOnly = new();
    private readonly List<Control> _account = new();

    private bool _suppressShow;
    private bool _shown;

    // Groups the user has folded; only the user's own folding changes it, not expanding done to reveal a selection.
    // A group listed here stays folded on start unless the connection to preselect lies in it.
    private readonly HashSet<string> _collapsed = TreeStateStore.LoadCollapsed();

    // "Zapomenout heslo" was clicked; the password is deleted on save, like any other edit.
    private bool _forgetPending;
    private Mode _mode;
    private ServerGroup? _curGroup;
    private ServerEntry? _curServer;

    // Editor content as last shown or saved; anything else is an unsaved change.
    private string _shownState = "";

    private static readonly Font IconFont = new(
        FontFamily.Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets", 11f);

    private Button IconButton(string glyph, string tooltip)
    {
        var button = new Button
        {
            Text = glyph,
            Font = IconFont,
            Size = new Size(34, 30),
            Margin = new Padding(4, 0, 0, 0),
            AccessibleName = tooltip,
        };
        _toolTip.SetToolTip(button, tooltip);
        return button;
    }

    public Profile? SelectedProfile { get; private set; }
    public string? Password { get; private set; }

    public ConnectDialog(Profile? preselect = null)
    {
        _data = ProfileStore.Load();
        Text = "RdpFit – připojení";
        Icon = AppIcon.Get();
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = SystemFonts.MessageBoxFont;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(740, 540);
        BackColor = SystemColors.Window;

        _connectButton = new Button { Text = "Připojit", MinimumSize = new Size(110, 30), AutoSize = true, Margin = new Padding(8, 0, 0, 0) };
        _saveButton = IconButton("\uE74E", "Uložit");
        var newGroup = IconButton("\uE8F4", "Nová skupina");
        var newServer = IconButton("\uE710", "Nové připojení (do vybrané skupiny, jinak bez skupiny)");
        var delete = IconButton("\uE74D", "Smazat");
        _moveUp = IconButton("\uE74A", "Posunout nahoru");
        _moveDown = IconButton("\uE74B", "Posunout dolů");
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; } };

        var headerFont = new Font(Font.FontFamily, Font.Size * 1.1f, FontStyle.Bold);
        Label Header(string text, int top = 0) =>
            new() { Text = text, Font = headerFont, AutoSize = true, Margin = new Padding(0, top, 0, 8) };
        Label FieldLabel(string text) =>
            new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 12, 0) };

        // Left: tree of groups, their connections and standalone connections; edit buttons on the left, save on the right.
        newGroup.Margin = Padding.Empty;
        var leftButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        leftButtons.Controls.AddRange(new Control[] { newGroup, newServer, delete, _moveUp, _moveDown });
        _saveButton.Margin = Padding.Empty;
        var listButtons = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        listButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        listButtons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        listButtons.Controls.Add(leftButtons, 0, 0);
        listButtons.Controls.Add(_saveButton, 1, 0);
        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = new Padding(0, 0, 20, 0) };
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.Controls.Add(Header("Skupiny a připojení"), 0, 0);
        left.Controls.Add(_tree, 0, 1);
        left.Controls.Add(listButtons, 0, 2);

        // Right: group editor or connection editor; both share the account rows.
        var fields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        int row = 0;
        void AddRow(List<Control>? mode, Control? label, Control control, bool fullWidth = false)
        {
            fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            if (label != null)
            {
                fields.Controls.Add(label, 0, row);
                mode?.Add(label);
            }
            fields.Controls.Add(control, fullWidth ? 0 : 1, row);
            if (fullWidth)
                fields.SetColumnSpan(control, 2);
            mode?.Add(control);
            row++;
        }
        AddRow(_groupOnly, null, Header("Skupina"), true);
        AddRow(_groupOnly, FieldLabel("Název"), _groupName);
        AddRow(_serverOnly, null, Header("Připojení"), true);
        AddRow(_serverOnly, FieldLabel("Název"), _serverName);
        AddRow(_serverOnly, FieldLabel("Skupina"), _groupChoice);
        AddRow(_serverOnly, FieldLabel("Server"), _server);
        AddRow(_serverOnly, FieldLabel("Port"), _port);
        AddRow(_account, FieldLabel("Uživatel"), _user);
        AddRow(_account, FieldLabel("Heslo"), _password);
        AddRow(_account, null, _pwdInfo);
        AddRow(_account, null, _forgetPassword);
        AddRow(_serverOnly, null, Header("Místní zdroje", 16), true);
        AddRow(_serverOnly, null, _clipboard);
        AddRow(_serverOnly, null, _printers);
        AddRow(_serverOnly, null, _audio);
        AddRow(null, null, _hint);
        fields.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(16, 14, 16, 12) };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        body.Controls.Add(left, 0, 0);
        body.Controls.Add(fields, 1, 0);

        // Bottom command bar: version on the left, connect on the right.
        var commands = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2, RowCount = 1,
            BackColor = SystemColors.Control, Padding = new Padding(16, 12, 16, 12),
        };
        commands.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        commands.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var version = new Label
        {
            Text = $"verze {typeof(ConnectDialog).Assembly.GetName().Version}",
            AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = SystemColors.GrayText, Margin = Padding.Empty,
        };
        commands.Controls.Add(version, 0, 0);
        commands.Controls.Add(_connectButton, 1, 0);

        Controls.Add(body);
        Controls.Add(commands);
        Load += (_, _) => _tree.ItemHeight = _tree.Font.Height + 10;
        Shown += (_, _) =>
        {
            _shown = true;
            ShowLoadWarning();
        };
        FormClosed += (_, _) => headerFont.Dispose();

        // Another RdpFit window may have changed the list meanwhile.
        Activated += (_, _) =>
        {
            if (!IsDirty && ProfileStore.HasChanged(_data))
                Reload();
        };
        FormClosing += (_, e) =>
        {
            if (DialogResult != DialogResult.OK && !ConfirmLeave())
                e.Cancel = true;
        };

        _tree.BeforeSelect += (_, e) =>
        {
            if (_suppressShow || !IsDirty)
                return;
            // Ask outside of the selection change, which must not be interrupted by saving and rebuilding the tree.
            e.Cancel = true;
            var target = e.Node?.Tag;
            BeginInvoke(new Action(() =>
            {
                if (ConfirmLeave() && FindNode(target) is { } node)
                    _tree.SelectedNode = node;
            }));
        };
        _tree.AfterSelect += (_, e) =>
        {
            UpdateButtons();
            if (!_suppressShow)
                ShowNode(e.Node);
        };
        _tree.AfterExpand += (_, e) => RememberFolding(e, collapsed: false);
        _tree.AfterCollapse += (_, e) => RememberFolding(e, collapsed: true);
        _tree.NodeMouseDoubleClick += (_, e) =>
        {
            // The node may not have become selected (the user chose to stay on unsaved changes).
            if (e.Node.Tag is ServerEntry && e.Node == _tree.SelectedNode)
                DoConnect();
        };
        _user.TextChanged += (_, _) => UpdateAccountState();
        _groupChoice.SelectedIndexChanged += (_, _) => UpdateAccountState();
        newGroup.Click += (_, _) => NewGroup();
        newServer.Click += (_, _) => NewServer();
        delete.Click += (_, _) => DeleteSelected();
        _moveUp.Click += (_, _) => MoveSelected(-1);
        _moveDown.Click += (_, _) => MoveSelected(1);
        _saveButton.Click += (_, _) => SaveCurrent();
        _connectButton.Click += (_, _) => DoConnect();
        _forgetPassword.Click += (_, _) =>
        {
            _forgetPending = true;
            _password.Text = "";
            UpdateAccountState();
        };
        _password.TextChanged += (_, _) => UpdateAccountState();
        _server.Leave += (_, _) => MovePortToPortField();
        _port.Leave += (_, _) => _port.Text = PortText(ParsePort(_port.Text.Trim()) ?? 0) ?? _port.Text;

        // Returning from a session shows the connection used last, even in a folded group; otherwise the first visible item.
        object? initial = preselect == null ? null : _data.AllServers.FirstOrDefault(s => s.Id == preselect.Id);
        if (initial == null && _data.Groups.FirstOrDefault() is { } first)
            initial = _collapsed.Contains(first.Name) ? first : (object?)first.Servers.FirstOrDefault() ?? first;
        initial ??= _data.Servers.FirstOrDefault();
        RefreshTree(initial);
    }

    private static string ServerText(ServerEntry server) =>
        server.IsNew ? PendingServerText : server.Label;

    private static int? ParsePort(string text) =>
        int.TryParse(text, out int value) && value >= 1 && value <= ServerEntry.MaxPort ? value : null;

    // The default port is shown as an empty field; null for text that is not a port, which is left for validation.
    private static string? PortText(int port) =>
        port is < 1 or > ServerEntry.MaxPort ? null : ServerEntry.NormalizePort(port)?.ToString() ?? "";

    // "server:3390" typed into the server field: the port goes to its own field.
    private void MovePortToPortField()
    {
        var (host, port) = ServerEntry.ParseAddress(_server.Text);
        if (port is not { } value)
            return;
        _server.Text = host;
        _port.Text = PortText(value) ?? "";
    }

    private void Warn(string message) =>
        MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);

    private bool Confirm(string message) =>
        MessageBox.Show(this, message, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

    private void ShowLoadWarning()
    {
        if (ProfileStore.TakeWarning() is { } warning)
            Warn(warning);
    }

    /// <summary>Saves the list; on failure tells the user and shows the list as it is on disk.</summary>
    private bool Persist()
    {
        try
        {
            ProfileStore.Save(_data);
        }
        catch (ConcurrentChangeException)
        {
            Warn("Seznam připojení mezitím změnilo jiné okno RdpFit.\nNačtu aktuální verzi – zopakujte prosím poslední změnu.");
            Reload();
            return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Warn($"Seznam připojení se nepodařilo uložit:\n{e.Message}");
            Reload();
            return false;
        }
        JumpListManager.Update(_data);
        return true;
    }

    private void Reload()
    {
        var selected = _tree.SelectedNode?.Tag;
        _data = ProfileStore.Load();
        object? again = selected switch
        {
            ServerGroup g => _data.Groups.FirstOrDefault(x => string.Equals(x.Name, g.Name, StringComparison.OrdinalIgnoreCase)),
            ServerEntry s => _data.AllServers.FirstOrDefault(x => x.Id == s.Id),
            _ => null,
        };
        RefreshTree(again ?? (object?)_data.Groups.FirstOrDefault() ?? _data.Servers.FirstOrDefault());
        ShowLoadWarning();
    }

    // The tree reports expanding done from code too, and before the window exists only once it is created, so
    // folding is remembered only after the dialog is shown and not while the tree is being rebuilt.
    private void RememberFolding(TreeViewEventArgs e, bool collapsed)
    {
        if (!_shown || _suppressShow || e.Node?.Tag is not ServerGroup group)
            return;
        if (collapsed ? _collapsed.Add(group.Name) : _collapsed.Remove(group.Name))
            TreeStateStore.SaveCollapsed(_collapsed);
    }

    // A renamed or deleted group must not leave its folding behind for a later group with the same name.
    private void ForgetFolding(string name, string? renamedTo = null)
    {
        if (!_collapsed.Remove(name))
            return;
        if (renamedTo != null)
            _collapsed.Add(renamedTo);
        TreeStateStore.SaveCollapsed(_collapsed);
    }

    private TreeNode? FindNode(object? tag)
    {
        if (tag == null)
            return null;
        foreach (TreeNode node in _tree.Nodes)
        {
            if (ReferenceEquals(node.Tag, tag))
                return node;
            foreach (TreeNode child in node.Nodes)
            {
                if (ReferenceEquals(child.Tag, tag))
                    return child;
            }
        }
        return null;
    }

    private TreeNode CreateServerNode(ServerEntry server, ServerGroup? group)
    {
        var user = server.EffectiveUser(group);
        return new TreeNode(ServerText(server))
        {
            Tag = server,
            ToolTipText = user.Length == 0 ? server.Address : $"{server.Address} ({user})",
        };
    }

    private void RefreshTree(object? select = null, bool reloadForm = true)
    {
        // Folding as currently shown, by group object (survives a rename) and by name (survives a reload).
        // A group not shown before follows the remembered folding.
        var shownByGroup = _tree.Nodes.Cast<TreeNode>().Where(n => n.Tag is ServerGroup)
            .ToDictionary(n => (ServerGroup)n.Tag, n => n.IsExpanded);
        var shownByName = shownByGroup.GroupBy(p => p.Key.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Value, StringComparer.OrdinalIgnoreCase);
        bool IsExpandedAfterRebuild(ServerGroup group) =>
            shownByGroup.TryGetValue(group, out bool byGroup) ? byGroup
            : shownByName.TryGetValue(group.Name, out bool byName) ? byName
            : !_collapsed.Contains(group.Name);

        _suppressShow = true;
        try
        {
            _tree.BeginUpdate();
            try
            {
                _tree.Nodes.Clear();
                foreach (var group in _data.Groups)
                {
                    var groupNode = new TreeNode(group.Name)
                    {
                        Tag = group,
                        ToolTipText = group.UserName.Length == 0 ? group.Name : $"{group.Name} ({group.UserName})",
                    };
                    _tree.Nodes.Add(groupNode);
                    foreach (var server in group.Servers)
                        groupNode.Nodes.Add(CreateServerNode(server, group));
                    if (IsExpandedAfterRebuild(group))
                        groupNode.Expand();
                }
                foreach (var server in _data.Servers)
                    _tree.Nodes.Add(CreateServerNode(server, null));
            }
            finally
            {
                _tree.EndUpdate();
            }

            if (FindNode(select) is { } target)
            {
                target.Parent?.Expand();
                _tree.SelectedNode = target;
            }
        }
        finally
        {
            _suppressShow = false;
        }

        UpdateButtons();
        if (reloadForm)
            ShowNode(_tree.SelectedNode);
    }

    private void ShowNode(TreeNode? node)
    {
        RemovePendingServers(node?.Tag as ServerEntry);
        switch (node?.Tag)
        {
            case ServerGroup group:
                ShowGroup(group);
                break;
            case ServerEntry server:
                ShowServer(node.Parent?.Tag as ServerGroup, server);
                break;
            default:
                ShowNone();
                break;
        }
    }

    // A connection that was added but never saved (still without address) disappears when the selection moves away.
    private void RemovePendingServers(ServerEntry? keep)
    {
        bool IsPending(TreeNode n) => n.Tag is ServerEntry { IsNew: true } s && !ReferenceEquals(s, keep);

        foreach (var node in _tree.Nodes.Cast<TreeNode>().Where(IsPending).ToList())
        {
            _data.Servers.Remove((ServerEntry)node.Tag);
            node.Remove();
        }
        foreach (TreeNode groupNode in _tree.Nodes)
        {
            if (groupNode.Tag is not ServerGroup group)
                continue;
            foreach (var node in groupNode.Nodes.Cast<TreeNode>().Where(IsPending).ToList())
            {
                group.Servers.Remove((ServerEntry)node.Tag);
                node.Remove();
            }
        }
    }

    private void SetMode(Mode mode)
    {
        _mode = mode;
        foreach (var control in _groupOnly)
            control.Visible = mode == Mode.Group;
        foreach (var control in _serverOnly)
            control.Visible = mode == Mode.Server;
        foreach (var control in _account)
            control.Visible = mode != Mode.None;
        _hint.Visible = mode == Mode.None;
        _connectButton.Enabled = mode == Mode.Server;
        _saveButton.Enabled = mode != Mode.None;
        AcceptButton = mode == Mode.Group ? _saveButton : _connectButton;
    }

    private string EditorState() => _mode switch
    {
        Mode.Group => string.Join("\n", _groupName.Text, _user.Text, _password.Text, _forgetPending),
        Mode.Server => string.Join("\n", _serverName.Text, _groupChoice.SelectedIndex, _server.Text, _port.Text,
            _user.Text, _password.Text, _forgetPending, _printers.Checked, _clipboard.Checked, _audio.Checked),
        _ => "",
    };

    private bool IsDirty => _mode != Mode.None && EditorState() != _shownState;

    /// <summary>Lets the user save or drop unsaved changes; false when the user wants to stay.</summary>
    private bool ConfirmLeave()
    {
        if (!IsDirty)
            return true;
        switch (MessageBox.Show(this, "Uložit změny?", Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question))
        {
            case DialogResult.Yes:
                return SaveCurrent();
            case DialogResult.No:
                _shownState = EditorState();
                return true;
            default:
                return false;
        }
    }

    private void ShowGroup(ServerGroup group)
    {
        _curGroup = group;
        _curServer = null;
        SetMode(Mode.Group);
        _forgetPending = false;
        _groupName.Text = group.Name;
        _user.Text = group.UserName;
        _password.Text = "";
        UpdateAccountState();
        _shownState = EditorState();
    }

    private void ShowServer(ServerGroup? group, ServerEntry server)
    {
        _curGroup = group;
        _curServer = server;
        SetMode(Mode.Server);
        _forgetPending = false;

        _groupChoice.Items.Clear();
        _groupChoice.Items.Add(new GroupChoice(null, NoGroupText));
        foreach (var g in _data.Groups)
            _groupChoice.Items.Add(new GroupChoice(g, g.Name));
        _groupChoice.SelectedIndex = group == null ? 0 : _data.Groups.IndexOf(group) + 1;

        _serverName.Text = server.Name ?? "";
        _server.Text = server.Server;
        _port.Text = server.Port is { } port ? PortText(port) ?? port.ToString() : "";
        _user.Text = server.UserName ?? "";
        _password.Text = "";
        _printers.Checked = server.RedirectPrinters;
        _clipboard.Checked = server.RedirectClipboard;
        _audio.Checked = server.RedirectAudio;
        UpdateAccountState();
        _shownState = EditorState();
    }

    private void ShowNone()
    {
        _curGroup = null;
        _curServer = null;
        SetMode(Mode.None);
        _shownState = "";
    }

    private ServerGroup? ChosenGroup() => (_groupChoice.SelectedItem as GroupChoice)?.Group;

    private string StoredPasswordText(bool stored, string savedUser, string typedUser)
    {
        if (_password.Text.Length > 0)
            return "Po uložení se uloží nové heslo";
        if (!stored)
            return "Heslo není uložené – Windows se zeptá při připojení";
        if (_forgetPending)
            return "Uložené heslo se po uložení smaže";
        return string.Equals(savedUser, typedUser, StringComparison.OrdinalIgnoreCase)
            ? "Heslo je uložené (prázdné pole = ponechat)"
            : $"Uložené heslo patří účtu {savedUser} – po uložení se smaže, pokud nezadáte nové";
    }

    // A connection without its own user uses the group's account and password; it cannot have a password of its own.
    private void UpdateAccountState()
    {
        var typedUser = _user.Text.Trim();
        if (_mode == Mode.Group && _curGroup is { } editedGroup)
        {
            bool stored = CredentialStore.ReadGroup(editedGroup.Name) != null;
            _user.PlaceholderText = UserPlaceholder;
            _password.Enabled = true;
            _pwdInfo.Text = StoredPasswordText(stored, editedGroup.UserName, typedUser);
            _forgetPassword.Enabled = stored && !_forgetPending;
            return;
        }
        if (_mode != Mode.Server || _curServer is not { } server)
            return;

        var group = ChosenGroup();
        _user.PlaceholderText = group == null || group.UserName.Length == 0
            ? UserPlaceholder
            : $"{group.UserName} (účet skupiny)";
        if (typedUser.Length == 0 && group != null)
        {
            _password.Enabled = false;
            _password.Text = "";
            _forgetPassword.Enabled = false;
            _pwdInfo.Text = group.UserName.Length == 0
                ? $"Skupina {group.Name} nemá účet – Windows se zeptá při připojení"
                : CredentialStore.ReadGroup(group.Name) != null
                    ? $"Použije se účet a heslo skupiny {group.Name}"
                    : $"Použije se účet skupiny {group.Name}, její heslo není uložené";
            return;
        }

        bool own = server.HasOwnAccount && CredentialStore.ReadConnection(server.Id) != null;
        _password.Enabled = true;
        _pwdInfo.Text = StoredPasswordText(own, server.UserName ?? "", typedUser);
        _forgetPassword.Enabled = own && !_forgetPending;
    }

    private bool TryGetPosition(TreeNode node, out int index, out int count)
    {
        switch (node.Tag)
        {
            case ServerGroup group:
                (index, count) = (_data.Groups.IndexOf(group), _data.Groups.Count);
                return true;
            case ServerEntry server when node.Parent?.Tag is ServerGroup parent:
                (index, count) = (parent.Servers.IndexOf(server), parent.Servers.Count);
                return true;
            case ServerEntry server:
                (index, count) = (_data.Servers.IndexOf(server), _data.Servers.Count);
                return true;
        }
        (index, count) = (0, 0);
        return false;
    }

    private void UpdateButtons()
    {
        var node = _tree.SelectedNode;
        if (node == null || !TryGetPosition(node, out int index, out int count))
        {
            _moveUp.Enabled = false;
            _moveDown.Enabled = false;
            return;
        }
        _moveUp.Enabled = index > 0;
        _moveDown.Enabled = index < count - 1;
    }

    private string UniqueGroupName(string baseName)
    {
        var name = baseName;
        for (int i = 2; _data.Groups.Any(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase)); i++)
            name = $"{baseName} {i}";
        return name;
    }

    private void NewGroup()
    {
        if (!ConfirmLeave())
            return;
        var group = new ServerGroup { Name = UniqueGroupName("Nová skupina") };
        _data.Groups.Add(group);
        if (!Persist())
            return;
        RefreshTree(group);
        _groupName.Focus();
        _groupName.SelectAll();
    }

    private void NewServer()
    {
        if (!ConfirmLeave())
            return;
        var node = _tree.SelectedNode;
        var group = node?.Tag as ServerGroup ?? node?.Parent?.Tag as ServerGroup;
        var server = new ServerEntry { Id = ServerEntry.NewId(), IsNew = true };
        (group?.Servers ?? _data.Servers).Add(server);
        RefreshTree(server);
        _server.Focus();
    }

    private bool SaveCurrent()
    {
        if (_curServer != null)
            return TrySaveServer();
        return _curGroup != null && TrySaveGroup();
    }

    private bool TrySaveServer()
    {
        if (_curServer is not { } server)
            return false;

        var oldGroup = _curGroup;
        var newGroup = ChosenGroup();
        var (host, parsedPort) = ServerEntry.ParseAddress(_server.Text.ToLowerInvariant());
        int? port = parsedPort;
        var portText = _port.Text.Trim();
        if (portText.Length > 0)
        {
            if (ParsePort(portText) is not { } value)
            {
                Warn($"Port musí být číslo od 1 do {ServerEntry.MaxPort}.");
                return false;
            }
            port = value;
        }
        port = ServerEntry.NormalizePort(port);
        if (host.Length == 0)
        {
            Warn("Zadejte server.");
            return false;
        }

        var name = _serverName.Text.Trim();
        var user = _user.Text.Trim();
        var password = _password.Enabled ? _password.Text : "";
        var candidate = new ServerEntry { Server = host, Port = port };
        if ((newGroup?.Servers ?? _data.Servers).Any(s =>
                !ReferenceEquals(s, server) && string.Equals(s.Address, candidate.Address, StringComparison.OrdinalIgnoreCase)))
        {
            Warn(newGroup == null
                ? $"Připojení {candidate.Address} už existuje mezi připojeními bez skupiny."
                : $"Připojení {candidate.Address} už ve skupině {newGroup.Name} existuje.");
            return false;
        }
        if (password.Length > 0 && user.Length == 0)
        {
            Warn("K heslu zadejte také uživatele.");
            return false;
        }

        var oldUser = server.UserName ?? "";
        server.Name = name.Length == 0 ? null : name;
        server.Server = host;
        server.Port = port;
        server.UserName = user.Length == 0 ? null : user;
        server.RedirectPrinters = _printers.Checked;
        server.RedirectClipboard = _clipboard.Checked;
        server.RedirectAudio = _audio.Checked;
        if (!ReferenceEquals(oldGroup, newGroup))
        {
            (oldGroup?.Servers ?? _data.Servers).Remove(server);
            (newGroup?.Servers ?? _data.Servers).Add(server);
        }
        server.IsNew = false;
        if (!Persist())
            return false;

        // The own password is stored under the connection id, so only a change of account affects it.
        if (user.Length == 0)
            CredentialStore.DeleteConnection(server.Id);
        else if (password.Length > 0)
            CredentialStore.WriteConnection(server.Id, user, password);
        else if (_forgetPending || !string.Equals(oldUser, user, StringComparison.OrdinalIgnoreCase))
            CredentialStore.DeleteConnection(server.Id);

        RefreshTree(server);
        return true;
    }

    private bool TrySaveGroup()
    {
        if (_curGroup is not { } group)
            return false;

        var name = _groupName.Text.Trim();
        var user = _user.Text.Trim();
        var password = _password.Text;
        if (name.Length == 0)
        {
            Warn("Zadejte název skupiny.");
            return false;
        }
        if (_data.Groups.Any(g => !ReferenceEquals(g, group) && string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            Warn("Skupina s tímto názvem už existuje.");
            return false;
        }
        if (password.Length > 0 && user.Length == 0)
        {
            Warn("K heslu zadejte také uživatele.");
            return false;
        }

        var oldName = group.Name;
        var oldUser = group.UserName;
        group.Name = name;
        group.UserName = user;
        if (!Persist())
            return false;

        // The group password is stored under the group name and belongs to the group's account.
        bool renamed = !string.Equals(oldName, name, StringComparison.OrdinalIgnoreCase);
        bool userChanged = !string.Equals(oldUser, user, StringComparison.OrdinalIgnoreCase);
        var keep = password.Length > 0 ? password : userChanged || _forgetPending ? null : CredentialStore.ReadGroup(oldName);
        if (renamed)
        {
            CredentialStore.DeleteGroup(oldName);
            ForgetFolding(oldName, renamedTo: name);
        }
        if (keep != null)
            CredentialStore.WriteGroup(name, user, keep);
        else
            CredentialStore.DeleteGroup(name);

        RefreshTree(group);
        return true;
    }

    private void DeleteSelected()
    {
        var node = _tree.SelectedNode;
        if (node?.Tag is ServerEntry server)
        {
            var group = node.Parent?.Tag as ServerGroup;
            if (!Confirm($"Smazat připojení {ServerText(server)} včetně uloženého hesla?"))
                return;
            var siblings = group?.Servers ?? _data.Servers;
            int index = siblings.IndexOf(server);
            siblings.Remove(server);
            if (!Persist())
                return;
            CredentialStore.DeleteConnection(server.Id);
            RefreshTree(siblings.Count > 0 ? siblings[Math.Min(index, siblings.Count - 1)]
                : group ?? _data.Servers.FirstOrDefault() ?? (object?)_data.Groups.LastOrDefault());
        }
        else if (node?.Tag is ServerGroup group)
        {
            if (!Confirm($"Smazat skupinu {group.Name} včetně {group.Servers.Count} připojení a uložených hesel?"))
                return;
            int index = _data.Groups.IndexOf(group);
            _data.Groups.Remove(group);
            if (!Persist())
                return;
            foreach (var child in group.Servers)
                CredentialStore.DeleteConnection(child.Id);
            CredentialStore.DeleteGroup(group.Name);
            ForgetFolding(group.Name);
            RefreshTree(_data.Groups.Count > 0 ? _data.Groups[Math.Min(index, _data.Groups.Count - 1)]
                : _data.Servers.FirstOrDefault());
        }
    }

    private void MoveSelected(int delta)
    {
        var node = _tree.SelectedNode;
        bool moved = node?.Tag switch
        {
            ServerGroup group => Swap(_data.Groups, group, delta),
            ServerEntry server when node.Parent?.Tag is ServerGroup parent => Swap(parent.Servers, server, delta),
            ServerEntry server => Swap(_data.Servers, server, delta),
            _ => false,
        };
        if (!moved || !Persist())
            return;

        // Unsaved edits stay in the form while the tree is rebuilt.
        RefreshTree(node!.Tag, reloadForm: false);
        _tree.Focus();
    }

    private static bool Swap<T>(List<T> list, T item, int delta)
    {
        int from = list.IndexOf(item);
        int to = from + delta;
        if (from < 0 || to < 0 || to >= list.Count)
            return false;
        (list[from], list[to]) = (list[to], list[from]);
        return true;
    }

    private void DoConnect()
    {
        if (_curServer is not { } server)
        {
            Warn("Vyberte připojení, ke kterému se chcete připojit.");
            return;
        }
        if (!TrySaveServer())
            return;

        // Saving may have moved the connection to another group.
        var group = _data.GroupOf(server);
        var password = server.FindPassword(group);
        SelectedProfile = server.ToProfile(group);
        Password = string.IsNullOrEmpty(password) ? null : password;
        DialogResult = DialogResult.OK;
    }
}
