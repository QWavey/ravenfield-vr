using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using RavenfieldVR.Core;
using UnityEngine;

namespace RavenfieldVR.Local
{
    /// <summary>One keyboard or mouse as Windows' Raw Input tells it apart from the others.</summary>
    internal sealed class RawDevice
    {
        public IntPtr Handle;
        public bool IsMouse;
        /// <summary>The order it was first heard in among its kind (0: the first keyboard / mouse).</summary>
        public int Order;
        public float LastActive;
        public readonly bool[] Keys = new bool[256];
        public bool Left, Right, Middle, X1, X2;
        public Vector2 Delta; // (mouse movement since the frame's read; taken by Consume)
        public int Wheel;
        /// <summary>Running totals of the mouse's counts (a copy of the game turns by the change since it last read, SplitGames).</summary>
        public float TotalX, TotalY;

        public Vector2 ConsumeDelta()
        {
            lock (RawInput.Gate)
            {
                Vector2 d = Delta;
                Delta = Vector2.zero;
                return d;
            }
        }
    }

    /// <summary>
    /// Every keyboard and mouse apart, through Windows' Raw Input on the game's window: the game itself sees them merged into one, so two
    /// players at one PC could not each have their own (the user, 2026-11-14: "2 keyboard and mouse then needed"). Started only when a
    /// splitscreen player plays with keyboard and mouse. <see cref="BlockLegacy"/> keeps the merged keyboard and mouse away from the game
    /// (its own player is then fed from <see cref="FlatPlayerInput"/>), so one player's keys never move the other.
    /// </summary>
    internal static class RawInput
    {
        private const int WM_INPUT = 0x00FF, GWLP_WNDPROC = -4, RID_INPUT = 0x10000003, RIM_TYPEMOUSE = 0, RIM_TYPEKEYBOARD = 1;
        private const uint RIDEV_INPUTSINK = 0x00000100, RIDEV_NOLEGACY = 0x00000030, RIDEV_REMOVE = 0x00000001, RIDEV_DEVNOTIFY = 0x00002000;
        private const int WM_INPUT_DEVICE_CHANGE = 0x00FE, GIDC_REMOVAL = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct RAWINPUTDEVICE
        {
            public ushort UsagePage, Usage;
            public uint Flags;
            public IntPtr Target;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RAWINPUTHEADER
        {
            public uint Type, Size;
            public IntPtr Device, WParam;
        }

        private delegate IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);

        [DllImport("user32.dll")]
        private static extern uint GetRawInputData(IntPtr rawInput, uint command, IntPtr data, ref uint size, uint headerSize);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value);

        [DllImport("user32.dll", EntryPoint = "CallWindowProcW")]
        private static extern IntPtr CallWindowProc(IntPtr previous, IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder name, int size);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetRegisteredRawInputDevices([Out] RAWINPUTDEVICE[] devices, ref uint count, uint size);

        [DllImport("user32.dll", EntryPoint = "DefWindowProcW")]
        private static extern IntPtr DefWindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        /// <summary>The mouse and keyboard as the game (Unity) had them registered before (Unity reads its mouse through Raw Input too), put back on Stop.</summary>
        private static RAWINPUTDEVICE? _hadMouse, _hadKeyboard;

        private static IntPtr _window, _previous;
        private static WndProc _hook; // (kept alive: the window calls it)
        private static bool _blocking, _failed;
        private static bool _installed;
        private static readonly Dictionary<IntPtr, RawDevice> Devices = new Dictionary<IntPtr, RawDevice>();
        private static int _keyboards, _mice;
        private static IntPtr _buffer = IntPtr.Zero;
        private static uint _bufferSize;

        public static bool Started => _installed;

        /// <summary>Check: WM_INPUT messages the window had, and how many could not be read (with the last reason).</summary>
        internal static int Messages, Errors;
        internal static string LastError;
        /// <summary>The thread the window's messages come on, against Unity's (its window may have a thread of its own).</summary>
        internal static int ProcThread, MainThread;

        internal static readonly object Gate = new object();

