namespace IToriBridge.Core;

/// <summary>
/// Maps PC keys pressed while a phone screen is shown to USB HID keyboard usage + HID modifier bitmap.
/// Physical keys (WPF <c>Key</c> values, passed as int so this stays testable without WPF) are mapped directly, so
/// Shift / Ctrl combinations do not depend on what character Windows or the Korean IME produces in TextInput.
/// Modifier bits (device_hub_ffi.h: "bits zero through seven map usages E0 through E7"):
/// 0x01 Left Ctrl (E0), 0x02 Left Shift (E1), 0x04 Left Alt (E2), 0x08 Left GUI/Cmd (E3).
/// </summary>
public static class PhoneKeyMap
{
    public const byte LeftCtrl = 0x01;
    public const byte LeftShift = 0x02;
    public const byte LeftAlt = 0x04;
    public const byte LeftGui = 0x08;

    public const ushort HidSpace = 0x2C;
    public const ushort HidCapsLock = 0x39;

    // System.Windows.Input.Key values (checked against the WPF enum in unit tests).
    internal const int K_Back = 2, K_Tab = 3, K_Enter = 6, K_Escape = 13, K_Space = 18,
        K_End = 21, K_Home = 22, K_Left = 23, K_Up = 24, K_Right = 25, K_Down = 26,
        K_Insert = 31, K_Delete = 32,
        K_D0 = 34, K_D9 = 43, K_A = 44, K_Z = 69,
        K_NumPad0 = 74, K_NumPad9 = 83, K_Multiply = 84, K_Add = 85, K_Subtract = 87, K_Decimal = 88, K_Divide = 89,
        K_F1 = 90, K_F12 = 101,
        K_HangulMode = 9, K_KanaMode = 9, K_CapsLock = 8,
        K_OemSemicolon = 140, K_OemPlus = 141, K_OemComma = 142, K_OemMinus = 143, K_OemPeriod = 144,
        K_OemQuestion = 145, K_OemTilde = 146, K_OemOpenBrackets = 149, K_OemPipe = 150, K_OemCloseBrackets = 151, K_OemQuotes = 152;

    public enum SpecialKey { None, Back, Enter, Tab, Escape, Delete, Right, Left, Down, Up, Space, Hangul }

    /// <summary>Legacy special-key mapping (kept for callers that only know special keys).</summary>
    public static bool TryMap(SpecialKey key, bool ctrl, bool shift, out ushort usage, out byte mods)
    {
        usage = 0; mods = 0;
        if ((key == SpecialKey.Space && ctrl) || key == SpecialKey.Hangul)
        {
            usage = HidSpace; mods = LeftCtrl;
            return true;
        }
        usage = key switch
        {
            SpecialKey.Back => 0x2A, SpecialKey.Enter => 0x28, SpecialKey.Tab => 0x2B, SpecialKey.Escape => 0x29, SpecialKey.Delete => 0x4C,
            SpecialKey.Right => 0x4F, SpecialKey.Left => 0x50, SpecialKey.Down => 0x51, SpecialKey.Up => 0x52,
            _ => (ushort)0,
        };
        if (usage == 0) return false;
        if (shift && key is SpecialKey.Right or SpecialKey.Left or SpecialKey.Down or SpecialKey.Up) mods = LeftShift;
        return true;
    }

    /// <summary>HID usage for a physical WPF key, or 0 if the key is not forwarded.</summary>
    public static ushort UsageOf(int key)
    {
        if (key >= K_A && key <= K_Z) return (ushort)(0x04 + key - K_A);
        if (key >= K_D0 + 1 && key <= K_D9) return (ushort)(0x1E + key - K_D0 - 1);
        if (key == K_D0) return 0x27;
        if (key >= K_NumPad0 + 1 && key <= K_NumPad9) return (ushort)(0x59 + key - K_NumPad0 - 1);
        if (key == K_NumPad0) return 0x62;
        if (key >= K_F1 && key <= K_F12) return (ushort)(0x3A + key - K_F1);
        return key switch
        {
            K_Enter => 0x28, K_Escape => 0x29, K_Back => 0x2A, K_Tab => 0x2B, K_Space => HidSpace,
            K_OemMinus => 0x2D, K_OemPlus => 0x2E, K_OemOpenBrackets => 0x2F, K_OemCloseBrackets => 0x30, K_OemPipe => 0x31,
            K_OemSemicolon => 0x33, K_OemQuotes => 0x34, K_OemTilde => 0x35, K_OemComma => 0x36, K_OemPeriod => 0x37, K_OemQuestion => 0x38,
            K_CapsLock => HidCapsLock,
            K_Insert => 0x49, K_Home => 0x4A, K_Delete => 0x4C, K_End => 0x4D,
            K_Right => 0x4F, K_Left => 0x50, K_Down => 0x51, K_Up => 0x52,
            K_Divide => 0x54, K_Multiply => 0x55, K_Subtract => 0x56, K_Add => 0x57, K_Decimal => 0x63,
            _ => 0,
        };
    }

    public static bool IsLanguageKey(int key) => key is K_HangulMode or K_KanaMode;

    /// <summary>
    /// Maps a physical key press to one HID tap. Returns false when the key is not forwarded (the caller then lets
    /// WPF deliver it, e.g. TextInput for characters this map does not know).
    /// Ctrl + Space and 한/영 → Ctrl + Space (iOS hardware-keyboard language switch).
    /// Ctrl + A/C/X/V/Z → Command (Left GUI) + key, like the same shortcut on the iPhone.
    /// </summary>
    public static bool MapPhysical(int key, bool ctrl, bool shift, bool alt, out ushort usage, out byte mods)
    {
        usage = 0; mods = 0;
        if (IsLanguageKey(key) || (key == K_Space && ctrl && !alt))
        {
            usage = HidSpace; mods = LeftCtrl;
            return true;
        }
        ushort u = UsageOf(key);
        if (u == 0) return false;
        if (alt) return false; // Alt / AltGr combinations are not forwarded
        if (ctrl)
        {
            bool shortcut = key is K_A or (K_A + 2) or (K_A + 23) or (K_A + 21) or (K_A + 25); // A, C, X, V, Z
            if (!shortcut) return false;
            usage = u; mods = (byte)(LeftGui | (shift ? LeftShift : 0));
            return true;
        }
        usage = u;
        if (shift) mods = LeftShift;
        return true;
    }

    /// <summary>True for keys whose auto-repeat must not be forwarded (language toggle would flip back and forth).</summary>
    public static bool SuppressRepeat(ushort usage, byte mods) => usage == HidSpace && mods == LeftCtrl;
}
