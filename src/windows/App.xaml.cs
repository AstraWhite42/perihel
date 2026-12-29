using System;
using System.Threading;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Perihel;

public partial class App : Application
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (Array.Exists(args, arg => arg is "--probe" or "--news-probe"))
            return Diagnostics.Run(args).GetAwaiter().GetResult();

        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(_ => {
            SynchronizationContext.SetSynchronizationContext(
                new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            new App();
        });
        return 0;
    }

    private Mutex? instance;
    private Panel? panel;
    public App() { InitializeComponent(); }
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        instance = new Mutex(true, @"Local\Perihel.Windows.Tray", out var first);
        if (!first) { Exit(); return; }
        panel = new Panel();
        panel.Begin();
    }
}
