using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using QuickTranslate.Core.Hotkeys;

namespace QuickTranslate.App.Controls;

/// <summary>Caixa que captura uma combinação de teclas pressionada pelo usuário e a expõe como texto (ex.: "Ctrl+Alt+T").</summary>
public sealed class HotkeyBox : TextBox
{
    public static readonly DependencyProperty GestureProperty = DependencyProperty.Register(
        nameof(Gesture), typeof(string), typeof(HotkeyBox),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnGestureChanged));

    public HotkeyBox()
    {
        SetResourceReference(StyleProperty, typeof(TextBox)); // herda o estilo Fluent do TextBox
        IsReadOnly = true;
        IsReadOnlyCaretVisible = false;
        IsUndoEnabled = false;
        Cursor = Cursors.Hand;
        MinWidth = 200;
        HorizontalContentAlignment = HorizontalAlignment.Center;
        ContextMenu = null;
        Text = string.Empty;
    }

    public string Gesture
    {
        get => (string)GetValue(GestureProperty);
        set => SetValue(GestureProperty, value);
    }

    private static void OnGestureChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((HotkeyBox)d).Text = (string)e.NewValue;

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        Text = "Pressione o atalho…";
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        Text = Gesture;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift
            or Key.RightShift or Key.LWin or Key.RWin or Key.DeadCharProcessed or Key.ImeProcessed)
            return;

        var vk = KeyInterop.VirtualKeyFromKey(key);
        if (!HotkeyGesture.IsKnownKey(vk)) return;

        var mods = HotkeyModifiers.None;
        var kb = Keyboard.Modifiers;
        if (kb.HasFlag(ModifierKeys.Control)) mods |= HotkeyModifiers.Control;
        if (kb.HasFlag(ModifierKeys.Alt)) mods |= HotkeyModifiers.Alt;
        if (kb.HasFlag(ModifierKeys.Shift)) mods |= HotkeyModifiers.Shift;
        if (kb.HasFlag(ModifierKeys.Windows)) mods |= HotkeyModifiers.Win;

        // Sem modificador o valor é enviado mesmo assim; o ViewModel valida e explica o erro.
        Gesture = new HotkeyGesture(mods, vk).ToString();
        Text = Gesture;
        Keyboard.ClearFocus();
    }
}
