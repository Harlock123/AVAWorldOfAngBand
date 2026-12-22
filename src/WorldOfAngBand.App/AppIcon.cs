using Avalonia.Controls;
using Avalonia.Platform;

namespace WorldOfAngBand.App;

/// <summary>
/// The game's icon (Assets/AppIcon.ico, drawn in AppIcon.svg and rendered by Assets/make-icons.sh) for every window's
/// title bar and taskbar entry. Every window sets <c>Icon = AppIcon.Window</c> in its constructor.
/// </summary>
internal static class AppIcon
{
    private static readonly Lazy<WindowIcon> Icon =
        new(() => new WindowIcon(AssetLoader.Open(new Uri("avares://AVAWorldOfAngBand/Assets/AppIcon.ico"))));

    public static WindowIcon Window => Icon.Value;
}
