using System.Windows;
using QuickTranslate.App.Views;
using QuickTranslate.Core.Workflow;

namespace QuickTranslate.App.Services;

/// <summary>Mostra a tradução de mensagens recebidas na janela flutuante (criada sob demanda, na thread da interface).</summary>
public sealed class TranslationPresenter : ITranslationPresenter
{
    private TranslationWindow? _window;

    public void Show(IncomingTranslation translation) =>
        Application.Current.Dispatcher.InvokeAsync(() =>
        {
            _window ??= new TranslationWindow();
            _window.ShowTranslation(translation);
        });
}
