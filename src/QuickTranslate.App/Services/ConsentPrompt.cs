using System.Windows;
using QuickTranslate.App.Interop;
using QuickTranslate.App.Views;
using QuickTranslate.Core.Workflow;

namespace QuickTranslate.App.Services;

public sealed class ConsentPrompt : IConsentPrompt
{
    public Task<bool> AskAsync(string engineDisplayName, string privacyNote) =>
        Application.Current.Dispatcher.InvokeAsync(() =>
        {
            // Guarda a janela de digitação para devolver o foco depois do diálogo.
            var previous = NativeMethods.GetForegroundWindow();
            var dialog = new ConsentWindow(engineDisplayName, privacyNote);
            var allowed = dialog.ShowDialog() == true;
            if (previous != IntPtr.Zero) NativeMethods.SetForegroundWindow(previous);
            return allowed;
        }).Task;
}
