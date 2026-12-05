using Velopack;

namespace Chaathan.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // Must run before any UI: during install and uninstall, Velopack starts the exe,
        // runs the matching hook and exits here.
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ => StartupRegistration.Set(false)) // no dead Run key left behind
            .Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
