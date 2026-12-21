using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace QuickTranslate.App.Services;

/// <summary>
/// Reduz o conjunto de trabalho do processo quando o app está em repouso (na bandeja): coleta o lixo e devolve ao
/// Windows as páginas que não estão em uso. As páginas voltam sob demanda; é só um ajuste de memória em repouso.
/// </summary>
public static class MemoryTrimmer
{
    private static readonly DispatcherTimer Timer = CreateTimer();

    private static DispatcherTimer CreateTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            Trim();
        };
        return timer;
    }

    /// <summary>Agenda uma limpeza; chamadas repetidas reiniciam a contagem.</summary>
    public static void Schedule()
    {
        Timer.Stop();
        Timer.Start();
    }

    private static void Trim()
    {
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        try
        {
            EmptyWorkingSet(System.Diagnostics.Process.GetCurrentProcess().Handle);
        }
        catch (Exception)
        {
            // Melhor esforço: falhar aqui não afeta o funcionamento.
        }
    }

    [DllImport("psapi.dll")]
    private static extern bool EmptyWorkingSet(IntPtr process);
}
