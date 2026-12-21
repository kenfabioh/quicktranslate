using System.Windows;
using System.Windows.Threading;

namespace QuickTranslate.Tests.Integration;

/// <summary>
/// Sobe um <see cref="Application"/> WPF real em uma thread STA (uma vez por processo de teste) para exercitar os
/// serviços da camada Windows com dispatcher e laço de mensagens de verdade.
/// </summary>
internal static class WpfHost
{
    private static readonly object Gate = new();
    private static Dispatcher? _dispatcher;

    public static Dispatcher Dispatcher
    {
        get
        {
            lock (Gate)
            {
                if (_dispatcher != null) return _dispatcher;

                var ready = new ManualResetEventSlim();
                var thread = new Thread(() =>
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    _dispatcher = app.Dispatcher;
                    ready.Set();
                    app.Run();
                })
                { IsBackground = true, Name = "WpfHost" };
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                if (!ready.Wait(TimeSpan.FromSeconds(15))) throw new TimeoutException("O host WPF não iniciou.");
                return _dispatcher!;
            }
        }
    }

    public static Task Run(Func<Task> action) => Dispatcher.InvokeAsync(action).Task.Unwrap();

    public static Task RunSync(Action action) => Dispatcher.InvokeAsync(action).Task;
}
