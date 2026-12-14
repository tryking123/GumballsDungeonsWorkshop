using Workshop.Infrastructure;

namespace Workshop.Desktop;

public partial class App : System.Windows.Application
{
    public App() => WorkshopLogs.StartRecording();
}
