using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace _801CoursewareUploader
{
    internal static class SystemStatus
    {
        public static object Snapshot()
        {
            return new
            {
                display = DisplayInfo(),
                fullscreen = FullscreenInfo(),
                perf = PerfInfo(),
                audio = AudioInfo()
            };
        }

        private static object DisplayInfo()
        {
            int count = 0;
            int logical = 0;
            for (int attempt = 0; attempt < 3 && logical == 0; attempt++)
            {
                try
                {
                    uint pathCount;
                    uint modeCount;
                    int result = GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS,
                        out pathCount, out modeCount);
                    if (result != 0 || pathCount == 0) break;
                    DISPLAYCONFIG_PATH_INFO[] paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
                    DISPLAYCONFIG_MODE_INFO[] modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
                    result = QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref pathCount, paths,
                        ref modeCount, modes, IntPtr.Zero);
                    if (result != 0) continue;
                    HashSet<string> sources = new HashSet<string>();
                    int active = 0;
                    for (uint i = 0; i < pathCount; i++)
                    {
                        DISPLAYCONFIG_PATH_INFO path = paths[i];
                        if ((path.flags & DISPLAYCONFIG_PATH_ACTIVE) == 0) continue;
                        active++;
                        sources.Add(path.sourceInfo.adapterId.HighPart.ToString() + ":" +
                            path.sourceInfo.adapterId.LowPart.ToString() + ":" +
                            path.sourceInfo.id.ToString());
                    }
                    if (active > 0)
                    {
                        count = active;
                        logical = sources.Count;
                    }
                }
                catch
                {
                    break;
                }
            }

            if (count <= 0 || logical <= 0)
            {
                try
                {
                    count = System.Windows.Forms.Screen.AllScreens.Length;
                }
                catch
                {
                    count = 1;
                }
                logical = count;
            }
            if (logical <= 0) logical = 1;
            if (count < logical) count = logical;

            string mode;
            if (logical >= 2) mode = "扩展屏";
            else if (count > logical) mode = "复制屏";
            else mode = "单屏";

            int width = 0;
            int height = 0;
            List<object> screens = new List<object>();
            try
            {
                System.Windows.Forms.Screen[] all = System.Windows.Forms.Screen.AllScreens;
                for (int i = 0; i < all.Length; i++)
                {
                    System.Windows.Forms.Screen screen = all[i];
                    screens.Add(new
                    {
                        width = screen.Bounds.Width,
                        height = screen.Bounds.Height,
                        primary = screen.Primary
                    });
                }
                System.Windows.Forms.Screen primary = System.Windows.Forms.Screen.PrimaryScreen;
                if (primary != null)
                {
                    width = primary.Bounds.Width;
                    height = primary.Bounds.Height;
                }
            }
            catch
            {
            }

            return new
            {
                mode = mode,
                width = width,
                height = height,
                count = count,
                logical = logical,
                screens = screens
            };
        }

        private static object FullscreenInfo()
        {
            try
            {
                IntPtr hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero || IsIconic(hwnd))
                    return InactiveFullscreen();
                StringBuilder buffer = new StringBuilder(256);
                GetClassName(hwnd, buffer, buffer.Capacity);
                string className = buffer.ToString();
                if (className == "Progman" || className == "WorkerW" ||
                    className == "Shell_TrayWnd" ||
                    className == "Windows.UI.Core.CoreWindow")
                    return InactiveFullscreen();
                int style = GetWindowLong(hwnd, GWL_STYLE);
                if ((style & WS_MAXIMIZE) != 0)
                    return InactiveFullscreen();
                RECT rect;
                if (!GetWindowRect(hwnd, out rect))
                    return InactiveFullscreen();
                IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                if (monitor == IntPtr.Zero)
                    return InactiveFullscreen();
                MONITORINFO info = new MONITORINFO();
                info.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (!GetMonitorInfo(monitor, ref info))
                    return InactiveFullscreen();
                RECT screen = info.rcMonitor;
                if (rect.Left > screen.Left || rect.Top > screen.Top ||
                    rect.Right < screen.Right || rect.Bottom < screen.Bottom)
                    return InactiveFullscreen();

                string app = "";
                try
                {
                    uint pid;
                    GetWindowThreadProcessId(hwnd, out pid);
                    if (pid != 0) app = Process.GetProcessById((int)pid).ProcessName;
                }
                catch
                {
                }
                return new { active = true, app = app };
            }
            catch
            {
                return InactiveFullscreen();
            }
        }

        private static object InactiveFullscreen()
        {
            return new { active = false, app = "" };
        }

        private static readonly object perfGate = new object();
        private static ulong lastIdle;
        private static ulong lastKernel;
        private static ulong lastUser;
        private static bool hasLastTimes;

        private static object PerfInfo()
        {
            int cpu = -1;
            try
            {
                lock (perfGate)
                {
                    ulong idle;
                    ulong kernel;
                    ulong user;
                    if (GetSystemTimes(out idle, out kernel, out user))
                    {
                        if (hasLastTimes)
                        {
                            ulong idleDelta = idle - lastIdle;
                            ulong totalDelta = (kernel - lastKernel) + (user - lastUser);
                            if (totalDelta > 0)
                                cpu = (int)Math.Round((double)(totalDelta - idleDelta) * 100.0 / totalDelta);
                        }
                        lastIdle = idle;
                        lastKernel = kernel;
                        lastUser = user;
                        hasLastTimes = true;
                    }
                }
            }
            catch
            {
            }
            if (cpu < 0) cpu = 0;
            if (cpu > 100) cpu = 100;

            int memory = -1;
            try
            {
                MEMORYSTATUSEX status = new MEMORYSTATUSEX();
                status.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (GlobalMemoryStatusEx(ref status))
                    memory = (int)status.dwMemoryLoad;
            }
            catch
            {
            }

            return new { cpu = cpu, memory = memory };
        }

        private static object AudioInfo()
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            IPropertyStore store = null;
            IAudioEndpointVolume volume = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
                int hr = enumerator.GetDefaultAudioEndpoint(EDataFlowRender, ERoleConsole, out device);
                if (hr != 0 || device == null) return null;

                string name = "";
                try
                {
                    hr = device.OpenPropertyStore(STGM_READ, out store);
                    if (hr == 0 && store != null)
                    {
                        PROPERTYKEY key = PKEY_Device_FriendlyName;
                        PROPVARIANT value;
                        hr = store.GetValue(ref key, out value);
                        if (hr == 0)
                        {
                            try
                            {
                                if (value.vt == VT_LPWSTR && value.data != IntPtr.Zero)
                                    name = Marshal.PtrToStringUni(value.data);
                            }
                            finally
                            {
                                PropVariantClear(ref value);
                            }
                        }
                    }
                }
                catch
                {
                }

                bool muted = false;
                int level = -1;
                try
                {
                    Guid iid = IID_IAudioEndpointVolume;
                    object instance;
                    hr = device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out instance);
                    if (hr == 0)
                    {
                        volume = instance as IAudioEndpointVolume;
                        if (volume != null)
                        {
                            bool mute;
                            if (volume.GetMute(out mute) == 0) muted = mute;
                            float scalar;
                            if (volume.GetMasterVolumeLevelScalar(out scalar) == 0)
                                level = (int)Math.Round(scalar * 100f);
                        }
                    }
                }
                catch
                {
                }

                return new { device = name ?? "", muted = muted, volume = level };
            }
            catch
            {
                return null;
            }
            finally
            {
                ReleaseCom(store);
                ReleaseCom(volume);
                ReleaseCom(device);
                ReleaseCom(enumerator);
            }
        }

        private static void ReleaseCom(object instance)
        {
            if (instance == null) return;
            try { Marshal.ReleaseComObject(instance); }
            catch { }
        }

        private const uint QDC_ONLY_ACTIVE_PATHS = 2;
        private const uint DISPLAYCONFIG_PATH_ACTIVE = 1;
        private const int MONITOR_DEFAULTTONEAREST = 2;
        private const int GWL_STYLE = -16;
        private const int WS_MAXIMIZE = 0x01000000;
        private const int EDataFlowRender = 0;
        private const int ERoleConsole = 0;
        private const int STGM_READ = 0;
        private const int CLSCTX_ALL = 23;
        private const short VT_LPWSTR = 31;

        private static readonly Guid IID_IAudioEndpointVolume =
            new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");

        private static readonly PROPERTYKEY PKEY_Device_FriendlyName = new PROPERTYKEY
        {
            fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"),
            pid = 14
        };

        [StructLayout(LayoutKind.Sequential)]
        private struct LUID
        {
            public uint LowPart;
            public int HighPart;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_PATH_SOURCE_INFO
        {
            public LUID adapterId;
            public uint id;
            public uint modeInfoIdx;
            public uint statusFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_RATIONAL
        {
            public uint Numerator;
            public uint Denominator;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_PATH_TARGET_INFO
        {
            public LUID adapterId;
            public uint id;
            public uint modeInfoIdx;
            public uint outputTechnology;
            public uint rotation;
            public uint scaling;
            public DISPLAYCONFIG_RATIONAL refreshRate;
            public uint scanLineOrdering;
            public int targetAvailable;
            public uint statusFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_PATH_INFO
        {
            public DISPLAYCONFIG_PATH_SOURCE_INFO sourceInfo;
            public DISPLAYCONFIG_PATH_TARGET_INFO targetInfo;
            public uint flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_MODE_INFO
        {
            public uint infoType;
            public uint id;
            public LUID adapterId;
            public ulong union0;
            public ulong union1;
            public ulong union2;
            public ulong union3;
            public ulong union4;
            public ulong union5;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROPERTYKEY
        {
            public Guid fmtid;
            public int pid;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct PROPVARIANT
        {
            [FieldOffset(0)] public short vt;
            [FieldOffset(8)] public IntPtr data;
            [FieldOffset(8)] public long dataValue;
            [FieldOffset(16)] public long padding;
        }

        [DllImport("user32.dll")]
        private static extern int GetDisplayConfigBufferSizes(uint flags,
            out uint numPathArrayElements, out uint numModeInfoArrayElements);

        [DllImport("user32.dll")]
        private static extern int QueryDisplayConfig(uint flags,
            ref uint numPathArrayElements, [Out] DISPLAYCONFIG_PATH_INFO[] pathArray,
            ref uint numModeInfoArrayElements, [Out] DISPLAYCONFIG_MODE_INFO[] modeInfoArray,
            IntPtr currentTopologyId);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hwnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int maxCount);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

        [DllImport("kernel32.dll")]
        private static extern bool GetSystemTimes(out ulong idleTime, out ulong kernelTime,
            out ulong userTime);

        [DllImport("kernel32.dll")]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX status);

        [DllImport("ole32.dll")]
        private static extern int PropVariantClear(ref PROPVARIANT value);

        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorComObject
        {
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig]
            int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);

            [PreserveSig]
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        private interface IMMDevice
        {
            [PreserveSig]
            int Activate(ref Guid iid, int clsCtx, IntPtr activationParams,
                [MarshalAs(UnmanagedType.IUnknown)] out object instance);

            [PreserveSig]
            int OpenPropertyStore(int access, out IPropertyStore properties);

            [PreserveSig]
            int GetId(out IntPtr id);

            [PreserveSig]
            int GetState(out int state);
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
        private interface IPropertyStore
        {
            [PreserveSig]
            int GetCount(out int count);

            [PreserveSig]
            int GetAt(int index, out PROPERTYKEY key);

            [PreserveSig]
            int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);

            [PreserveSig]
            int SetValue(ref PROPERTYKEY key, ref PROPVARIANT value);

            [PreserveSig]
            int Commit();
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
        private interface IAudioEndpointVolume
        {
            [PreserveSig]
            int RegisterControlChangeNotify(IntPtr notify);

            [PreserveSig]
            int UnregisterControlChangeNotify(IntPtr notify);

            [PreserveSig]
            int GetChannelCount(out int count);

            [PreserveSig]
            int SetMasterVolumeLevel(float level, Guid eventContext);

            [PreserveSig]
            int SetMasterVolumeLevelScalar(float level, Guid eventContext);

            [PreserveSig]
            int GetMasterVolumeLevel(out float level);

            [PreserveSig]
            int GetMasterVolumeLevelScalar(out float level);

            [PreserveSig]
            int SetChannelVolumeLevel(uint channel, float level, Guid eventContext);

            [PreserveSig]
            int SetChannelVolumeLevelScalar(uint channel, float level, Guid eventContext);

            [PreserveSig]
            int GetChannelVolumeLevel(uint channel, out float level);

            [PreserveSig]
            int GetChannelVolumeLevelScalar(uint channel, out float level);

            [PreserveSig]
            int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, Guid eventContext);

            [PreserveSig]
            int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }
    }
}
