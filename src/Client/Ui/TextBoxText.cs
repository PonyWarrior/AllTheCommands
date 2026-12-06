using System.Runtime.InteropServices;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>
/// Reads and writes a native text box's text around a LECE fault on 3.29: <see cref="ITextBox.Text"/> comes back empty
/// and <see cref="ITextBox.TextChanged"/> never fires for what the player types, although the typed text sits in the
/// control's content string (offset 0x338, where LECE itself means to read it). This reads that string directly, every
/// access first checked with VirtualQuery, and callers poll it each frame instead of waiting for the event.
/// </summary>
internal static class TextBoxText
{
    private const int ContentOffset = 0x338;
    private const int MaxChars = 1024;

    /// <summary>The box's current text: the content string read directly, or LECE's read when that is not possible.
    /// (LECE's read falls back to the last text written from code, which is stale once the player edits it.)</summary>
    public static string Read(ITextBox box) => ReadContent(box.NativeHandle) ?? box.Text;

    /// <summary>
    /// Sets the text. LECE skips the native write when the text equals what it last recorded, which goes stale as soon as
    /// the player types (it never learns of it), so a different value goes first to force the write through.
    /// </summary>
    public static void Write(ITextBox box, string text)
    {
        if (Read(box) == text) return;
        box.Text = text.Length == 0 ? " " : string.Empty;
        box.Text = text;
    }

    private static string? ReadContent(nint control)
    {
        if (control == 0 || !Readable(control + ContentOffset, 0x20)) return null;
        long size = Marshal.ReadInt64(control, ContentOffset + 0x10);
        long cap = Marshal.ReadInt64(control, ContentOffset + 0x18);
        if (size < 0 || size > MaxChars || cap < 7 || size > cap) return null;
        if (size == 0) return string.Empty;

        nint chars = control + ContentOffset;
        if (cap > 7)
        {
            chars = Marshal.ReadIntPtr(control, ContentOffset);
            if (chars < 0x10000 || chars > 0x7FFF_FFFF_FFFF || (chars & 1) != 0) return null;
        }
        if (!Readable(chars, (int)size * 2)) return null;

        var buffer = new char[size];
        for (int i = 0; i < size; i++)
            buffer[i] = (char)Marshal.ReadInt16(chars, i * 2);
        return new string(buffer);
    }

    internal static bool Readable(nint address, int length)
    {
        nint end = address + length;
        nint cursor = address;
        while (cursor < end)
        {
            if (VirtualQuery(cursor, out MemoryBasicInformation info, (nuint)Marshal.SizeOf<MemoryBasicInformation>()) == 0) return false;
            const uint Commit = 0x1000;
            const uint ReadableMask = 0x02 | 0x04 | 0x08 | 0x20 | 0x40 | 0x80;
            if (info.State != Commit || (info.Protect & ReadableMask) == 0 || (info.Protect & 0x100) != 0) return false;
            cursor = info.BaseAddress + (nint)info.RegionSize;
        }
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryBasicInformation
    {
        public nint BaseAddress;
        public nint AllocationBase;
        public uint AllocationProtect;
        public ushort PartitionId;
        public nuint RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [DllImport("kernel32.dll")]
    private static extern nuint VirtualQuery(nint address, out MemoryBasicInformation buffer, nuint length);
}
