using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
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
                audio = AudioInfo(),
                network = NetworkInfo()
            };
        }

        public static object NetworkInfo()
        {
            List<object> adapters = new List<object>();
            try
            {
                NetworkInterface[] interfaces = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < interfaces.Length; i++)
                {
                    NetworkInterface ni = interfaces[i];
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    IPInterfaceProperties properties;
                    try
                    {
                        properties = ni.GetIPProperties();
                    }
                    catch
                    {
                        continue;
                    }

                    string ipv4 = "";
                    string mask = "";
                    foreach (UnicastIPAddressInformation address in properties.UnicastAddresses)
                    {
                        if (address.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string text = address.Address.ToString();
                        if (text.StartsWith("169.254.")) continue;
                        ipv4 = text;
                        try
                        {
                            if (address.IPv4Mask != null) mask = address.IPv4Mask.ToString();
                        }
                        catch
                        {
                        }
                        break;
                    }
                    if (ipv4.Length == 0) continue;

                    string gateway = "";
                    foreach (GatewayIPAddressInformation entry in properties.GatewayAddresses)
                    {
                        if (entry.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        gateway = entry.Address.ToString();
                        break;
                    }

                    List<string> dns = new List<string>();
                    foreach (IPAddress address in properties.DnsAddresses)
                    {
                        if (address.AddressFamily != AddressFamily.InterNetwork) continue;
                        dns.Add(address.ToString());
                    }

                    string mac = "";
                    try
                    {
                        byte[] bytes = ni.GetPhysicalAddress().GetAddressBytes();
                        if (bytes.Length > 0)
                        {
                            string[] parts = new string[bytes.Length];
                            for (int j = 0; j < bytes.Length; j++) parts[j] = bytes[j].ToString("X2");
                            mac = string.Join("-", parts);
                        }
                    }
                    catch
                    {
                    }

                    string type = "其他";
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) type = "无线";
                    else if (ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.FastEthernetT ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.FastEthernetFx)
                        type = "有线";

                    string speed = "";
                    try
                    {
                        long bps = ni.Speed;
                        if (bps >= 1000000000) speed = (bps / 1000000000.0).ToString("0.#") + " Gbps";
                        else if (bps > 0) speed = (bps / 1000000.0).ToString("0") + " Mbps";
                    }
                    catch
                    {
                    }

                    adapters.Add(new
                    {
                        name = ni.Name,
                        description = ni.Description,
                        type = type,
                        ipv4 = ipv4,
                        mask = mask,
                        gateway = gateway,
                        mac = mac,
                        dns = string.Join(", ", dns.ToArray()),
                        dhcp = properties.DhcpServerAddresses.Count > 0,
                        speed = speed
                    });
                }
            }
            catch
            {
            }
            return adapters;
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
            try
            {
                enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
                if (enumerator.GetDefaultAudioEndpoint(EDataFlowRender, ERoleConsole, out device) != 0 ||
                    device == null) return null;
                string name = FriendlyName(device);
                bool muted;
                int level;
                AudioLevels(out muted, out level);
                return new { device = name ?? "", muted = muted, volume = level };
            }
            catch
            {
                return null;
            }
            finally
            {
                ReleaseCom(device);
                ReleaseCom(enumerator);
            }
        }

        public static object AudioControl()
        {
            List<object> devices = new List<object>();
            string defaultId = "";
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            IMMDeviceCollection collection = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
                if (enumerator.GetDefaultAudioEndpoint(EDataFlowRender, ERoleConsole, out device) == 0 &&
                    device != null)
                {
                    defaultId = DeviceId(device);
                }
                if (enumerator.EnumAudioEndpoints(EDataFlowRender, DEVICE_STATE_ACTIVE, out collection) == 0 &&
                    collection != null)
                {
                    uint count;
                    if (collection.GetCount(out count) == 0)
                    {
                        for (uint i = 0; i < count; i++)
                        {
                            IMMDevice item = null;
                            try
                            {
                                if (collection.Item(i, out item) != 0 || item == null) continue;
                                string id = DeviceId(item);
                                devices.Add(new
                                {
                                    id = id,
                                    name = FriendlyName(item),
                                    isDefault = id.Length > 0 && id == defaultId
                                });
                            }
                            finally
                            {
                                ReleaseCom(item);
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            finally
            {
                ReleaseCom(collection);
                ReleaseCom(device);
                ReleaseCom(enumerator);
            }

            bool muted;
            int level;
            AudioLevels(out muted, out level);
            return new { devices = devices, defaultId = defaultId, muted = muted, volume = level };
        }

        public static bool SetDefaultAudioDevice(string id, out string error)
        {
            if (string.IsNullOrEmpty(id))
            {
                error = "未选择音频设备";
                return false;
            }
            IPolicyConfig policy = null;
            try
            {
                object instance = Activator.CreateInstance(Type.GetTypeFromCLSID(IID_PolicyConfigClient));
                policy = instance as IPolicyConfig;
                if (policy == null)
                {
                    error = "无法打开音频策略";
                    return false;
                }
                for (int role = 0; role <= 2; role++)
                {
                    if (policy.SetDefaultEndpoint(id, role) != 0)
                    {
                        error = "切换默认音频设备失败";
                        return false;
                    }
                }
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                ReleaseCom(policy);
            }
        }

        public static bool SetAudioMute(bool mute, out string error)
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            IAudioEndpointVolume volume = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
                if (enumerator.GetDefaultAudioEndpoint(EDataFlowRender, ERoleConsole, out device) != 0 ||
                    device == null)
                {
                    error = "未找到音频输出设备";
                    return false;
                }
                volume = OpenVolume(device);
                if (volume == null || volume.SetMute(mute, Guid.Empty) != 0)
                {
                    error = "设置静音失败";
                    return false;
                }
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                ReleaseCom(volume);
                ReleaseCom(device);
                ReleaseCom(enumerator);
            }
        }

        public static bool SetAudioVolume(int percent, out string error)
        {
            if (percent < 0) percent = 0;
            if (percent > 100) percent = 100;
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            IAudioEndpointVolume volume = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
                if (enumerator.GetDefaultAudioEndpoint(EDataFlowRender, ERoleConsole, out device) != 0 ||
                    device == null)
                {
                    error = "未找到音频输出设备";
                    return false;
                }
                volume = OpenVolume(device);
                if (volume == null || volume.SetMasterVolumeLevelScalar(percent / 100f, Guid.Empty) != 0)
                {
                    error = "设置音量失败";
                    return false;
                }
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                ReleaseCom(volume);
                ReleaseCom(device);
                ReleaseCom(enumerator);
            }
        }

        private static IAudioEndpointVolume OpenVolume(IMMDevice device)
        {
            Guid iid = IID_IAudioEndpointVolume;
            object instance;
            int hr = device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out instance);
            return hr == 0 ? instance as IAudioEndpointVolume : null;
        }

        private static void AudioLevels(out bool muted, out int level)
        {
            muted = false;
            level = -1;
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            IAudioEndpointVolume volume = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
                if (enumerator.GetDefaultAudioEndpoint(EDataFlowRender, ERoleConsole, out device) != 0 ||
                    device == null) return;
                volume = OpenVolume(device);
                if (volume == null) return;
                bool mute;
                if (volume.GetMute(out mute) == 0) muted = mute;
                float scalar;
                if (volume.GetMasterVolumeLevelScalar(out scalar) == 0)
                    level = (int)Math.Round(scalar * 100f);
            }
            catch
            {
            }
            finally
            {
                ReleaseCom(volume);
                ReleaseCom(device);
                ReleaseCom(enumerator);
            }
        }

        private static string DeviceId(IMMDevice device)
        {
            IntPtr pointer;
            if (device.GetId(out pointer) != 0 || pointer == IntPtr.Zero) return "";
            try
            {
                return Marshal.PtrToStringUni(pointer) ?? "";
            }
            finally
            {
                Marshal.FreeCoTaskMem(pointer);
            }
        }

        private static string FriendlyName(IMMDevice device)
        {
            IPropertyStore store = null;
            try
            {
                if (device.OpenPropertyStore(STGM_READ, out store) != 0 || store == null) return "";
                PROPERTYKEY key = PKEY_Device_FriendlyName;
                PROPVARIANT value;
                if (store.GetValue(ref key, out value) != 0) return "";
                try
                {
                    return value.vt == VT_LPWSTR && value.data != IntPtr.Zero
                        ? Marshal.PtrToStringUni(value.data) ?? ""
                        : "";
                }
                finally
                {
                    PropVariantClear(ref value);
                }
            }
            catch
            {
                return "";
            }
            finally
            {
                ReleaseCom(store);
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
        private const int DEVICE_STATE_ACTIVE = 1;
        private const int STGM_READ = 0;
        private const int CLSCTX_ALL = 23;
        private const short VT_LPWSTR = 31;

        private static readonly Guid IID_IAudioEndpointVolume =
            new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");

        private static readonly Guid IID_PolicyConfigClient =
            new Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9");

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
            int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);

            [PreserveSig]
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
        private interface IMMDeviceCollection
        {
            [PreserveSig]
            int GetCount(out uint count);

            [PreserveSig]
            int Item(uint index, out IMMDevice device);
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("f8679f50-850a-41cf-9c72-430f290290c8")]
        private interface IPolicyConfig
        {
            [PreserveSig]
            int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId, out IntPtr format);

            [PreserveSig]
            int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId,
                [MarshalAs(UnmanagedType.Bool)] bool defaultFormat, out IntPtr format);

            [PreserveSig]
            int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId);

            [PreserveSig]
            int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr endPointFormat,
                IntPtr mixFormat);

            [PreserveSig]
            int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string deviceId,
                [MarshalAs(UnmanagedType.Bool)] bool defaultPeriod, out ulong defaultPeriodValue,
                out ulong minimumPeriod);

            [PreserveSig]
            int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string deviceId, ref ulong period);

            [PreserveSig]
            int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string deviceId, out int mode);

            [PreserveSig]
            int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string deviceId, ref int mode);

            [PreserveSig]
            int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceId, ref PROPERTYKEY key,
                out PROPVARIANT value);

            [PreserveSig]
            int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceId, ref PROPERTYKEY key,
                ref PROPVARIANT value);

            [PreserveSig]
            int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int role);

            [PreserveSig]
            int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int visible);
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
