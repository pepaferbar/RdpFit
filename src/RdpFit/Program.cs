namespace RdpFit;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        JumpListManager.Update(ProfileStore.Load());

        // Started from a Jump List entry: connect straight away, the dialog only follows when the session ends.
        var (profile, password) = FromArguments(args);
        Profile? last = profile;
        while (true)
        {
            if (profile == null)
            {
                using var dialog = new ConnectDialog(last);
                if (dialog.ShowDialog() != DialogResult.OK || dialog.SelectedProfile == null)
                    return;
                profile = dialog.SelectedProfile;
                password = dialog.Password;
            }

            last = profile;
            using var form = new MainForm(profile, password);
            Application.Run(form);
            if (!form.ReturnToDialog)
                return;
            profile = null;
            password = null;
        }
    }

    // --connect <connection id>
    private static (Profile? Profile, string? Password) FromArguments(string[] args)
    {
        int i = Array.IndexOf(args, JumpListManager.ConnectSwitch);
        if (i < 0 || i + 1 >= args.Length)
            return (null, null);

        var profile = ProfileStore.Load().Resolve(args[i + 1], out var password);
        return (profile, string.IsNullOrEmpty(password) ? null : password);
    }
}
