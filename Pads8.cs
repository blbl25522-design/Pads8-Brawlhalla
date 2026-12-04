// Pads8: gives Brawlhalla (Adobe AIR) up to 8 independent controllers for local play.
//
// Why it exists (measured on AIR 51.1.1.4):
//   1. If any XInput pad is present at startup, AIR ignores every DirectInput pad.
//   2. DirectInput pads that share a VID/PID all return the first pad's input.
// So every real pad is mirrored, one button to one button, to a virtual DS4 with its own PID,
// and the real pads are hidden from other programs with HidHide while the tool is running.
// Xbox pads are read through their HID device rather than XInput, which stops at 4 pads.
// The game's files and process are never touched.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace Pads8
{
    /// <summary>Interface language: Arabic when Windows is in Arabic, English otherwise; switchable in the window.</summary>
    public static class L
    {
        public static bool Arabic = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar";
        public static string T(string ar, string en) { return Arabic ? ar : en; }
    }

    /// <summary>Light or dark colours: follows the Windows app theme, switchable in the window.</summary>
    public static class Theme
    {
        public static bool Dark = WindowsUsesDark();

        static bool WindowsUsesDark()
        {
            object v = Microsoft.Win32.Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
            return v is int && (int)v == 0;
        }

        public static Color Back { get { return Dark ? Color.FromArgb(32, 32, 32) : Color.FromArgb(243, 243, 243); } }
        public static Color Panel { get { return Dark ? Color.FromArgb(45, 45, 45) : Color.White; } }
        public static Color Text { get { return Dark ? Color.FromArgb(240, 240, 240) : Color.FromArgb(28, 28, 28); } }
        public static Color Border { get { return Dark ? Color.FromArgb(80, 80, 80) : Color.FromArgb(200, 200, 200); } }
        public static Color Active { get { return Dark ? Color.FromArgb(30, 110, 50) : Color.FromArgb(170, 230, 170); } }
        public static Color Lost { get { return Dark ? Color.FromArgb(110, 40, 40) : Color.FromArgb(255, 220, 220); } }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        /// <summary>Dark title bar on Windows 10 2004+ and 11; ignored elsewhere.</summary>
        public static void TitleBar(IntPtr hwnd)
        {
            int on = Dark ? 1 : 0;
            try { DwmSetWindowAttribute(hwnd, 20, ref on, 4); } catch (Exception e) { Trace.WriteLine(e); }
        }
    }

    /// <summary>Pad state in DS4 layout. Buttons: low nibble = hat (8 = neutral), then DS4 button bits.</summary>
    public struct PadState
    {
        public byte LX, LY, RX, RY, L2, R2, Special;
        public ushort Buttons;

        public static PadState Neutral
        {
            get { return new PadState { LX = 128, LY = 128, RX = 128, RY = 128, Buttons = 8 }; }
        }

        public bool IsActive
        {
            get
            {
                return Buttons != 8 || Special != 0 || L2 > 40 || R2 > 40
                    || Math.Abs(LX - 128) > 50 || Math.Abs(LY - 128) > 50;
            }
        }
    }

    public static class Mapper
    {
        static byte Axis(short v) { return (byte)((v + 32768) >> 8); }

        // XInput Y points up, DS4 Y points down. 32767 - v cannot overflow because it is computed as int.
        static byte AxisInverted(short v) { return (byte)((32767 - v) >> 8); }

        static int Hat(bool up, bool down, bool left, bool right)
        {
            if (up && down) { up = false; down = false; }
            if (left && right) { left = false; right = false; }
            if (up) return right ? 1 : left ? 7 : 0;
            if (down) return right ? 3 : left ? 5 : 4;
            return right ? 2 : left ? 6 : 8;
        }

        public static PadState FromXInput(ushort b, byte lt, byte rt, short lx, short ly, short rx, short ry)
        {
            int o = Hat((b & 1) != 0, (b & 2) != 0, (b & 4) != 0, (b & 8) != 0);
            if ((b & 0x4000) != 0) o |= 0x10;   // X -> square
            if ((b & 0x1000) != 0) o |= 0x20;   // A -> cross
            if ((b & 0x2000) != 0) o |= 0x40;   // B -> circle
            if ((b & 0x8000) != 0) o |= 0x80;   // Y -> triangle
            if ((b & 0x0100) != 0) o |= 0x100;  // LB -> L1
            if ((b & 0x0200) != 0) o |= 0x200;  // RB -> R1
            if (lt > 30) o |= 0x400;
            if (rt > 30) o |= 0x800;
            if ((b & 0x0020) != 0) o |= 0x1000; // Back -> Share
            if ((b & 0x0010) != 0) o |= 0x2000; // Start -> Options
            if ((b & 0x0040) != 0) o |= 0x4000;
            if ((b & 0x0080) != 0) o |= 0x8000;
            return new PadState
            {
                LX = Axis(lx), LY = AxisInverted(ly), RX = Axis(rx), RY = AxisInverted(ry),
                L2 = lt, R2 = rt, Buttons = (ushort)o
            };
        }

        /// <summary>
        /// Generic HID gamepad in Xbox button order (1 A, 2 B, 3 X, 4 Y, 5 LB, 6 RB, 7 View, 8 Menu, 9 LS, 10 RS).
        /// Axes are 0..255 with Y pointing down, hat is 0..7 clockwise from up or -1, buttons bit 0 = button 1.
        /// </summary>
        public static PadState FromHidGamepad(byte lx, byte ly, byte rx, byte ry, byte lt, byte rt, int hat, int buttons)
        {
            int o = hat >= 0 && hat <= 7 ? hat : 8;
            int[] bits = { 0x20, 0x40, 0x10, 0x80, 0x100, 0x200, 0x1000, 0x2000, 0x4000, 0x8000 };
            for (int i = 0; i < bits.Length; i++) if ((buttons & (1 << i)) != 0) o |= bits[i];
            if (lt > 30) o |= 0x400;
            if (rt > 30) o |= 0x800;
            return new PadState { LX = lx, LY = ly, RX = rx, RY = ry, L2 = lt, R2 = rt, Buttons = (ushort)o };
        }

        /// <summary>Scales a raw HID value to 0..255 using the field's logical range.</summary>
        public static byte Scale(uint raw, int min, int max, int bits)
        {
            long v = raw;
            if (max <= min) { min = 0; max = bits >= 31 ? int.MaxValue : (1 << bits) - 1; }
            else if (min < 0 && bits > 0 && bits < 32 && (v & (1L << (bits - 1))) != 0) v -= 1L << bits;
            if (v <= min) return 0;
            if (v >= max) return 255;
            return (byte)((v - min) * 255 / (max - min));
        }

        /// <summary>Decodes DS4 and DualSense input reports (USB, simple Bluetooth and full Bluetooth).</summary>
        public static bool FromSony(bool dualSense, int reportLength, byte[] r, int n, out PadState s)
        {
            s = PadState.Neutral;
            int stick, buttons, triggers;
            if (n < 10) return false;
            if (dualSense && r[0] == 0x31) { stick = 2; triggers = 6; buttons = 9; }
            else if (dualSense && r[0] == 0x01 && reportLength == 64) { stick = 1; triggers = 5; buttons = 8; }
            else if (!dualSense && r[0] == 0x11) { stick = 3; buttons = 7; triggers = 10; }
            else if (r[0] == 0x01) { stick = 1; buttons = 5; triggers = 8; }
            else return false;
            if (n < Math.Max(buttons + 3, triggers + 2)) return false;

            s.LX = r[stick]; s.LY = r[stick + 1]; s.RX = r[stick + 2]; s.RY = r[stick + 3];
            s.L2 = r[triggers]; s.R2 = r[triggers + 1];
            int b = r[buttons] | (r[buttons + 1] << 8);
            if ((b & 15) > 8) b = (b & ~15) | 8;
            s.Buttons = (ushort)b;
            s.Special = (byte)(r[buttons + 2] & 3);
            return true;
        }
    }

    static class Native
    {
        public static readonly IntPtr Invalid = new IntPtr(-1);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sec, uint mode, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool DeviceIoControl(IntPtr h, uint code, byte[] inBuf, int inLen, byte[] outBuf, int outLen, out int ret, IntPtr ov);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ReadFile(IntPtr h, IntPtr buf, int len, IntPtr read, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetOverlappedResult(IntPtr h, IntPtr ov, out int n, bool wait);
        [DllImport("kernel32.dll")] public static extern bool CancelIoEx(IntPtr h, IntPtr ov);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_Interface_List_SizeW(out int len, ref Guid g, string id, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_Interface_ListW(ref Guid g, string id, char[] buf, int len, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Locate_DevNodeW(out uint node, string id, int flags);
        [DllImport("cfgmgr32.dll")] static extern int CM_Get_Parent(out uint parent, uint node, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_IDW(uint node, StringBuilder buf, int len, int flags);

        [DllImport("hid.dll")] public static extern bool HidD_GetPreparsedData(IntPtr h, out IntPtr data);
        [DllImport("hid.dll")] public static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")] public static extern bool HidD_GetInputReport(IntPtr h, byte[] buf, int len);
        [DllImport("hid.dll")] public static extern int HidP_GetCaps(IntPtr data, [Out] ushort[] caps);
        [DllImport("hid.dll")]
        public static extern int HidP_GetValueCaps(int type, [Out] byte[] caps, ref ushort len, IntPtr data);
        [DllImport("hid.dll")]
        public static extern int HidP_GetUsageValue(int type, ushort page, ushort link, ushort usage, out uint value,
            IntPtr data, byte[] report, int reportLen);
        [DllImport("hid.dll")]
        public static extern int HidP_GetUsages(int type, ushort page, ushort link, [Out] ushort[] list, ref int len,
            IntPtr data, byte[] report, int reportLen);
        [DllImport("hid.dll")] public static extern int HidP_MaxUsageListLength(int type, ushort page, IntPtr data);
        public const int HidpSuccess = 0x00110000;

        [DllImport("xinput1_4.dll")] public static extern uint XInputGetState(uint index, byte[] state);

        public static readonly Guid HidGuid = new Guid("4D1E55B2-F16F-11CF-88CB-001111000030");
        public static readonly Guid VigemGuid = new Guid("96E42B22-F5E9-42F8-B043-ED0F932F014F");

        public static string[] Interfaces(Guid g)
        {
            int len;
            if (CM_Get_Device_Interface_List_SizeW(out len, ref g, null, 0) != 0 || len < 2) return new string[0];
            char[] buf = new char[len];
            if (CM_Get_Device_Interface_ListW(ref g, null, buf, len, 0) != 0) return new string[0];
            return new string(buf).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
        }

        /// <summary>\\?\HID#VID_x#y#{guid} -> HID\VID_x\y</summary>
        public static string InstanceId(string path)
        {
            string s = path.StartsWith(@"\\?\") ? path.Substring(4) : path;
            int end = s.LastIndexOf("#{", StringComparison.Ordinal);
            if (end > 0) s = s.Substring(0, end);
            return s.Replace('#', '\\');
        }

        public static bool IsUnder(string instanceId, string ancestorId)
        {
            uint node;
            if (CM_Locate_DevNodeW(out node, instanceId, 0) != 0) return false;
            for (int i = 0; i < 16; i++)
            {
                StringBuilder sb = new StringBuilder(512);
                if (CM_Get_Device_IDW(node, sb, sb.Capacity, 0) == 0
                    && string.Equals(sb.ToString(), ancestorId, StringComparison.OrdinalIgnoreCase)) return true;
                uint parent;
                if (CM_Get_Parent(out parent, node, 0) != 0) return false;
                node = parent;
            }
            return false;
        }
    }

    /// <summary>Virtual DS4 pads. Closing the bus handle removes every pad, even after a crash.</summary>
    public sealed class VirtualPads : IDisposable
    {
        // Every pad needs its own PID; AIR treats pads with equal VID/PID as the same device.
        public const ushort Vid = 0x054C, FirstPid = 0x05C4;
        const uint FirstSerial = 801;
        readonly IntPtr bus;
        readonly List<uint> serials = new List<uint>();

        public static string BusInstanceId
        {
            get
            {
                string[] p = Native.Interfaces(Native.VigemGuid);
                return p.Length == 0 ? null : Native.InstanceId(p[0]);
            }
        }

        static uint Code(uint i) { return (0x2Au << 16) | (2u << 14) | ((0x801u + i) << 2); }

        static byte[] Pack(int size, uint serial)
        {
            byte[] d = new byte[size];
            BitConverter.GetBytes(size).CopyTo(d, 0);
            BitConverter.GetBytes(serial).CopyTo(d, 4);
            return d;
        }

        bool Call(uint i, byte[] d)
        {
            int ret;
            return Native.DeviceIoControl(bus, Code(i), d, d.Length, d, d.Length, out ret, IntPtr.Zero);
        }

        public VirtualPads(int count)
        {
            string[] p = Native.Interfaces(Native.VigemGuid);
            if (p.Length == 0) throw new InvalidOperationException(L.T("تعريف ViGEmBus غير موجود. ثبّته ثم أعد تشغيل Windows.", "The ViGEmBus driver is not installed. Install it, then restart Windows."));
            bus = Native.CreateFileW(p[0], 0xC0000000, 3, IntPtr.Zero, 3, 0x80, IntPtr.Zero);
            if (bus == Native.Invalid) throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                if (!Call(2, Pack(8, 1))) throw new InvalidOperationException(L.T("إصدار ViGEmBus غير متوافق.", "This ViGEmBus version is not supported."));
                for (int i = 0; i < count; i++)
                {
                    uint serial = FirstSerial + (uint)i;
                    byte[] d = Pack(16, serial);
                    BitConverter.GetBytes(2u).CopyTo(d, 8);
                    BitConverter.GetBytes(Vid).CopyTo(d, 12);
                    BitConverter.GetBytes((ushort)(FirstPid + i)).CopyTo(d, 14);
                    if (!Call(0, d)) throw new Win32Exception(Marshal.GetLastWin32Error());
                    serials.Add(serial);
                    Call(3, Pack(8, serial));
                    Thread.Sleep(400);
                    Submit(i, PadState.Neutral);
                }
            }
            catch { Dispose(); throw; }
        }

        public bool Submit(int index, PadState s)
        {
            byte[] d = Pack(20, serials[index]);
            d[8] = s.LX; d[9] = s.LY; d[10] = s.RX; d[11] = s.RY;
            d[12] = (byte)s.Buttons; d[13] = (byte)(s.Buttons >> 8);
            d[14] = s.Special; d[15] = s.L2; d[16] = s.R2;
            return Call(0x202, d);
        }

        bool disposed;
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            for (int i = serials.Count - 1; i >= 0; i--) Call(1, Pack(8, serials[i]));
            Native.CloseHandle(bus);
        }
    }

    public abstract class Source : IDisposable
    {
        public string Name;
        public abstract bool Read(out PadState s);
        public virtual void Dispose() { }
    }

    public sealed class XInputSource : Source
    {
        readonly uint slot;
        readonly byte[] buf = new byte[16];
        int retryAt;

        public XInputSource(uint slot) { this.slot = slot; Name = "Xbox " + (slot + 1); }

        public static bool Connected(uint slot) { return Native.XInputGetState(slot, new byte[16]) == 0; }

        public override bool Read(out PadState s)
        {
            s = PadState.Neutral;
            // Polling an empty XInput slot is slow, so a missing pad is only retried once a second.
            if (retryAt != 0 && unchecked(Environment.TickCount - retryAt) < 0) return false;
            if (Native.XInputGetState(slot, buf) != 0)
            {
                retryAt = unchecked(Environment.TickCount + 1000) | 1;
                return false;
            }
            retryAt = 0;
            s = Mapper.FromXInput(BitConverter.ToUInt16(buf, 4), buf[6], buf[7],
                BitConverter.ToInt16(buf, 8), BitConverter.ToInt16(buf, 10),
                BitConverter.ToInt16(buf, 12), BitConverter.ToInt16(buf, 14));
            return true;
        }
    }

    /// <summary>Reads one HID device on its own thread with overlapped reads; subclasses decode the reports.</summary>
    public abstract class HidSource : Source
    {
        public readonly string Path;
        public volatile string Info = "";
        readonly Thread thread;
        readonly object gate = new object();
        PadState last = PadState.Neutral;
        bool ok;
        volatile bool stop;

        protected HidSource(string path)
        {
            Path = path;
            thread = new Thread(Run) { IsBackground = true };
        }

        /// <summary>Called by subclasses once their own fields are set.</summary>
        protected void Begin() { thread.Start(); }

        /// <summary>Checks the device and reads its layout. Returns false for a device this source cannot use.</summary>
        protected abstract bool Prepare(IntPtr pre, int reportLength);
        /// <summary>True for pads that send nothing while idle; they count as connected once opened.</summary>
        protected virtual bool ReportsChangesOnly { get { return false; } }
        protected abstract bool Decode(IntPtr pre, byte[] data, int n, out PadState s);

        public override bool Read(out PadState s)
        {
            lock (gate) { s = last; return ok; }
        }

        void Set(PadState s, bool good) { lock (gate) { last = s; ok = good; } }

        void Run()
        {
            while (!stop)
            {
                try { ReadLoop(); } catch (Exception e) { Info = e.Message; Trace.WriteLine(e); }
                Set(PadState.Neutral, false);
                for (int i = 0; i < 10 && !stop; i++) Thread.Sleep(100);
            }
        }

        void ReadLoop()
        {
            const int Pending = 997;
            IntPtr h = Native.CreateFileW(Path, 0x80000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            if (h == Native.Invalid) { Info = "open failed " + Marshal.GetLastWin32Error(); return; }
            IntPtr buf = IntPtr.Zero, ov = IntPtr.Zero, pre = IntPtr.Zero;
            try
            {
                ushort[] caps = new ushort[32];
                if (!Native.HidD_GetPreparsedData(h, out pre)) { pre = IntPtr.Zero; return; }
                Native.HidP_GetCaps(pre, caps);
                int len = caps[2];
                // caps[0] = usage, caps[1] = usage page: only joystick and gamepad collections.
                if (caps[1] != 1 || (caps[0] != 5 && caps[0] != 4) || len < 2) { Info = "not a gamepad"; return; }
                if (!Prepare(pre, len)) return;

                byte[] data = new byte[len];
                // Some pads only report changes, so an idle pad would look disconnected: ask for its state once.
                if (ReportsChangesOnly)
                {
                    PadState first = PadState.Neutral;
                    bool got = Native.HidD_GetInputReport(h, data, len) && Decode(pre, data, len, out first);
                    Set(got ? first : PadState.Neutral, true);
                    Info += got ? " | initial report ok" : " | no initial report";
                    Array.Clear(data, 0, len);
                }
                int ovSize = Marshal.SizeOf(typeof(NativeOverlapped));
                buf = Marshal.AllocHGlobal(len);
                ov = Marshal.AllocHGlobal(ovSize);
                using (ManualResetEvent ready = new ManualResetEvent(false))
                {
                    while (!stop)
                    {
                        ready.Reset();
                        NativeOverlapped o = new NativeOverlapped();
                        o.EventHandle = ready.SafeWaitHandle.DangerousGetHandle();
                        Marshal.StructureToPtr(o, ov, false);
                        if (!Native.ReadFile(h, buf, len, IntPtr.Zero, ov) && Marshal.GetLastWin32Error() != Pending) return;
                        while (!ready.WaitOne(200))
                        {
                            if (!stop) continue;
                            Native.CancelIoEx(h, ov);
                            break;
                        }
                        // Waits for the cancelled read too, so the buffers are never freed while in use.
                        int n;
                        if (!Native.GetOverlappedResult(h, ov, out n, true)) return;
                        Marshal.Copy(buf, data, 0, n);
                        PadState s;
                        if (Decode(pre, data, n, out s)) Set(s, true);
                    }
                }
            }
            finally
            {
                Native.CloseHandle(h);
                if (pre != IntPtr.Zero) Native.HidD_FreePreparsedData(pre);
                if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
                if (ov != IntPtr.Zero) Marshal.FreeHGlobal(ov);
            }
        }

        /// <summary>HID device paths matching the pattern, skipping virtual pads (ours or another tool's) under ViGEmBus.</summary>
        protected static List<Match> FindReal(Regex ids)
        {
            List<Match> found = new List<Match>();
            string busId = VirtualPads.BusInstanceId;
            foreach (string p in Native.Interfaces(Native.HidGuid))
            {
                Match m = ids.Match(p);
                if (!m.Success) continue;
                if (busId != null && Native.IsUnder(Native.InstanceId(p), busId)) continue;
                found.Add(m);
            }
            return found;
        }

        public override void Dispose() { stop = true; thread.Join(1500); }
    }

    public sealed class SonySource : HidSource
    {
        static readonly Regex Ids = new Regex(@"vid(?:_|&0002)054c.*?pid(?:_|&)(05c4|09cc|0ba0|0ce6|0df2)",
            RegexOptions.IgnoreCase);

        readonly bool dualSense;
        int reportLength;

        public SonySource(string path, string pid, int number) : base(path)
        {
            dualSense = pid == "0ce6" || pid == "0df2";
            Name = (dualSense ? "DualSense " : "DS4 ") + number;
            Begin();
        }

        /// <summary>Real Sony pads only: { path, pid }.</summary>
        public static List<string[]> Find()
        {
            List<string[]> found = new List<string[]>();
            foreach (Match m in FindReal(Ids)) found.Add(new[] { m.Result("$_"), m.Groups[1].Value.ToLowerInvariant() });
            return found;
        }

        protected override bool Prepare(IntPtr pre, int len)
        {
            reportLength = len;
            Info = "report " + len;
            return len >= 10;
        }

        protected override bool Decode(IntPtr pre, byte[] data, int n, out PadState s)
        {
            return Mapper.FromSony(dualSense, reportLength, data, n, out s);
        }
    }

    /// <summary>
    /// Xbox and other XInput pads read through their "XINPUT-compatible HID device". Unlike XInput itself this has
    /// no 4-pad limit, and HidHide still lets this tool open the pads while hiding them from the game.
    /// </summary>
    public sealed class XboxSource : HidSource
    {
        static readonly Regex Ids = new Regex(@"vid_045e&pid_[0-9a-f]{4}&ig_", RegexOptions.IgnoreCase);

        struct Field
        {
            public bool Has;
            public ushort Page, Usage;
            public int Min, Max, Bits;
        }

        Field lx, ly, rx, ry, z, rz, brake, accel, hat;
        int maxButtons;

        protected override bool ReportsChangesOnly { get { return true; } }

        public XboxSource(string path, int number) : base(path)
        {
            Name = "Xbox " + number;
            Begin();
        }

        public static List<string> Find()
        {
            List<string> found = new List<string>();
            foreach (Match m in FindReal(Ids)) found.Add(m.Result("$_"));
            return found;
        }

        protected override bool Prepare(IntPtr pre, int len)
        {
            ushort count = 64;
            byte[] caps = new byte[72 * count];
            if (Native.HidP_GetValueCaps(0, caps, ref count, pre) != Native.HidpSuccess) { Info = "no value caps"; return false; }
            StringBuilder info = new StringBuilder("report " + len + ":");
            for (int i = 0; i < count; i++)
            {
                int o = i * 72;
                ushort page = BitConverter.ToUInt16(caps, o);
                bool range = caps[o + 12] != 0;
                int bits = BitConverter.ToUInt16(caps, o + 18);
                int min = BitConverter.ToInt32(caps, o + 40), max = BitConverter.ToInt32(caps, o + 44);
                ushort first = BitConverter.ToUInt16(caps, o + 56);
                ushort lastUsage = range ? BitConverter.ToUInt16(caps, o + 58) : first;
                for (int u = first; u <= lastUsage; u++)
                {
                    Field f = new Field { Has = true, Page = page, Usage = (ushort)u, Min = min, Max = max, Bits = bits };
                    info.Append(' ').Append(page.ToString("X")).Append(':').Append(u.ToString("X"))
                        .Append('[').Append(min).Append("..").Append(max).Append('/').Append(bits).Append(']');
                    if (page == 1 && u == 0x30) lx = f;
                    else if (page == 1 && u == 0x31) ly = f;
                    else if (page == 1 && u == 0x32) z = f;
                    else if (page == 1 && u == 0x33) rx = f;
                    else if (page == 1 && u == 0x34) ry = f;
                    else if (page == 1 && u == 0x35) rz = f;
                    else if (page == 1 && u == 0x39) hat = f;
                    else if (page == 2 && u == 0xC5) brake = f;
                    else if (page == 2 && u == 0xC4) accel = f;
                }
            }
            maxButtons = Native.HidP_MaxUsageListLength(0, 9, pre);
            info.Append(" buttons ").Append(maxButtons);
            Info = info.ToString();
            return lx.Has && ly.Has;
        }

        static byte Get(Field f, IntPtr pre, byte[] data, int n, byte fallback)
        {
            uint v;
            if (!f.Has || Native.HidP_GetUsageValue(0, f.Page, 0, f.Usage, out v, pre, data, n) != Native.HidpSuccess)
                return fallback;
            return Mapper.Scale(v, f.Min, f.Max, f.Bits);
        }

        protected override bool Decode(IntPtr pre, byte[] data, int n, out PadState s)
        {
            s = PadState.Neutral;
            uint probe;
            if (Native.HidP_GetUsageValue(0, lx.Page, 0, lx.Usage, out probe, pre, data, n) != Native.HidpSuccess)
                return false;   // another report ID (battery, etc.)

            byte lt = 0, rt = 0;
            if (z.Has && rz.Has) { lt = Get(z, pre, data, n, 0); rt = Get(rz, pre, data, n, 0); }
            else if (brake.Has || accel.Has) { lt = Get(brake, pre, data, n, 0); rt = Get(accel, pre, data, n, 0); }
            else if (z.Has)
            {
                // Older pads report both triggers on one axis that rests in the middle.
                int v = Get(z, pre, data, n, 128);
                lt = (byte)Math.Min(255, Math.Max(0, (v - 128) * 2));
                rt = (byte)Math.Min(255, Math.Max(0, (128 - v) * 2));
            }

            int h = -1;
            uint hv;
            if (hat.Has && Native.HidP_GetUsageValue(0, hat.Page, 0, hat.Usage, out hv, pre, data, n) == Native.HidpSuccess
                && hv >= hat.Min && hv <= hat.Max && hat.Max - hat.Min == 7)
                h = (int)hv - hat.Min;

            int buttons = 0;
            if (maxButtons > 0)
            {
                ushort[] list = new ushort[maxButtons];
                int count = maxButtons;
                if (Native.HidP_GetUsages(0, 9, 0, list, ref count, pre, data, n) == Native.HidpSuccess)
                    for (int i = 0; i < count; i++)
                        if (list[i] >= 1 && list[i] <= 16) buttons |= 1 << (list[i] - 1);
            }

            s = Mapper.FromHidGamepad(Get(lx, pre, data, n, 128), Get(ly, pre, data, n, 128),
                Get(rx, pre, data, n, 128), Get(ry, pre, data, n, 128), lt, rt, h, buttons);
            return true;
        }
    }

    /// <summary>
    /// Hides real pads through HidHide's own command line. Only what this tool added is recorded, on disk and
    /// before the change is made, so it can be undone even if the tool or Windows crashes.
    /// </summary>
    public sealed class Hider
    {
        static readonly string Cli = Path.Combine(
            Environment.GetEnvironmentVariable("ProgramW6432") ?? @"C:\Program Files",
            @"Nefarius Software Solutions\HidHide\x64\HidHideCLI.exe");
        static readonly string UndoFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "hidhide-undo.txt");

        public static bool Available { get { return File.Exists(Cli); } }

        static string Cmd(string args)
        {
            ProcessStartInfo i = new ProcessStartInfo(Cli, args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            using (Process p = Process.Start(i))
            {
                string o = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0) throw new InvalidOperationException(L.T("فشل أمر HidHide: ", "HidHide command failed: ") + args + "\n" + o);
                return o;
            }
        }

        static bool Has(string text, string value)
        {
            return text.IndexOf("\"" + value + "\"", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static List<string> RealPads()
        {
            List<string> ids = new List<string>();
            string busId = VirtualPads.BusInstanceId;
            foreach (Match m in Regex.Matches(Cmd("--dev-gaming"),
                "\"(?:deviceInstancePath|baseContainerDeviceInstancePath)\"\\s*:\\s*\"([^\"]+)\""))
            {
                string id = m.Groups[1].Value.Replace("\\\\", "\\");
                // Both checks matter: hiding anything but a HID/USB/Bluetooth pad node would be unsafe.
                if (!Regex.IsMatch(id, @"^(HID|USB|BTHENUM|BTHLEDEVICE)\\", RegexOptions.IgnoreCase)) continue;
                if (busId != null && Native.IsUnder(id, busId)) continue;
                if (!ids.Contains(id)) ids.Add(id);
            }
            return ids;
        }

        public static int Hide()
        {
            Restore();
            List<string> pads = RealPads();
            string self = Application.ExecutablePath;
            string hidden = Cmd("--dev-list"), apps = Cmd("--app-list");
            List<string> undo = new List<string>(), todo = new List<string>();

            if (Cmd("--inv-state").Contains("--inv-on"))
                throw new InvalidOperationException(L.T("وضع Inverse مفعّل في HidHide. أوقفه من HidHide ثم حاول مجددًا.", "HidHide is in Inverse mode. Turn it off in HidHide, then try again."));
            if (!Cmd("--cloak-state").Contains("--cloak-on")) { undo.Add("--cloak-off"); todo.Add("--cloak-on"); }
            foreach (string id in pads)
                if (!Has(hidden, id)) { undo.Add("--dev-unhide \"" + id + "\""); todo.Add("--dev-hide \"" + id + "\""); }
            if (!Has(apps, self)) { undo.Add("--app-unreg \"" + self + "\""); todo.Add("--app-reg \"" + self + "\""); }

            File.WriteAllLines(UndoFile, undo.ToArray(), Encoding.UTF8);
            try
            {
                // Reverse order: allow this tool first, hide the pads next, turn hiding on last.
                for (int i = todo.Count - 1; i >= 0; i--) Cmd(todo[i]);
            }
            catch { Restore(); throw; }
            return pads.Count;
        }

        public static void Restore()
        {
            if (!File.Exists(UndoFile)) return;
            List<string> failed = new List<string>();
            foreach (string c in File.ReadAllLines(UndoFile, Encoding.UTF8))
            {
                if (c.Trim().Length == 0) continue;
                try { Cmd(c); } catch (Exception e) { Trace.WriteLine(e); failed.Add(c); }
            }
            if (failed.Count == 0) { File.Delete(UndoFile); return; }
            File.WriteAllLines(UndoFile, failed.ToArray(), Encoding.UTF8);
            throw new InvalidOperationException(L.T("تعذرت إعادة بعض إعدادات HidHide. أغلق نافذة HidHide ثم أعد فتح الأداة.", "Some HidHide settings could not be restored. Close the HidHide window, then reopen Pads8."));
        }
    }

    public sealed class Engine : IDisposable
    {
        public const int MaxPads = 8;
        public readonly List<Source> Sources = new List<Source>();
        public readonly bool[] Connected = new bool[MaxPads];
        public readonly bool[] Active = new bool[MaxPads];
        public volatile string Error;
        VirtualPads pads;
        Thread thread;
        volatile bool stop;

        public void Start()
        {
            try
            {
                // Xbox pads are read through HID, which has no 4-pad limit. XInput is only the fallback.
                int x = 0;
                foreach (string p in XboxSource.Find())
                    if (Sources.Count < MaxPads) Sources.Add(new XboxSource(p, ++x));
                if (x == 0)
                    for (uint i = 0; i < 4; i++) if (XInputSource.Connected(i)) Sources.Add(new XInputSource(i));
                int n = 0;
                foreach (string[] s in SonySource.Find())
                    if (Sources.Count < MaxPads) Sources.Add(new SonySource(s[0], s[1], ++n));
                if (Sources.Count == 0) throw new InvalidOperationException(L.T("لم أجد أي يد. وصّل الأيدي ثم حاول مجددًا.", "No controllers found. Connect your controllers, then try again."));
                pads = new VirtualPads(Sources.Count);
                thread = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
                thread.Start();
            }
            catch { Dispose(); throw; }
        }

        void Run()
        {
            try
            {
                while (!stop)
                {
                    for (int i = 0; i < Sources.Count; i++)
                    {
                        PadState s;
                        Connected[i] = Sources[i].Read(out s);
                        if (!Connected[i]) s = PadState.Neutral;   // a lost pad must not keep a button held
                        Active[i] = s.IsActive;
                        if (!pads.Submit(i, s)) { Error = L.T("توقف الاتصال بالأيدي الوهمية.", "Lost the connection to the virtual controllers."); return; }
                    }
                    Thread.Sleep(2);
                }
            }
            catch (Exception e) { Error = e.Message; }
        }

        public void Dispose()
        {
            stop = true;
            if (thread != null) thread.Join(2000);
            foreach (Source s in Sources) s.Dispose();
            if (pads != null) pads.Dispose();
            pads = null;
        }
    }

    public sealed class MainForm : Form
    {
        readonly Label status = new Label();
        readonly Label[] rows = new Label[Engine.MaxPads];
        readonly Button toggle = new Button();
        readonly Button language = new Button();
        readonly Button theme = new Button();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        Engine engine;

        public MainForm()
        {
            Text = "Pads8";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }   // the icon embedded by build.ps1
            catch (Exception e) { Trace.WriteLine(e); }
            Font = new Font("Segoe UI", 10F);
            ClientSize = new Size(440, 440);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;

            status.SetBounds(16, 12, 330, 66);
            Controls.Add(status);
            // Small switches: language shows the language it switches to, theme shows sun in dark and moon in light.
            language.SetBounds(352, 12, 34, 28);
            language.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            language.Click += delegate { L.Arabic = !L.Arabic; ApplyLanguage(); };
            Controls.Add(language);
            theme.SetBounds(390, 12, 34, 28);
            theme.Font = new Font("Segoe UI Symbol", 11F);
            theme.Click += delegate { Theme.Dark = !Theme.Dark; ApplyTheme(); };
            Controls.Add(theme);
            ToolTip tips = new ToolTip();
            tips.SetToolTip(language, "AR / EN");
            tips.SetToolTip(theme, "Dark / Light");
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = new Label { BorderStyle = BorderStyle.FixedSingle, TextAlign = ContentAlignment.MiddleLeft };
                rows[i].SetBounds(16, 84 + i * 35, 408, 30);
                Controls.Add(rows[i]);
            }
            toggle.SetBounds(16, 376, 408, 48);
            toggle.Click += delegate { if (engine == null) StartAll(); else StopAll(); };
            Controls.Add(toggle);
            timer.Interval = 100;
            timer.Tick += delegate { RefreshRows(); };
            FormClosing += delegate { StopAll(); };
            Load += delegate { Guard(Hider.Restore); };
            ApplyLanguage();
            ApplyTheme();
            timer.Start();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.TitleBar(Handle);   // the handle is recreated when the layout direction changes
        }

        static void Style(Button b)
        {
            b.FlatStyle = FlatStyle.Flat;
            b.BackColor = Theme.Panel;
            b.ForeColor = Theme.Text;
            b.FlatAppearance.BorderColor = Theme.Border;
            b.UseVisualStyleBackColor = false;
        }

        void ApplyTheme()
        {
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            status.ForeColor = Theme.Text;
            foreach (Button b in new[] { toggle, language, theme }) Style(b);
            theme.Text = Theme.Dark ? "☀" : "☾";
            foreach (Label r in rows) r.ForeColor = Theme.Text;
            if (IsHandleCreated) { Theme.TitleBar(Handle); Invalidate(true); }
            RefreshRows();
        }

        void ApplyLanguage()
        {
            RightToLeft = L.Arabic ? RightToLeft.Yes : RightToLeft.No;
            RightToLeftLayout = L.Arabic;
            language.Text = L.Arabic ? "EN" : "AR";
            if (engine == null) ShowStopped(); else ShowRunning();
            RefreshRows();
        }

        void ShowRunning()
        {
            toggle.Text = L.T("إيقاف", "Stop");
            status.Text = L.T("تعمل الآن " + engine.Sources.Count + " أيدٍ. شغّل اللعبة الآن.\n"
                + "لا تغلق هذه النافذة أثناء اللعب.",
                engine.Sources.Count + " controllers running. Start the game now.\n"
                + "Keep this window open while you play.");
        }

        void Guard(Action a)
        {
            try { a(); }
            catch (Exception e)
            {
                MessageBox.Show(this, e.Message, "Pads8", MessageBoxButtons.OK, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button1,
                    L.Arabic ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : 0);
            }
        }

        void ShowStopped()
        {
            toggle.Text = L.T("تشغيل", "Start");
            status.Text = L.T("أغلق اللعبة وبرامج الأيدي، ثم وصّل كل الأيدي واضغط تشغيل.\n"
                + "ستُخفى الأيدي الأصلية مؤقتًا عبر HidHide.",
                "Close the game and other controller apps, connect your controllers, then press Start. "
                + "Real controllers stay hidden while Pads8 runs.");
        }

        static string Blocker()
        {
            foreach (string n in new[] { "Brawlhalla", "DS4Windows", "reWASD", "XboxToPlay" })
            {
                Process[] p = Process.GetProcessesByName(n);
                foreach (Process x in p) x.Dispose();
                if (p.Length > 0) return n;
            }
            return null;
        }

        void StartAll()
        {
            Guard(delegate
            {
                string b = Blocker();
                if (b != null) throw new InvalidOperationException(L.T("أغلق " + b + " أولًا ثم اضغط تشغيل.", "Close " + b + " first, then press Start."));
                if (!Hider.Available) throw new InvalidOperationException(L.T("برنامج HidHide غير موجود. ثبّته ثم حاول مجددًا.", "HidHide is not installed. Install it, then try again."));
                Cursor = Cursors.WaitCursor;
                Engine e = new Engine();
                try
                {
                    Hider.Hide();
                    e.Start();
                    engine = e;
                    ShowRunning();
                }
                catch { e.Dispose(); Hider.Restore(); throw; }
                finally { Cursor = Cursors.Default; }
            });
        }

        void StopAll()
        {
            if (engine != null) { engine.Dispose(); engine = null; }
            Guard(Hider.Restore);
            ShowStopped();
            RefreshRows();
        }

        void RefreshRows()
        {
            Engine e = engine;
            if (e != null && e.Error != null)
            {
                string msg = e.Error;
                StopAll();
                status.Text = msg;
                return;
            }
            for (int i = 0; i < rows.Length; i++)
            {
                bool used = e != null && i < e.Sources.Count;
                string state = !used ? "—" : e.Sources[i].Name + (e.Connected[i] ? "" : L.T(" (غير متصلة)", " (disconnected)"));
                rows[i].Text = " " + L.T("اللاعب", "Player") + " " + (i + 1) + ":  " + state;
                rows[i].BackColor = used && e.Active[i] ? Theme.Active
                    : used && !e.Connected[i] ? Theme.Lost : Theme.Panel;
            }
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            // --en / --ar force the interface language.
            List<string> rest = new List<string>();
            foreach (string a in args)
                if (a == "--en") L.Arabic = false;
                else if (a == "--ar") L.Arabic = true;
                else if (a == "--dark") Theme.Dark = true;
                else if (a == "--light") Theme.Dark = false;
                else rest.Add(a);
            args = rest.ToArray();
            // Test hook: mirrors pads for N seconds without touching HidHide.
            if (args.Length == 2 && args[0] == "--mirror-test")
            {
                using (Engine e = new Engine())
                {
                    try { e.Start(); } catch (Exception) { return 2; }
                    Thread.Sleep(int.Parse(args[1]) * 1000);
                    return e.Error == null ? 0 : 3;
                }
            }
            // Diagnostic hook: writes every source's layout and state once a second to a file, without virtual pads.
            if (args.Length == 3 && args[0] == "--dump")
            {
                List<Source> list = new List<Source>();
                int x = 0, n = 0;
                foreach (string p in XboxSource.Find()) list.Add(new XboxSource(p, ++x));
                foreach (string[] p in SonySource.Find()) list.Add(new SonySource(p[0], p[1], ++n));
                StringBuilder log = new StringBuilder();
                for (int t = 0; t < int.Parse(args[2]); t++)
                {
                    Thread.Sleep(1000);
                    log.AppendLine("t=" + (t + 1));
                    foreach (Source s in list)
                    {
                        PadState st;
                        bool ok = s.Read(out st);
                        HidSource h = s as HidSource;
                        log.AppendLine(string.Format("  {0} ok={1} L={2},{3} R={4},{5} T={6},{7} btn=0x{8:X4}{9}", s.Name, ok,
                            st.LX, st.LY, st.RX, st.RY, st.L2, st.R2, st.Buttons,
                            t == 0 && h != null ? "\n    " + h.Path + "\n    " + h.Info : ""));
                    }
                }
                foreach (Source s in list) s.Dispose();
                File.WriteAllText(args[1], log.ToString(), Encoding.UTF8);
                return 0;
            }
            bool first;
            using (new Mutex(true, "Pads8.SingleInstance", out first))
            {
                if (!first) return 1;
                Application.EnableVisualStyles();
                if (args.Length == 2 && args[0] == "--render")
                {
                    using (MainForm f = new MainForm())
                    using (Bitmap bmp = new Bitmap(f.Width, f.Height))
                    {
                        f.StartPosition = FormStartPosition.Manual;
                        f.Location = new Point(-5000, -5000);
                        f.ShowInTaskbar = false;
                        f.Show();
                        Application.DoEvents();
                        f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                        bmp.Save(args[1]);
                    }
                    return 0;
                }
                Application.Run(new MainForm());
            }
            return 0;
        }
    }
}
