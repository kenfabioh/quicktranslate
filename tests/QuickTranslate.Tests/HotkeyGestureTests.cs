using QuickTranslate.Core.Hotkeys;

namespace QuickTranslate.Tests;

public class HotkeyGestureTests
{
    [Theory]
    [InlineData("Ctrl+Alt+T", HotkeyModifiers.Control | HotkeyModifiers.Alt, 'T')]
    [InlineData("ctrl+shift+f5", HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x74)]
    [InlineData("Win+Space", HotkeyModifiers.Win, 0x20)]
    [InlineData("Ctrl+Alt+Enter", HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x0D)]
    [InlineData("F9", HotkeyModifiers.None, 0x78)]
    public void Parses_valid_gestures(string text, HotkeyModifiers mods, int vk)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var g));
        Assert.Equal(mods, g.Modifiers);
        Assert.Equal(vk, g.VirtualKey);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("Ctrl+Alt")]        // sem tecla
    [InlineData("T")]               // sem modificador
    [InlineData("Ctrl+T+Y")]        // duas teclas
    [InlineData("Ctrl+Banana")]
    public void Rejects_invalid_gestures(string? text) => Assert.False(HotkeyGesture.TryParse(text, out _));

    [Theory]
    [InlineData("Ctrl+Alt+T")]
    [InlineData("Ctrl+Shift+F12")]
    [InlineData("Alt+Win+Enter")]
    [InlineData("Ctrl+Alt+Num5")]
    public void Round_trips_through_text(string text)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var g));
        Assert.Equal(text, g.ToString());
    }

    [Fact]
    public void Modifier_values_match_win32_register_hotkey()
    {
        Assert.Equal(1, (int)HotkeyModifiers.Alt);
        Assert.Equal(2, (int)HotkeyModifiers.Control);
        Assert.Equal(4, (int)HotkeyModifiers.Shift);
        Assert.Equal(8, (int)HotkeyModifiers.Win);
    }
}
