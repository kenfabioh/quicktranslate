using System.Windows;

namespace QuickTranslate.App.Views;

public partial class ConsentWindow : Window
{
    public ConsentWindow(string engineName, string privacyNote)
    {
        InitializeComponent();
        EngineText.Text = $"Para traduzir, o texto será enviado ao motor \"{engineName}\".";
        NoteText.Text = privacyNote;
    }

    private void OnAllow(object sender, RoutedEventArgs e) => DialogResult = true;
    private void OnDeny(object sender, RoutedEventArgs e) => DialogResult = false;
}
