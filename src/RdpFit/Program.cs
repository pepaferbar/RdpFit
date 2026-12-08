namespace RdpFit;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();

        Profile? last = null;
        while (true)
        {
            string? password;
            using (var dialog = new ConnectDialog(last))
            {
                if (dialog.ShowDialog() != DialogResult.OK || dialog.SelectedProfile == null)
                    return;
                last = dialog.SelectedProfile;
                password = dialog.Password;
            }

            using var form = new MainForm(last, password);
            Application.Run(form);
            if (!form.ReturnToDialog)
                return;
        }
    }
}
