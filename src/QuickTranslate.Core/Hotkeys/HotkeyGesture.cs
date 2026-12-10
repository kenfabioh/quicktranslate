namespace QuickTranslate.Core.Hotkeys;

/// <summary>Modificadores com os mesmos valores usados por RegisterHotKey (Win32).</summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 0x1,
    Control = 0x2,
    Shift = 0x4,
    Win = 0x8,
}

/// <summary>Atalho global: modificadores + código de tecla virtual (VK) do Windows.</summary>
public readonly record struct HotkeyGesture(HotkeyModifiers Modifiers, int VirtualKey)
{
    private static readonly Dictionary<string, int> NameToVk = BuildTable();
    private static readonly Dictionary<int, string> VkToName = NameToVk
        .GroupBy(kv => kv.Value)
        .ToDictionary(g => g.Key, g => g.First().Key);

    /// <summary>Um atalho global precisa de ao menos um modificador (exceto teclas F1–F24).</summary>
    public bool IsValid =>
        VirtualKey != 0 && VkToName.ContainsKey(VirtualKey) &&
        (Modifiers != HotkeyModifiers.None || (VirtualKey >= 0x70 && VirtualKey <= 0x87));

    public static bool IsKnownKey(int virtualKey) => VkToName.ContainsKey(virtualKey);

    public static string? NameOf(int virtualKey) => VkToName.GetValueOrDefault(virtualKey);

    public static bool TryParse(string? text, out HotkeyGesture gesture)
    {
        gesture = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var mods = HotkeyModifiers.None;
        var key = 0;
        foreach (var rawPart in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (rawPart.ToLowerInvariant())
            {
                case "ctrl" or "control" or "ctl": mods |= HotkeyModifiers.Control; break;
                case "alt": mods |= HotkeyModifiers.Alt; break;
                case "shift": mods |= HotkeyModifiers.Shift; break;
                case "win" or "windows": mods |= HotkeyModifiers.Win; break;
                default:
                    if (key != 0 || !NameToVk.TryGetValue(rawPart, out key)) return false;
                    break;
            }
        }

        var parsed = new HotkeyGesture(mods, key);
        if (!parsed.IsValid) return false;
        gesture = parsed;
        return true;
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyModifiers.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");
        parts.Add(VkToName.GetValueOrDefault(VirtualKey, $"0x{VirtualKey:X2}"));
        return string.Join("+", parts);
    }

    private static Dictionary<string, int> BuildTable()
    {
        var t = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var c = 'A'; c <= 'Z'; c++) t[c.ToString()] = c;
        for (var d = '0'; d <= '9'; d++) t[d.ToString()] = d;
        for (var i = 1; i <= 24; i++) t[$"F{i}"] = 0x6F + i;
        t["Enter"] = 0x0D; t["Return"] = 0x0D;
        t["Space"] = 0x20; t["Tab"] = 0x09; t["Esc"] = 0x1B; t["Escape"] = 0x1B;
        t["Backspace"] = 0x08; t["Insert"] = 0x2D; t["Delete"] = 0x2E;
        t["Home"] = 0x24; t["End"] = 0x23; t["PageUp"] = 0x21; t["PageDown"] = 0x22;
        t["Left"] = 0x25; t["Up"] = 0x26; t["Right"] = 0x27; t["Down"] = 0x28;
        t["Num0"] = 0x60; t["Num1"] = 0x61; t["Num2"] = 0x62; t["Num3"] = 0x63; t["Num4"] = 0x64;
        t["Num5"] = 0x65; t["Num6"] = 0x66; t["Num7"] = 0x67; t["Num8"] = 0x68; t["Num9"] = 0x69;
        t["Num*"] = 0x6A; t["Num+"] = 0x6B; t["Num-"] = 0x6D; t["Num."] = 0x6E; t["Num/"] = 0x6F;
        t["`"] = 0xC0; t["-"] = 0xBD; t["="] = 0xBB; t["["] = 0xDB; t["]"] = 0xDD;
        t["\\"] = 0xDC; t[";"] = 0xBA; t["'"] = 0xDE; t[","] = 0xBC; t["."] = 0xBE; t["/"] = 0xBF;
        return t;
    }
}
