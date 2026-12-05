using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace _801CoursewareUploader
{
    internal static class UpdateService
    {
        private const string SiteUrl = "https://801.mdhyy.cn/courseware.html";
        private const string ExeName = "801CoursewareUploader.exe";

        private static readonly object gate = new object();

        private static string latest = "";
        private static string download = "";
        private static string checkError = "";
        private static DateTime checkedAt = DateTime.MinValue;

        private static string state = "idle";
        private static int progress;
        private static string applyError = "";

        private const string UpdaterScript =
            "param([int]$TargetPid, [string]$AppDir, [string]$SrcDir, [string]$ZipPath, [string]$ExeName, [string]$Arguments)\n" +
            "$ErrorActionPreference = 'SilentlyContinue'\n" +
            "for ($i = 0; $i -lt 240; $i++) {\n" +
            "    if (-not (Get-Process -Id $TargetPid -ErrorAction SilentlyContinue)) { break }\n" +
            "    Start-Sleep -Milliseconds 500\n" +
            "}\n" +
            "Start-Sleep -Milliseconds 1200\n" +
            "for ($i = 0; $i -lt 20; $i++) {\n" +
            "    Copy-Item -Path (Join-Path $SrcDir '*') -Destination $AppDir -Force -Recurse -ErrorAction SilentlyContinue\n" +
            "    if (Test-Path (Join-Path $AppDir $ExeName)) { break }\n" +
            "    Start-Sleep -Milliseconds 500\n" +
            "}\n" +
            "Start-Process -FilePath (Join-Path $AppDir $ExeName) -WorkingDirectory $AppDir -ArgumentList $Arguments\n" +
            "Start-Sleep -Milliseconds 800\n" +
            "Remove-Item -LiteralPath $SrcDir -Recurse -Force -ErrorAction SilentlyContinue\n" +
            "Remove-Item -LiteralPath $ZipPath -Force -ErrorAction SilentlyContinue\n" +
            "Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue\n";

        public static string CurrentVersionText
        {
            get
            {
                Version version = CurrentVersionObject;
                return version.Major + "." + version.Minor + "." + version.Build;
            }
        }

        public static string LatestVersionText
        {
            get { lock (gate) return latest; }
        }

        public static string DownloadUrlText
        {
            get { lock (gate) return download; }
        }

        public static string CheckErrorText
        {
            get { lock (gate) return checkError; }
        }

        public static bool HasUpdate
        {
            get { lock (gate) return HasUpdateLocked(); }
        }

        public static string StateText
        {
            get { lock (gate) return state; }
        }

        public static int ProgressPercent
        {
            get { lock (gate) return progress; }
        }

        public static string ApplyErrorText
        {
            get { lock (gate) return applyError; }
        }

        private static Version CurrentVersionObject
        {
            get
            {
                try
                {
                    Version version = Assembly.GetExecutingAssembly().GetName().Version;
                    return version ?? new Version(0, 0, 0, 0);
                }
                catch
                {
                    return new Version(0, 0, 0, 0);
                }
            }
        }

        private static bool HasUpdateLocked()
        {
            if (string.IsNullOrEmpty(latest)) return false;
            Version remote;
            if (!Version.TryParse(latest, out remote)) return false;
            return remote.CompareTo(CurrentVersionObject) > 0;
        }

        public static void Refresh(bool force)
        {
            lock (gate)
            {
                if (!force && checkedAt != DateTime.MinValue &&
                    (DateTime.UtcNow - checkedAt).TotalMinutes < 20) return;
                checkedAt = DateTime.UtcNow;
            }

            string html = null;
            string error = null;
            try
            {
                html = FetchText(SiteUrl);
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }

            string nextLatest = "";
            string nextUrl = "";
            if (html != null)
            {
                Match versionMatch = Regex.Match(html,
                    "\"softwareVersion\"\\s*:\\s*\"([0-9]+(?:\\.[0-9]+){1,3})\"");
                if (!versionMatch.Success)
                    versionMatch = Regex.Match(html,
                        "<title>[^<]*?v([0-9]+(?:\\.[0-9]+){1,3})", RegexOptions.IgnoreCase);
                if (versionMatch.Success) nextLatest = versionMatch.Groups[1].Value;

                Match urlMatch = Regex.Match(html, "\"downloadUrl\"\\s*:\\s*\"([^\"]+)\"");
                if (urlMatch.Success) nextUrl = urlMatch.Groups[1].Value;
                if (nextUrl.Length > 0 && !IsTrustedDownload(nextUrl)) nextUrl = "";
            }

            lock (gate)
            {
                if (html != null && nextLatest.Length > 0)
                {
                    latest = nextLatest;
                    download = nextUrl;
                    checkError = nextUrl.Length == 0 ? "下载地址无效" : "";
                }
                else
                {
                    checkError = error ?? "检查失败";
                }
            }
        }

        public static bool BeginApply(Action shutdown, out string error)
        {
            error = null;
            string url;
            lock (gate)
            {
                if (state == "downloading" || state == "extracting" || state == "restarting")
                {
                    error = "正在更新";
                    return false;
                }
                if (!HasUpdateLocked())
                {
                    error = "已是最新版本";
                    return false;
                }
                if (string.IsNullOrEmpty(download))
                {
                    error = "更新地址无效";
                    return false;
                }
                url = download;
                state = "downloading";
                progress = 0;
                applyError = "";
            }

            Thread thread = new Thread(delegate()
            {
                try
                {
                    RunApply(url, shutdown);
                }
                catch (Exception ex)
                {
                    lock (gate)
                    {
                        state = "error";
                        applyError = ex.Message;
                    }
                }
            });
            thread.IsBackground = true;
            thread.Name = "UpdateApply";
            thread.Start();
            return true;
        }

        private static void RunApply(string url, Action shutdown)
        {
            string work = AppPaths.UpdateDir;
            Directory.CreateDirectory(work);

            string newDir = Path.Combine(work, "new");
            if (Directory.Exists(newDir))
            {
                try { Directory.Delete(newDir, true); }
                catch { }
            }
            Directory.CreateDirectory(newDir);

            string zipPath = Path.Combine(work, "pkg.zip");
            try { if (File.Exists(zipPath)) File.Delete(zipPath); }
            catch { }

            DownloadFile(url, zipPath);

            lock (gate)
            {
                state = "extracting";
                progress = 100;
            }

            bool hasExe = false;
            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string name = entry.FullName.Replace('\\', '/');
                    if (name.Length == 0) continue;
                    if (name.IndexOf("..", StringComparison.Ordinal) >= 0 ||
                        name.StartsWith("/") || name.IndexOf(':') >= 0)
                        throw new InvalidOperationException("更新包路径异常");
                    if (string.Equals(name, ExeName, StringComparison.OrdinalIgnoreCase)) hasExe = true;
                    if (name.EndsWith("/"))
                    {
                        Directory.CreateDirectory(Path.Combine(newDir,
                            name.Replace('/', Path.DirectorySeparatorChar)));
                        continue;
                    }
                    string target = Path.Combine(newDir, name.Replace('/', Path.DirectorySeparatorChar));
                    string parent = Path.GetDirectoryName(target);
                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                    entry.ExtractToFile(target, true);
                }
            }
            if (!hasExe) throw new InvalidOperationException("更新包缺少主程序");

            Version packageVersion = null;
            try
            {
                FileVersionInfo info = FileVersionInfo.GetVersionInfo(Path.Combine(newDir, ExeName));
                if (!string.IsNullOrEmpty(info.FileVersion)) Version.TryParse(info.FileVersion, out packageVersion);
            }
            catch
            {
            }
            if (packageVersion == null || packageVersion.CompareTo(CurrentVersionObject) <= 0)
                throw new InvalidOperationException("更新包版本无效");

            string scriptPath = Path.Combine(work, "updater.ps1");
            File.WriteAllText(scriptPath, UpdaterScript, new UTF8Encoding(true));

            string powershell = Path.Combine(Environment.SystemDirectory,
                @"WindowsPowerShell\v1.0\powershell.exe");
            ProcessStartInfo info2 = new ProcessStartInfo();
            info2.FileName = powershell;
            info2.Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" +
                scriptPath + "\" -TargetPid " + Process.GetCurrentProcess().Id.ToString() +
                " -AppDir \"" + AppPaths.BaseDir + "\" -SrcDir \"" + newDir +
                "\" -ZipPath \"" + zipPath + "\" -ExeName \"" + ExeName +
                "\" -Arguments \"--restarted\"";
            info2.UseShellExecute = false;
            info2.CreateNoWindow = true;
            Process.Start(info2);

            lock (gate)
            {
                state = "restarting";
                progress = 100;
            }
            Thread.Sleep(900);
            if (shutdown != null)
            {
                try { shutdown(); }
                catch { }
            }
        }

        private static void DownloadFile(string url, string target)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "GET";
            request.UserAgent = "801CoursewareUploader";
            request.Timeout = 30000;
            request.ReadWriteTimeout = 60000;
            request.AllowAutoRedirect = true;
            using (WebResponse response = request.GetResponse())
            using (Stream input = response.GetResponseStream())
            using (FileStream output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                long total = response.ContentLength;
                byte[] buffer = new byte[64 * 1024];
                long done = 0;
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, read);
                    done += read;
                    int percent = total > 0 ? (int)(done * 100 / total) : 0;
                    lock (gate) progress = percent > 99 ? 99 : percent;
                }
            }
            lock (gate) progress = 100;
        }

        private static string FetchText(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "GET";
            request.UserAgent = "801CoursewareUploader";
            request.Timeout = 15000;
            request.ReadWriteTimeout = 20000;
            request.AllowAutoRedirect = true;
            using (WebResponse response = request.GetResponse())
            using (Stream stream = response.GetResponseStream())
            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                return reader.ReadToEnd();
        }

        private static bool IsTrustedDownload(string value)
        {
            Uri uri;
            if (!Uri.TryCreate(value, UriKind.Absolute, out uri)) return false;
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
            string host = uri.Host.ToLowerInvariant();
            return host == "mdhyy.cn" || host.EndsWith(".mdhyy.cn", StringComparison.Ordinal);
        }
    }
}
