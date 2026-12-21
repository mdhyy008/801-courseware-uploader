using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace _801CoursewareUploader
{
    internal static class UpdaterLauncher
    {
        public const string ExeName = "Update.exe";

        public static string ExePath
        {
            get { return Path.Combine(AppPaths.BaseDir, ExeName); }
        }

        public static bool IsAvailable
        {
            get { return File.Exists(ExePath); }
        }

        public static bool Launch(bool auto, string[] originalArgs, out string error)
        {
            error = null;
            string exe = ExePath;
            if (!File.Exists(exe))
            {
                error = "未找到更新器 " + ExeName;
                return false;
            }
            try
            {
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = exe;
                info.WorkingDirectory = AppPaths.BaseDir;
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.Arguments = BuildArguments(auto, originalArgs);
                Process.Start(info);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool IsRunning()
        {
            string exe = ExePath;
            try
            {
                foreach (Process process in Process.GetProcessesByName("Update"))
                {
                    try
                    {
                        if (string.Equals(process.MainModule.FileName, exe,
                            StringComparison.OrdinalIgnoreCase))
                        {
                            process.Dispose();
                            return true;
                        }
                    }
                    catch
                    {
                    }
                    process.Dispose();
                }
            }
            catch
            {
            }
            return false;
        }

        private static string BuildArguments(bool auto, string[] originalArgs)
        {
            if (!auto) return "";
            StringBuilder builder = new StringBuilder("--tray --pid ");
            builder.Append(Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture));
            if (originalArgs != null && originalArgs.Length > 0)
            {
                builder.Append(" --");
                for (int i = 0; i < originalArgs.Length; i++)
                {
                    builder.Append(' ');
                    builder.Append(Quote(originalArgs[i]));
                }
            }
            return builder.ToString();
        }

        private static string Quote(string value)
        {
            if (value == null) return "\"\"";
            if (value.Length > 0 && value.IndexOfAny(new char[] { ' ', '\t', '"' }) < 0)
                return value;

            StringBuilder builder = new StringBuilder("\"");
            int backslashes = 0;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '\\')
                {
                    backslashes++;
                    builder.Append(c);
                }
                else if (c == '"')
                {
                    builder.Append('\\', backslashes + 1);
                    builder.Append('"');
                    backslashes = 0;
                }
                else
                {
                    backslashes = 0;
                    builder.Append(c);
                }
            }
            builder.Append('\\', backslashes);
            builder.Append('"');
            return builder.ToString();
        }
    }
}
