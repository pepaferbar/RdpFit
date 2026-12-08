namespace RdpFit;

internal static class AppIcon
{
    private static Icon? _icon;

    public static Icon Get()
    {
        if (_icon == null)
        {
            using var stream = typeof(AppIcon).Assembly.GetManifestResourceStream("RdpFit.ico")!;
            _icon = new Icon(stream);
        }
        return _icon;
    }
}
