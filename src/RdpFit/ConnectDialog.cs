namespace RdpFit;

internal sealed class ConnectDialog : Form
{
    private readonly List<Profile> _profiles;
    private readonly ListBox _list = new()
    {
        Dock = DockStyle.Fill, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed, BorderStyle = BorderStyle.FixedSingle,
        Margin = new Padding(0, 0, 0, 6),
    };
    private readonly TextBox _name = new() { Dock = DockStyle.Fill, PlaceholderText = "nepovinné" };
    private readonly TextBox _server = new() { Dock = DockStyle.Fill, PlaceholderText = "server[:port]" };
    private readonly TextBox _user = new() { Dock = DockStyle.Fill, PlaceholderText = @"DOMÉNA\uživatel" };
    private readonly TextBox _password = new() { Dock = DockStyle.Fill, UseSystemPasswordChar = true };
    private readonly CheckBox _savePassword = new() { Text = "Uložit heslo", AutoSize = true, Checked = true };
    private readonly Label _pwdInfo = new() { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 0, 3, 3) };
    private readonly CheckBox _printers = new() { Text = "Tiskárny", AutoSize = true };
    private readonly CheckBox _clipboard = new() { Text = "Schránka", AutoSize = true, Checked = true };
    private readonly CheckBox _audio = new() { Text = "Zvuk (přehrávání i mikrofon)", AutoSize = true };
    private readonly ToolTip _toolTip = new();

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
        Text = "RdpFit – připojení";
        Icon = AppIcon.Get();
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = SystemFonts.MessageBoxFont;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(640, 470);
        BackColor = SystemColors.Window;

        var connect = new Button { Text = "Připojit", MinimumSize = new Size(110, 30), AutoSize = true, Margin = new Padding(8, 0, 0, 0) };
        var save = new Button { Text = "Uložit profil", MinimumSize = new Size(110, 30), AutoSize = true, Margin = Padding.Empty };
        var newBtn = IconButton("\uE710", "Nový profil");
        var delete = IconButton("\uE74D", "Smazat profil");
        AcceptButton = connect;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; } };

        var headerFont = new Font(Font.FontFamily, Font.Size * 1.1f, FontStyle.Bold);
        Label Header(string text, int top = 0) =>
            new() { Text = text, Font = headerFont, AutoSize = true, Margin = new Padding(0, top, 0, 8) };
        Label FieldLabel(string text) =>
            new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 12, 0) };

        // Left: profile list with new/delete buttons.
        newBtn.Margin = Padding.Empty;
        var listButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        listButtons.Controls.AddRange(new Control[] { newBtn, delete });
        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = new Padding(0, 0, 20, 0) };
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.Controls.Add(Header("Profily"), 0, 0);
        left.Controls.Add(_list, 0, 1);
        left.Controls.Add(listButtons, 0, 2);

        // Right: labelled fields and local resources.
        var fields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        int row = 0;
        void AddRow(Control? label, Control control, bool fullWidth = false)
        {
            fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            if (label != null)
                fields.Controls.Add(label, 0, row);
            fields.Controls.Add(control, fullWidth ? 0 : 1, row);
            if (fullWidth)
                fields.SetColumnSpan(control, 2);
            row++;
        }
        AddRow(null, Header("Připojení"), true);
        AddRow(FieldLabel("Název"), _name);
        AddRow(FieldLabel("Server"), _server);
        AddRow(FieldLabel("Uživatel"), _user);
        AddRow(FieldLabel("Heslo"), _password);
        AddRow(null, _pwdInfo);
        AddRow(null, _savePassword);
        AddRow(null, Header("Místní zdroje", 16), true);
        AddRow(null, _clipboard);
        AddRow(null, _printers);
        AddRow(null, _audio);
        fields.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(16, 14, 16, 12) };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        body.Controls.Add(left, 0, 0);
        body.Controls.Add(fields, 1, 0);

        // Bottom command bar.
        var commands = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false,
            BackColor = SystemColors.Control, Padding = new Padding(16, 12, 16, 12),
        };
        commands.Controls.AddRange(new Control[] { connect, save });

        Controls.Add(body);
        Controls.Add(commands);
        Load += (_, _) => _list.ItemHeight = _list.Font.Height * 2 + 12;
        _list.DrawItem += DrawProfileItem;
        FormClosed += (_, _) => headerFont.Dispose();

        _profiles = ProfileStore.Load();
        RefreshList();

        _list.SelectedIndexChanged += (_, _) => ShowProfile(_list.SelectedItem as Profile);
        _list.DoubleClick += (_, _) => { if (_list.SelectedItem != null) DoConnect(); };
        _server.TextChanged += (_, _) => UpdatePasswordInfo();
        _user.TextChanged += (_, _) => UpdatePasswordInfo();
        newBtn.Click += (_, _) => { _list.ClearSelected(); ShowProfile(null); _server.Focus(); };
        save.Click += (_, _) => { if (TryReadProfile(out var p)) { Upsert(p); SavePassword(p); } };
        delete.Click += (_, _) => DeleteSelected();
        connect.Click += (_, _) => DoConnect();

        var initial = preselect == null ? _profiles.FirstOrDefault()
            : _profiles.FirstOrDefault(p => Same(p, preselect));
        if (initial != null)
            _list.SelectedItem = initial;
        else
            ShowProfile(null);
    }

    private void DrawProfileItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || _list.Items[e.Index] is not Profile p)
            return;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        using (var back = new SolidBrush(selected ? SystemColors.Highlight : _list.BackColor))
            e.Graphics.FillRectangle(back, e.Bounds);

        var primaryColor = selected ? SystemColors.HighlightText : _list.ForeColor;
        var secondaryColor = selected ? SystemColors.HighlightText : SystemColors.GrayText;
        int pad = e.Bounds.Height / 8;
        var textBounds = Rectangle.FromLTRB(e.Bounds.Left + 8, e.Bounds.Top + pad, e.Bounds.Right - 4, e.Bounds.Bottom - pad);
        var top = new Rectangle(textBounds.Left, textBounds.Top, textBounds.Width, textBounds.Height / 2);
        var bottom = new Rectangle(textBounds.Left, top.Bottom, textBounds.Width, textBounds.Height - top.Height);
        const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        TextRenderer.DrawText(e.Graphics, p.ToString(), e.Font, top, primaryColor, flags);
        TextRenderer.DrawText(e.Graphics, $"{p.UserName}@{p.Server}", e.Font, bottom, secondaryColor, flags);
        e.DrawFocusRectangle();
    }

    private static bool Same(Profile a, Profile b) =>
        string.Equals(a.Server, b.Server, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(a.UserName, b.UserName, StringComparison.OrdinalIgnoreCase);

    private void RefreshList()
    {
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var p in _profiles.OrderBy(p => p.ToString(), StringComparer.CurrentCultureIgnoreCase))
            _list.Items.Add(p);
        _list.EndUpdate();
    }

    private void ShowProfile(Profile? p)
    {
        _name.Text = p?.Name ?? "";
        _server.Text = p?.Server ?? "";
        _user.Text = p?.UserName ?? "";
        _password.Text = "";
        _printers.Checked = p?.RedirectPrinters ?? false;
        _clipboard.Checked = p?.RedirectClipboard ?? true;
        _audio.Checked = p?.RedirectAudio ?? false;
        UpdatePasswordInfo();
    }

    private bool HasStoredPassword() =>
        _server.Text.Trim().Length > 0 && CredentialStore.Read(_server.Text.Trim(), _user.Text.Trim()) != null;

    private void UpdatePasswordInfo() =>
        _pwdInfo.Text = HasStoredPassword() ? "Heslo je uložené (prázdné = použít uložené)" : "Nepovinné – jinak se Windows zeptá při připojení";

    private bool TryReadProfile(out Profile profile)
    {
        profile = new Profile
        {
            Name = _name.Text.Trim(),
            Server = _server.Text.Trim(),
            UserName = _user.Text.Trim(),
            RedirectPrinters = _printers.Checked,
            RedirectClipboard = _clipboard.Checked,
            RedirectAudio = _audio.Checked,
        };
        if (profile.Server.Length == 0 || profile.UserName.Length == 0)
        {
            MessageBox.Show(this, "Vyplňte server a uživatele.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        return true;
    }

    private void Upsert(Profile p)
    {
        var existing = _profiles.FirstOrDefault(x => Same(x, p));
        if (existing != null)
        {
            existing.Name = p.Name;
            existing.RedirectPrinters = p.RedirectPrinters;
            existing.RedirectClipboard = p.RedirectClipboard;
            existing.RedirectAudio = p.RedirectAudio;
        }
        else
            _profiles.Add(existing = p);
        ProfileStore.Save(_profiles);
        RefreshList();
        _list.SelectedItem = existing;
    }

    private void SavePassword(Profile p)
    {
        if (_password.Text.Length == 0)
            return;
        if (_savePassword.Checked)
            CredentialStore.Write(p.Server, p.UserName, _password.Text);
        else
            CredentialStore.Delete(p.Server, p.UserName);
    }

    private void DeleteSelected()
    {
        if (_list.SelectedItem is not Profile p)
            return;
        if (MessageBox.Show(this, $"Smazat profil {p} včetně uloženého hesla?", Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        _profiles.Remove(p);
        CredentialStore.Delete(p.Server, p.UserName);
        ProfileStore.Save(_profiles);
        RefreshList();
        ShowProfile(null);
    }

    private void DoConnect()
    {
        if (!TryReadProfile(out var p))
            return;
        var typed = _password.Text;
        var password = typed.Length > 0 ? typed : CredentialStore.Read(p.Server, p.UserName);
        Upsert(p);
        SavePassword(p);
        SelectedProfile = p;
        Password = string.IsNullOrEmpty(password) ? null : password;
        DialogResult = DialogResult.OK;
    }
}
