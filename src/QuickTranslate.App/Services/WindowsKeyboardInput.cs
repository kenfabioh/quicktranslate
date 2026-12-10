using System.Runtime.InteropServices;
using QuickTranslate.App.Interop;
using QuickTranslate.Core.Workflow;

namespace QuickTranslate.App.Services;

/// <summary>Simula atalhos de teclado (Ctrl+A/C/V e Enter) via SendInput. Só é chamado após ação explícita do usuário.</summary>
public sealed class WindowsKeyboardInput : IKeyboardInput
{
    private static readonly int[] ModifierKeys =
    {
        NativeMethods.VK_CONTROL, NativeMethods.VK_MENU, NativeMethods.VK_SHIFT, NativeMethods.VK_LWIN, NativeMethods.VK_RWIN,
    };

    public async Task<bool> WaitForModifiersReleasedAsync(int timeoutMs, CancellationToken ct)
    {
        var waited = 0;
        while (ModifierKeys.Any(k => (NativeMethods.GetAsyncKeyState(k) & 0x8000) != 0))
        {
            if (waited >= timeoutMs) return false;
            await Task.Delay(15, ct).ConfigureAwait(false);
            waited += 15;
        }

        return true;
    }

    public void SendSelectAll() => SendChord(NativeMethods.VK_CONTROL, NativeMethods.VK_A);
    public void SendCopy() => SendChord(NativeMethods.VK_CONTROL, NativeMethods.VK_C);
    public void SendPaste() => SendChord(NativeMethods.VK_CONTROL, NativeMethods.VK_V);
    public void SendEnter() => SendChord(null, NativeMethods.VK_RETURN);

    private static void SendChord(ushort? modifier, ushort key)
    {
        var inputs = new List<NativeMethods.INPUT>();
        if (modifier is { } m) inputs.Add(Key(m, up: false));
        inputs.Add(Key(key, up: false));
        inputs.Add(Key(key, up: true));
        if (modifier is { } m2) inputs.Add(Key(m2, up: true));

        var array = inputs.ToArray();
        var sent = NativeMethods.SendInput((uint)array.Length, array, Marshal.SizeOf<NativeMethods.INPUT>());
        if (sent != array.Length)
            throw new InvalidOperationException("O Windows bloqueou o envio de teclas (o aplicativo de destino pode estar em modo administrador).");
    }

    private static NativeMethods.INPUT Key(ushort vk, bool up) => new()
    {
        type = NativeMethods.INPUT_KEYBOARD,
        u = new NativeMethods.InputUnion
        {
            ki = new NativeMethods.KEYBDINPUT
            {
                wVk = vk,
                wScan = (ushort)NativeMethods.MapVirtualKey(vk, 0),
                dwFlags = up ? NativeMethods.KEYEVENTF_KEYUP : 0,
            },
        },
    };
}
