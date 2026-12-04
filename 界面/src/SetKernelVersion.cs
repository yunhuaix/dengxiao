using System;
using System.IO;
using System.Runtime.InteropServices;

internal static class SetKernelVersion
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr BeginUpdateResource(string fileName, bool deleteExisting);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UpdateResource(IntPtr h, IntPtr type, IntPtr name, ushort lang, byte[] data, uint size);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool EndUpdateResource(IntPtr h, bool discard);

    private static void U16(Stream s, int v) { s.WriteByte((byte)(v & 0xFF)); s.WriteByte((byte)((v >> 8) & 0xFF)); }
    private static void U32(Stream s, uint v) { for (int i = 0; i < 4; i++) s.WriteByte((byte)((v >> (8 * i)) & 0xFF)); }
    private static void WStr(Stream s, string v) { foreach (char c in v) U16(s, c); U16(s, 0); }
    private static void Align4(Stream s) { while (s.Length % 4 != 0) s.WriteByte(0); }

    private static byte[] Node(string key, byte[] value, int valueLen, int type, byte[][] children)
    {
        MemoryStream ms = new MemoryStream();
        U16(ms, 0); U16(ms, valueLen); U16(ms, type);
        WStr(ms, key);
        Align4(ms);
        if (value != null) ms.Write(value, 0, value.Length);
        Align4(ms);
        if (children != null) foreach (byte[] c in children) ms.Write(c, 0, c.Length);
        byte[] arr = ms.ToArray();
        arr[0] = (byte)(arr.Length & 0xFF); arr[1] = (byte)((arr.Length >> 8) & 0xFF);
        return arr;
    }

    private static byte[] StrNode(string key, string val)
    {
        MemoryStream v = new MemoryStream();
        WStr(v, val);
        return Node(key, v.ToArray(), val.Length + 1, 1, null);
    }

    private static byte[] Blob()
    {
        int[] ver = { 1, 0, 1, 2 };
        uint ms = (uint)((ver[0] << 16) | ver[1]);
        uint ls = (uint)((ver[2] << 16) | ver[3]);
        MemoryStream f = new MemoryStream();
        U32(f, 0xFEEF04BD); U32(f, 0x00010000);
        U32(f, ms); U32(f, ls); U32(f, ms); U32(f, ls);
        U32(f, 0x3F); U32(f, 0); U32(f, 0x40004); U32(f, 1); U32(f, 0); U32(f, 0); U32(f, 0);

        byte[][] strs = new byte[][] {
            StrNode("Comments", "ITE8291 键盘 RGB 灯效独立工具"),
            StrNode("CompanyName", "yunhuai"),
            StrNode("FileDescription", "键盘灯效"),
            StrNode("FileVersion", "1.0.2.5"),
            StrNode("InternalName", "键盘灯效控制.exe"),
            StrNode("LegalCopyright", "Copyright © 2026 yunhuai"),
            StrNode("OriginalFilename", "键盘灯效控制.exe"),
            StrNode("ProductName", "键盘灯效控制"),
            StrNode("ProductVersion", "1.0.2.5")
        };

        MemoryStream trans = new MemoryStream();
        U16(trans, 0x0804); U16(trans, 0x04B0);
        byte[] transNode = Node("Translation", trans.ToArray(), 4, 0, null);

        byte[] sfi = Node("StringFileInfo", null, 0, 1, new byte[][] {
            Node("080404B0", null, 0, 1, strs)
        });
        byte[] vfi = Node("VarFileInfo", null, 0, 1, new byte[][] { transNode });
        return Node("VS_VERSION_INFO", f.ToArray(), 52, 0, new byte[][] { sfi, vfi });
    }

    private static int Main(string[] args)
    {
        string file = args[0];
        byte[] blob = Blob();
        IntPtr h = BeginUpdateResource(file, false);
        if (h == IntPtr.Zero)
        {
            Console.WriteLine("BeginUpdateResource failed: " + Marshal.GetLastWin32Error());
            return 2;
        }
        // remove the old neutral-language RT_VERSION, then add the new one
        UpdateResource(h, (IntPtr)16, (IntPtr)1, 0, null, 0);
        bool ok = UpdateResource(h, (IntPtr)16, (IntPtr)1, 0x0804, blob, (uint)blob.Length);
        bool end = EndUpdateResource(h, false);
        Console.WriteLine("update=" + ok + " end=" + end + " size=" + blob.Length + " err=" + Marshal.GetLastWin32Error());
        return ok && end ? 0 : 3;
    }
}
