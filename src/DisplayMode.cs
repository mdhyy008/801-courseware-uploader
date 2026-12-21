using System;
using System.Runtime.InteropServices;

namespace _801CoursewareUploader
{
    internal static class DisplayMode
    {
        private const uint SDC_TOPOLOGY_CLONE = 0x00000002;
        private const uint SDC_TOPOLOGY_EXTEND = 0x00000004;
        private const uint SDC_APPLY = 0x00000080;
        private const uint SDC_SAVE_TO_DATABASE = 0x00000200;

        [DllImport("user32.dll")]
        private static extern int SetDisplayConfig(uint numPathArrayElements, IntPtr pathArray,
            uint numModeInfoArrayElements, IntPtr modeInfoArray, uint flags);

        public static bool SetClone(out string error)
        {
            return Apply(SDC_TOPOLOGY_CLONE, out error);
        }

        public static bool SetExtend(out string error)
        {
            return Apply(SDC_TOPOLOGY_EXTEND, out error);
        }

        private static bool Apply(uint topology, out string error)
        {
            error = null;
            uint[] attempts = new uint[]
            {
                SDC_APPLY | SDC_SAVE_TO_DATABASE | topology,
                SDC_APPLY | topology
            };
            int result = 87;
            for (int i = 0; i < attempts.Length; i++)
            {
                try
                {
                    result = SetDisplayConfig(0, IntPtr.Zero, 0, IntPtr.Zero, attempts[i]);
                }
                catch
                {
                    result = 87;
                }
                if (result == 0) return true;
                if (result == 5) break;
            }
            error = ErrorText(result);
            return false;
        }

        private static string ErrorText(int code)
        {
            switch (code)
            {
                case 5: return "权限不足";
                case 13: return "显示参数无效";
                case 31: return "显示驱动不支持";
                case 50: return "显示器数量不足";
                case 87: return "显示参数无效";
                case 1168: return "未找到可用显示器";
                default: return "切换失败";
            }
        }
    }
}
