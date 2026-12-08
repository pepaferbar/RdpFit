namespace RdpFit;

internal sealed class ConnectDialog : Form
{
    private readonly List<Profile> _profiles;
    private readonly ListBox _list = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly TextBox _name = new() { Dock = DockStyle.Fill, PlaceholderText = "Název" };
    private readonly TextBox _server = new() { Dock = DockStyle.Fill, PlaceholderText = "Server (server[:port])" };
    private readonly TextBox _user = new() { Dock = DockStyle.Fill, PlaceholderText = @"Uživatel (DOMÉNA\uživatel)" };
    private readonly TextBox _password = new() { Dock = DockStyle.Fill, PlaceholderText = "Heslo", UseSystemPasswordChar = true };
    private readonly CheckBox _savePassword = new() { Text = "Uložit heslo", AutoSize = true, Checked = true };
    private readonly Label _pwdInfo = new() { AutoSize = true, ForeColor = SystemColors.GrayText };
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
        ClientSize = new Size(480, 280);

        var connect = new Button { Text = "Připojit", AutoSize = true, Anchor = AnchorStyles.Right, MinimumSize = new Size(100, 30), Margin = Padding.Empty };
        var newBtn = IconButton("\uE710", "Nový profil");
        var save = IconButton("\uE74E", "Uložit profil");
        var delete = IconButton("\uE74D", "Smazat profil");
        AcceptButton = connect;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; } };

        var fields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(8) };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fields.Controls.Add(_name);
        fields.Controls.Add(_server);
        fields.Controls.Add(_user);
        fields.Controls.Add(_password);
        fields.Controls.Add(_pwdInfo);
        fields.Controls.Add(_savePassword);

        newBtn.Margin = Padding.Empty;
        var iconButtons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Left, Margin = Padding.Empty, WrapContents = false };
        iconButtons.Controls.AddRange(new Control[] { newBtn, delete, save });
        var buttons = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2, Padding = new Padding(8, 4, 8, 8) };
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        buttons.Controls.Add(iconButtons, 0, 0);
        buttons.Controls.Add(connect, 1, 0);

        var split = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };
        split.Panel1.Controls.Add(_list);
        split.Panel1.Padding = new Padding(8, 8, 0, 8);
        split.Panel2.Controls.Add(fields);
        Controls.Add(split);
        Controls.Add(buttons);
        Load += (_, _) => split.SplitterDistance = ClientSize.Width / 2;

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
        UpdatePasswordInfo();
    }

    private bool HasStoredPassword() =>
        _server.Text.Trim().Length > 0 && CredentialStore.Read(_server.Text.Trim(), _user.Text.Trim()) != null;

    private void UpdatePasswordInfo() =>
        _pwdInfo.Text = HasStoredPassword() ? "Heslo je uložené (prázdné = použít uložené)" : "Nepovinné – jinak se Windows zeptá při připojení";

    private bool TryReadProfile(out Profile profile)
    {
        profile = new Profile { Name = _name.Text.Trim(), Server = _server.Text.Trim(), UserName = _user.Text.Trim() };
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
            existing.Name = p.Name;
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