        /// <summary>The n-th keyboard or mouse heard (0: the first), or null.</summary>
        public static RawDevice Nth(bool mouse, int n)
        {
            lock (Gate)
            {
                foreach (RawDevice d in Devices.Values)
                {
                    if (d.IsMouse == mouse && d.Order == n)
                    {
                        return d;
                    }
                }
            }
            return null;
        }

        public static int Count(bool mouse) => mouse ? _mice : _keyboards;

        /// <summary>Check: a key held on any keyboard heard.</summary>
        internal static bool AnyKeyHeld(int vk)
        {
            lock (Gate)
            {
                foreach (RawDevice d in Devices.Values)
                {
                    if (!d.IsMouse && d.Keys[vk])
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        [StructLayout(LayoutKind.Explicit, Size = 40)]
        private struct KeyInput
        {
            [FieldOffset(0)] public int Type;
            [FieldOffset(8)] public ushort VKey;
            [FieldOffset(12)] public uint Flags;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint count, KeyInput[] inputs, int size);

        /// <summary>Check: a key pressed or let go through Windows (F13, which nothing uses), as a keyboard would send it.</summary>
        internal static bool SendKey(ushort vk, bool down)
        {
            var i = new[] { new KeyInput { Type = 1, VKey = vk, Flags = down ? 0u : 2u } };
            return SendInput(1, i, Marshal.SizeOf(typeof(KeyInput))) == 1;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        /// <summary>
        /// Check: the game's window is the one in front. Windows gives raw keys to a window behind only when the one in front has not asked
        /// for them itself (a browser or chat app in front kept the check's key, 2026-11-14), so the key test means something only then.
        /// </summary>
        internal static bool InFront => _installed && GetForegroundWindow() == _window;

        /// <summary>Check: the window Raw Input listens on (zero: none found).</summary>
        internal static IntPtr Window => _installed ? _window : IntPtr.Zero;

        public static void Start()
        {
            if (_installed || _failed)
            {
                return; // (tried once: not every frame)
            }
            try
            {
                _window = GameWindow();
                if (_window == IntPtr.Zero)
                {
                    throw new InvalidOperationException("no game window");
                }
                MainThread = System.Threading.Thread.CurrentThread.ManagedThreadId;
                RememberUnitysOwn();
                ClearHeld();
                _hook = _hook ?? Proc; // (kept for good once made: the window may still call it after a restore that did not take)
                _previous = SetWindowLongPtr(_window, GWLP_WNDPROC, Marshal.GetFunctionPointerForDelegate(_hook));
                if (_previous == IntPtr.Zero)
                {
                    throw new InvalidOperationException("the window's procedure could not be replaced");
                }
                _installed = true;
                if (!Register(0))
                {
                    Log.Warn("Splitscreen: Raw Input registration failed (error " + Marshal.GetLastWin32Error() + "): keyboards and mice not told apart.");
                }
                else
                {
                    Log.Info("Splitscreen: keyboards and mice told apart (Raw Input on the game's window).");
                }
            }
            catch (Exception e)
            {
                _failed = true;
                Log.Warn("Splitscreen: keyboards and mice could not be told apart: " + e.Message);
            }
        }

        /// <summary>
        /// The merged keyboard and mouse kept from the game (Windows sends it none), or given back. On while a splitscreen player plays with
        /// a keyboard and mouse: else that player's keys moved the game's own player too.
        /// </summary>
        public static void BlockLegacy(bool block)
        {
            if (!_installed || block == _blocking)
            {
                return;
            }
            _blocking = block;
            Register(block ? RIDEV_NOLEGACY : 0);
            Log.Info(block ? "Splitscreen: the merged keyboard and mouse kept from the game (each player has their own)." : "Splitscreen: the keyboard and mouse back to the game.");
        }

        private static bool Register(uint extra)
        {
            var devices = new[]
            {
                new RAWINPUTDEVICE { UsagePage = 1, Usage = 2, Flags = RIDEV_INPUTSINK | RIDEV_DEVNOTIFY | extra, Target = _window },
                new RAWINPUTDEVICE { UsagePage = 1, Usage = 6, Flags = RIDEV_INPUTSINK | RIDEV_DEVNOTIFY | extra, Target = _window },
            };
            return RegisterRawInputDevices(devices, 2, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
        }

        /// <summary>Every key and button let go and movement dropped: a let-go not heard while stopped kept a soldier walking or firing.</summary>
        private static void ClearHeld()
        {
            lock (Gate)
            {
                foreach (RawDevice d in Devices.Values)
                {
                    Array.Clear(d.Keys, 0, d.Keys.Length);
                    d.Left = d.Right = d.Middle = d.X1 = d.X2 = false;
                    d.Delta = Vector2.zero;
                }
            }
        }

        /// <summary>Every key and button let go (no game window in front: their release is not told), the mice where they are.</summary>
        public static void LetGo() => ClearHeld();

        public static void Stop()
        {
            if (!_installed)
            {
                return;
            }
            // The window's own procedure back first, on its own: after the devices' registration threw, it still pointed here, and the next
            // start took this one for the original and called itself (raw input scout, 2026-11-25).
            try
            {
                SetWindowLongPtr(_window, GWLP_WNDPROC, _previous);
            }
            catch (Exception)
            {
            }
            try
            {
                BlockLegacy(false);
                // Unity's own registration back as it was (taking it away left the game's mouse look dead), else ours removed.
                var devices = new[]
                {
                    _hadMouse ?? new RAWINPUTDEVICE { UsagePage = 1, Usage = 2, Flags = RIDEV_REMOVE, Target = IntPtr.Zero },
                    _hadKeyboard ?? new RAWINPUTDEVICE { UsagePage = 1, Usage = 6, Flags = RIDEV_REMOVE, Target = IntPtr.Zero },
                };
                RegisterRawInputDevices(devices, 2, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
            }
            catch (Exception)
            {
            }
            _installed = false;
            _failed = false; // (a new session tries again)
            ClearHeld();
            // (The devices forgotten: one unplugged between sessions kept its number, and the one plugged in after it got none a player read;
            // split scout, 2026-12-01.)
            lock (Gate) // (the window procedure reads them on its own thread under this lock; split scout)
            {
                Devices.Clear();
                FreeOrders.Clear();
                _keyboards = _mice = 0;
            }
        }

        /// <summary>
        /// The game's own window: the Unity player's window of this process (Process.MainWindowHandle came back empty for it in the
        /// check, 2026-11-14: "no game window"), else the main window, else the active one.
        /// </summary>
        internal static IntPtr GameWindow()
        {
            uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            IntPtr found = IntPtr.Zero, anyVisible = IntPtr.Zero;
            var name = new System.Text.StringBuilder(64);
            EnumWindows((h, _) =>
            {
                GetWindowThreadProcessId(h, out uint pid);
                if (pid != me)
                {
                    return true;
                }
                name.Length = 0;
                GetClassName(h, name, name.Capacity);
                if (name.ToString() == "UnityWndClass")
                {
                    found = h;
                    return false;
                }
                if (anyVisible == IntPtr.Zero && IsWindowVisible(h))
                {
                    anyVisible = h;
                }
                return true;
            }, IntPtr.Zero);
            if (found != IntPtr.Zero)
            {
                return found;
            }
            IntPtr main = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
            return main != IntPtr.Zero ? main : anyVisible != IntPtr.Zero ? anyVisible : GetActiveWindow();
        }

        private static void RememberUnitysOwn()
        {
            _hadMouse = _hadKeyboard = null;
            uint size = (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)), count = 0;
            GetRegisteredRawInputDevices(null, ref count, size);
            if (count == 0)
            {
                return;
            }
            var had = new RAWINPUTDEVICE[count];
            if (GetRegisteredRawInputDevices(had, ref count, size) == uint.MaxValue)
            {
                return;
            }
            foreach (RAWINPUTDEVICE d in had)
            {
                if (d.UsagePage == 1 && d.Usage == 2)
                {
                    _hadMouse = d;
                }
                else if (d.UsagePage == 1 && d.Usage == 6)
                {
                    _hadKeyboard = d;
                }
            }
        }

        private static IntPtr Proc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            if (msg == WM_INPUT_DEVICE_CHANGE && wParam.ToInt64() == GIDC_REMOVAL)
            {
                try
                {
                    lock (Gate)
                    {
                        Unplugged(lParam);
                    }
                }
                catch (Exception e)
                {
                    Errors++;
                    LastError = e.GetType().Name + ": " + e.Message;
                }
            }
            if (msg == WM_INPUT)
            {
                Messages++;
                ProcThread = System.Threading.Thread.CurrentThread.ManagedThreadId;
                try
                {
                    lock (Gate)
                    {
                        Read(lParam);
                    }
                }
                catch (Exception e)
                {
                    // (never thrown back into the window's message loop)
                    Errors++;
                    LastError = e.GetType().Name + ": " + e.Message;
                }
                if (_blocking)
                {
                    // Kept from Unity too: it reads its mouse look from Raw Input, all mice merged, so the second player's mouse turned the
                    // game's own player (that one is answered from FlatPlayerInput instead).
                    return DefWindowProc(hWnd, msg, wParam, lParam);
                }
            }
            return CallWindowProc(_previous, hWnd, msg, wParam, lParam);
        }

        /// <summary>The numbers of keyboards and mice unplugged (a device plugged in after takes the lowest one: its player's again).</summary>
        private static readonly List<(bool mouse, int order)> FreeOrders = new List<(bool, int)>();

        private static int FreeOrder(bool mouse)
        {
            int best = -1;
            for (int i = 0; i < FreeOrders.Count; i++)
            {
                if (FreeOrders[i].mouse == mouse && (best < 0 || FreeOrders[i].order < FreeOrders[best].order))
                {
                    best = i;
                }
            }
            if (best < 0)
            {
                return mouse ? _mice++ : _keyboards++;
            }
            int order = FreeOrders[best].order;
            FreeOrders.RemoveAt(best);
            return order;
        }

        /// <summary>
        /// A keyboard or mouse unplugged: forgotten with whatever it held, and its number kept for the next one plugged in. Kept, a key held as it
        /// was pulled walked its player on for good, and the one plugged back in (a new handle) got a number no player reads (split scout,
        /// 2026-12-02). Under <see cref="Gate"/>.
        /// </summary>
        private static void Unplugged(IntPtr device)
        {
            if (Devices.TryGetValue(device, out RawDevice d))
            {
                Devices.Remove(device);
                FreeOrders.Add((d.IsMouse, d.Order));
                Array.Clear(d.Keys, 0, d.Keys.Length); // (and let go, for a reader that still has it)
                d.Left = d.Right = d.Middle = d.X1 = d.X2 = false;
                d.Delta = Vector2.zero;
            }
        }

        private static void Read(IntPtr handle)
        {
            uint header = (uint)Marshal.SizeOf(typeof(RAWINPUTHEADER));
            uint size = 0;
            GetRawInputData(handle, RID_INPUT, IntPtr.Zero, ref size, header);
            if (size == 0)
            {
                return;
            }
            if (size > _bufferSize)
            {
                if (_buffer != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(_buffer);
                }
                _buffer = Marshal.AllocHGlobal((int)size);
                _bufferSize = size;
            }
            if (GetRawInputData(handle, RID_INPUT, _buffer, ref size, header) != size)
            {
                return;
            }
            // (Read field by field, no structure boxed: a gaming mouse sends a thousand of these a second. RAWINPUTHEADER: Type, Size,
            // then the device handle at 8; the body after the header.)
            int type = Marshal.ReadInt32(_buffer, 0);
            IntPtr device = Marshal.ReadIntPtr(_buffer, 8);
            int body = (int)header;
            bool mouse = type == RIM_TYPEMOUSE;
            if (!mouse && type != RIM_TYPEKEYBOARD)
            {
                return;
            }
            if (mouse)
            {
                // RAWMOUSE: usFlags at 0, usButtonFlags at 4, usButtonData at 6, lLastX at 12, lLastY at 16.
                Apply(device, true, (ushort)Marshal.ReadInt16(_buffer, body), (ushort)Marshal.ReadInt16(_buffer, body + 4), Marshal.ReadInt16(_buffer, body + 6),
                      Marshal.ReadInt32(_buffer, body + 12), Marshal.ReadInt32(_buffer, body + 16), 0);
            }
            else
            {
                // RAWKEYBOARD: MakeCode at 0, Flags at 2, Reserved at 4, VKey at 6.
                Apply(device, false, (ushort)Marshal.ReadInt16(_buffer, body + 2), 0, 0, 0, 0, (ushort)Marshal.ReadInt16(_buffer, body + 6));
            }
        }

        /// <summary>
        /// A copy of the game in front gives its events to the host (SplitGames): Windows gives raw keys to the window in front only, and
        /// the host tells every keyboard and mouse apart for all the players. Set on a copy; called for each event read on its window.
        /// </summary>
        internal static Action<long, bool, ushort, ushort, short, int, int, ushort> Forward;

        /// <summary>An event from another copy of the game (SplitGames), taken as if it came on this window.</summary>
        internal static void Inject(long device, bool mouse, ushort flags, ushort buttons, short data, int x, int y, ushort vkey)
        {
            lock (Gate)
            {
                Apply(new IntPtr(device), mouse, flags, buttons, data, x, y, vkey);
            }
        }

        private static void Apply(IntPtr device, bool mouse, ushort flags, ushort buttonFlags, short buttonData, int x, int y, ushort vkey)
        {
            if (Forward != null && InFront)
            {
                try
                {
                    Forward(device.ToInt64(), mouse, flags, buttonFlags, buttonData, x, y, vkey);
                }
                catch (Exception)
                {
                }
            }
            if (!Devices.TryGetValue(device, out RawDevice d))
            {
                d = new RawDevice { Handle = device, IsMouse = mouse, Order = FreeOrder(mouse) };
                Devices[device] = d;
            }
            d.LastActive = Environment.TickCount / 1000f; // (not Unity's clock: the window's messages may come on a thread of their own)
            if (mouse)
            {
                if ((flags & 1) == 0) // (relative movement, not an absolute position)
                {
                    d.TotalX += x;
                    d.TotalY += y;
                    if (_blocking)
                    {
                        d.Delta += new Vector2(x, y); // (only while playing, else a menu's movement landed as one turn)
                    }
                }
                ushort b = buttonFlags;
                if ((b & 0x0001) != 0) d.Left = true;
                if ((b & 0x0002) != 0) d.Left = false;
                if ((b & 0x0004) != 0) d.Right = true;
                if ((b & 0x0008) != 0) d.Right = false;
                if ((b & 0x0010) != 0) d.Middle = true;
                if ((b & 0x0020) != 0) d.Middle = false;
                if ((b & 0x0040) != 0) d.X1 = true;
                if ((b & 0x0080) != 0) d.X1 = false;
                if ((b & 0x0100) != 0) d.X2 = true;
                if ((b & 0x0200) != 0) d.X2 = false;
                if ((b & 0x0400) != 0) d.Wheel += buttonData;
            }
            else if (vkey < 256)
            {
                bool down = (flags & 1) == 0; // (RI_KEY_BREAK: let go)
                d.Keys[vkey] = down;
                // The left and right Shift, Ctrl and Alt as the plain ones too (the game's bindings name LeftShift and LeftControl; some
                // keyboards tell the sided keys: Sprint and Crouch would never be held; input scout, 2026-11-14).
                // (Either side still down keeps the plain one down: one of two held Shifts let go dropped Sprint; raw input scout, 2026-11-25.)
                if (vkey == 0xA0 || vkey == 0xA1) d.Keys[0x10] = d.Keys[0xA0] || d.Keys[0xA1];
                if (vkey == 0xA2 || vkey == 0xA3) d.Keys[0x11] = d.Keys[0xA2] || d.Keys[0xA3];
                if (vkey == 0xA4 || vkey == 0xA5) d.Keys[0x12] = d.Keys[0xA4] || d.Keys[0xA5];
            }
        }
    }
}
