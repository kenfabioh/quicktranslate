using System.Windows;
using System.Windows.Controls;
using QuickTranslate.App.ViewModels;

namespace QuickTranslate.App.Views.Pages;

public partial class EnginesPage : UserControl
{
    public EnginesPage()
    {
        InitializeComponent();
    }

    private (EngineItemViewModel Item, PasswordBox Box)? Resolve(object sender)
    {
        if (sender is FrameworkElement { DataContext: EngineItemViewModel item, Parent: Panel panel } &&
            panel.Children.OfType<PasswordBox>().FirstOrDefault() is { } box &&
            DataContext is EnginesViewModel)
            return (item, box);
        return null;
    }

    private void OnSaveKey(object sender, RoutedEventArgs e)
    {
        if (Resolve(sender) is not var (item, box) || DataContext is not EnginesViewModel vm) return;
        vm.SaveKey(item, box.Password);
        box.Clear();   // A chave não fica na interface depois de salva.
    }

    private void OnRemoveKey(object sender, RoutedEventArgs e)
    {
        if (Resolve(sender) is not var (item, box) || DataContext is not EnginesViewModel vm) return;
        vm.RemoveKey(item);
        box.Clear();
    }
}
