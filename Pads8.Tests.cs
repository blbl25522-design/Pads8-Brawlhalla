// Mapping tests. Built by build.ps1 together with Pads8.cs; needs no controllers.
using System;

namespace Pads8
{
    static class Tests
    {
        static int failed, passed;

        static void Eq(string name, int expected, int actual)
        {
            if (expected == actual) { passed++; return; }
            failed++;
            Console.WriteLine("FAIL " + name + ": expected " + expected + ", got " + actual);
        }

        static void Sony(string name, bool ds, int len, byte id, int stick, int buttons, int triggers)
        {
            byte[] r = new byte[len];
            r[0] = id;
            r[stick] = 10; r[stick + 1] = 20; r[stick + 2] = 30; r[stick + 3] = 40;
            r[triggers] = 50; r[triggers + 1] = 60;
            r[buttons] = 0x22;      // hat right + cross
            r[buttons + 1] = 0x21;  // L1 + options
            r[buttons + 2] = 0xFD;  // PS bit plus counter bits that must be dropped
            PadState s;
            Eq(name + " ok", 1, Mapper.FromSony(ds, len, r, len, out s) ? 1 : 0);
            Eq(name + " LX", 10, s.LX); Eq(name + " LY", 20, s.LY);
            Eq(name + " RX", 30, s.RX); Eq(name + " RY", 40, s.RY);
            Eq(name + " L2", 50, s.L2); Eq(name + " R2", 60, s.R2);
            Eq(name + " buttons", 0x2122, s.Buttons); Eq(name + " special", 1, s.Special);
        }

        static int Main()
        {
            PadState s = Mapper.FromXInput(0, 0, 0, 0, 0, 0, 0);
            Eq("neutral LX", 128, s.LX); Eq("neutral buttons", 8, s.Buttons);
            Eq("neutral active", 0, s.IsActive ? 1 : 0);

            s = Mapper.FromXInput(0, 0, 255, short.MinValue, short.MaxValue, short.MaxValue, short.MinValue);
            Eq("left", 0, s.LX); Eq("up is 0", 0, s.LY); Eq("right", 255, s.RX); Eq("down is 255", 255, s.RY);
            Eq("RT", 0x808, s.Buttons); Eq("RT analog", 255, s.R2);

            int[,] map = { { 0x1000, 0x20 }, { 0x2000, 0x40 }, { 0x4000, 0x10 }, { 0x8000, 0x80 }, { 0x100, 0x100 },
                { 0x200, 0x200 }, { 0x20, 0x1000 }, { 0x10, 0x2000 }, { 0x40, 0x4000 }, { 0x80, 0x8000 } };
            for (int i = 0; i < map.GetLength(0); i++)
                Eq("button " + map[i, 0].ToString("X"), map[i, 1] | 8,
                    Mapper.FromXInput((ushort)map[i, 0], 0, 0, 0, 0, 0, 0).Buttons);

            int[,] hats = { { 1, 0 }, { 9, 1 }, { 8, 2 }, { 10, 3 }, { 2, 4 }, { 6, 5 }, { 4, 6 }, { 5, 7 }, { 3, 8 }, { 12, 8 } };
            for (int i = 0; i < hats.GetLength(0); i++)
                Eq("hat " + hats[i, 0], hats[i, 1], Mapper.FromXInput((ushort)hats[i, 0], 0, 0, 0, 0, 0, 0).Buttons & 15);

            Sony("DS4 USB", false, 64, 0x01, 1, 5, 8);
            Sony("DS4 BT simple", false, 547, 0x01, 1, 5, 8);
            Sony("DS4 BT full", false, 547, 0x11, 3, 7, 10);
            Sony("DualSense USB", true, 64, 0x01, 1, 8, 5);
            Sony("DualSense BT simple", true, 78, 0x01, 1, 5, 8);
            Sony("DualSense BT full", true, 78, 0x31, 2, 9, 6);
            Eq("unknown report rejected", 0, Mapper.FromSony(false, 64, new byte[64], 64, out s) ? 1 : 0);
            Eq("short report rejected", 0, Mapper.FromSony(false, 64, new byte[] { 1, 2 }, 2, out s) ? 1 : 0);

            // Xbox pads read through HID.
            s = Mapper.FromHidGamepad(128, 128, 128, 128, 0, 0, -1, 0);
            Eq("hid neutral buttons", 8, s.Buttons); Eq("hid neutral active", 0, s.IsActive ? 1 : 0);
            int[] hidBits = { 0x20, 0x40, 0x10, 0x80, 0x100, 0x200, 0x1000, 0x2000, 0x4000, 0x8000 };
            for (int i = 0; i < hidBits.Length; i++)
                Eq("hid button " + (i + 1), hidBits[i] | 8, Mapper.FromHidGamepad(128, 128, 128, 128, 0, 0, -1, 1 << i).Buttons);
            Eq("hid button 11 ignored", 8, Mapper.FromHidGamepad(128, 128, 128, 128, 0, 0, -1, 1 << 10).Buttons);
            for (int h = 0; h < 8; h++)
                Eq("hid hat " + h, h, Mapper.FromHidGamepad(128, 128, 128, 128, 0, 0, h, 0).Buttons & 15);
            Eq("hid hat 8 is neutral", 8, Mapper.FromHidGamepad(128, 128, 128, 128, 0, 0, 8, 0).Buttons & 15);
            s = Mapper.FromHidGamepad(0, 255, 10, 20, 200, 31, -1, 0);
            Eq("hid LX", 0, s.LX); Eq("hid LY", 255, s.LY); Eq("hid RX", 10, s.RX); Eq("hid RY", 20, s.RY);
            Eq("hid triggers", 0xC08, s.Buttons); Eq("hid L2", 200, s.L2); Eq("hid R2", 31, s.R2);
            Eq("hid stick active", 1, s.IsActive ? 1 : 0);

            Eq("scale 16-bit min", 0, Mapper.Scale(0, 0, 65535, 16));
            Eq("scale 16-bit mid", 127, Mapper.Scale(32768, 0, 65535, 16));
            Eq("scale 16-bit max", 255, Mapper.Scale(65535, 0, 65535, 16));
            Eq("scale 10-bit trigger", 255, Mapper.Scale(1023, 0, 1023, 10));
            Eq("scale signed negative", 0, Mapper.Scale(0x8000, -32768, 32767, 16));
            Eq("scale signed zero", 127, Mapper.Scale(0, -32768, 32767, 16));
            Eq("scale bad range uses bits", 255, Mapper.Scale(65535, 0, -1, 16));
            Eq("scale above max clamps", 255, Mapper.Scale(2000, 0, 1023, 16));

            Console.WriteLine(passed + " passed, " + failed + " failed");
            return failed == 0 ? 0 : 1;
        }
    }
}
