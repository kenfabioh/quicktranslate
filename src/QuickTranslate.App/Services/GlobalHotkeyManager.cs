using System.ComponentModel;
using System.Windows.Interop;
using QuickTranslate.App.Interop;
using QuickTranslate.Core.Hotkeys;

namespace QuickTranslate.App.Services;

public enum HotkeyId
{
    TranslateReplace = 1,
    TranslateAndSend = 2,
    TranslateIncoming = 3,
}

public sealed record HotkeyStatus(HotkeyGesture? Gesture, bool Registered, string Message);

/// <summary>Registra atalhos globais (RegisterHotKey) em uma janela invisível somente de mensagens.</summary>
public sealed class GlobalHotkeyManager : IDisposable
{
    private readonly HwndSource _source;
    private readonly Dictionary<HotkeyId, HotkeyStatus> _status = new();

    public GlobalHotkeyManager()
    {
        _source = new HwndSource(new HwndSourceParameters("QuickTranslate.HotkeySink")
        {
            ParentWindow = NativeMethods.HWND_MESSAGE,
            Width = 0,
            Height = 0,
        });
        _source.AddHook(WndProc);
    }

    public event Action<HotkeyId>? HotkeyPressed;

    /// <summary>Disparado quando o estado de registro de algum atalho muda.</summary>
    public event Action? StatusChanged;

    public IReadOnlyDictionary<HotkeyId, HotkeyStatus> Status => _status;

    /// <summary>Registra (ou re-registra) um atalho. Passar null desativa-o.</summary>
    public HotkeyStatus Register(HotkeyId id, HotkeyGesture? gesture)
    {
        NativeMethods.UnregisterHotKey(_source.Handle, (int)id);

        HotkeyStatus status;
        if (gesture is not { } g)
        {
            status = new HotkeyStatus(null, false, "Desativado.");
        }
        else if (NativeMethods.RegisterHotKey(_source.Handle, (int)id, (uint)g.Modifiers | NativeMethods.MOD_NOREPEAT, (uint)g.VirtualKey))
        {
            status = new HotkeyStatus(g, true, "Ativo.");
        }
        else
        {
            var error = new Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error()).NativeErrorCode;
            var reason = error == 1409
                ? "já está em uso por outro aplicativo."
                : $"não pôde ser registrado (erro {error}).";
            status = new HotkeyStatus(g, false, $"O atalho {g} {reason}");
        }

        _status[id] = status;
        StatusChanged?.Invoke();
        return status;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY)
        {
            var id = (HotkeyId)wParam.ToInt32();
            if (Enum.IsDefined(id))
            {
                handled = true;
                HotkeyPressed?.Invoke(id);
            }
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        foreach (var id in Enum.GetValues<HotkeyId>())
            NativeMethods.UnregisterHotKey(_source.Handle, (int)id);
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}
