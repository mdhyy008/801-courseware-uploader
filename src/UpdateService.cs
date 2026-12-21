using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;

namespace _801CoursewareUploader
{
    internal static class UpdateService
    {
        private const string ApiUrl = "https://dl.api.mdhyy.cn/api/v1/update";
        private const string AppKey = "801-courseware-uploader";
        private const string Platform = "windows";

        private static readonly object gate = new object();
        private static readonly JavaScriptSerializer serializer = new JavaScriptSerializer();

        private static string latest = "";
        private static string downloadType = "";
        private static string changelog = "";
        private static long fileSize;
        private static string message = "";
        private static string checkError = "";
        private static bool hasUpdate;
        private static DateTime checkedAt = DateTime.MinValue;
        private static DateTime retryAfterAt = DateTime.MinValue;

        public static string CurrentVersionText
        {
            get
            {
                try
                {
                    Version version = Assembly.GetExecutingAssembly().GetName().Version;
                    if (version == null) return "";
                    return version.Major + "." + version.Minor + "." + version.Build;
                }
                catch
                {
                    return "";
                }
            }
        }

        public static string LatestVersionText
        {
            get { lock (gate) return latest; }
        }

        public static string ChangelogText
        {
            get { lock (gate) return changelog; }
        }

        public static long FileSize
        {
            get { lock (gate) return fileSize; }
        }

        public static string DownloadTypeText
        {
            get { lock (gate) return downloadType; }
        }

        public static string MessageText
        {
            get { lock (gate) return message; }
        }

        public static string CheckErrorText
        {
            get { lock (gate) return checkError; }
        }

        public static bool HasUpdate
        {
            get { lock (gate) return hasUpdate; }
        }

        public static void Refresh(bool force)
        {
            lock (gate)
            {
                if (!force && checkedAt != DateTime.MinValue &&
                    (DateTime.UtcNow - checkedAt).TotalMinutes < 20) return;
                if (retryAfterAt > DateTime.UtcNow) return;
                checkedAt = DateTime.UtcNow;
            }

            string url = ApiUrl +
                "?app=" + Uri.EscapeDataString(AppKey) +
                "&platform=" + Uri.EscapeDataString(Platform) +
                "&version=" + Uri.EscapeDataString(CurrentVersionText);

            int status = 0;
            string retryAfter = null;
            string body = null;
            string error = null;
            try
            {
                body = FetchText(url, out status, out retryAfter);
            }
            catch (Exception)
            {
                error = "检查失败";
            }

            bool nextHas = false;
            string nextLatest = "";
            string nextType = "";
            string nextLog = "";
            long nextSize = 0;
            string nextMessage = "";
            string nextError = error;
            DateTime nextRetry = DateTime.MinValue;

            if (body != null)
            {
                if (status == 200)
                {
                    try
                    {
                        Dictionary<string, object> data =
                            serializer.Deserialize<Dictionary<string, object>>(body);
                        nextHas = ReadBool(data, "has_update");
                        nextLatest = ReadString(data, "latest_version").Trim();
                        nextLog = ReadString(data, "changelog").Trim();
                        nextSize = ReadLong(data, "file_size");
                        string sha = ReadString(data, "sha256").Trim();
                        string type = ReadString(data, "download_type").Trim();
                        string dl = ReadString(data, "download_url").Trim();
                        nextMessage = ReadString(data, "message").Trim();

                        if (nextHas)
                        {
                            Uri relative;
                            if (dl.Length > 0 && Uri.TryCreate(dl, UriKind.Relative, out relative))
                                dl = new Uri(new Uri(ApiUrl), relative).AbsoluteUri;

                            if (!IsHttpsUrl(dl) || nextLatest.Length == 0)
                            {
                                nextHas = false;
                                nextError = "更新信息无效";
                            }
                            else if (type == "third_party")
                            {
                                nextType = "third_party";
                                nextError = "";
                            }
                            else if (IsSha256(sha) && IsTrustedDownload(dl))
                            {
                                nextType = "direct";
                                nextError = "";
                            }
                            else
                            {
                                nextHas = false;
                                nextError = "下载地址无效";
                            }
                        }
                    }
                    catch
                    {
                        nextHas = false;
                        nextError = "更新信息异常";
                    }
                }
                else if (status == 429)
                {
                    int seconds = RetryAfterSeconds(retryAfter, 60);
                    if (seconds > 3600) seconds = 3600;
                    nextRetry = DateTime.UtcNow.AddSeconds(seconds);
                    nextError = "请求太频繁";
                }
                else
                {
                    nextError = StatusError(status, body);
                }
            }

            lock (gate)
            {
                hasUpdate = nextHas;
                latest = nextLatest;
                downloadType = nextType;
                changelog = nextLog;
                fileSize = nextSize;
                message = nextMessage;
                checkError = nextError;
                retryAfterAt = nextRetry;
            }
        }

        private static string FetchText(string url, out int status, out string retryAfter)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "GET";
            request.UserAgent = "801CoursewareUploader";
            request.Timeout = 15000;
            request.ReadWriteTimeout = 20000;
            request.AllowAutoRedirect = true;
            request.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
            try
            {
                using (WebResponse response = request.GetResponse())
                {
                    HttpWebResponse http = (HttpWebResponse)response;
                    status = (int)http.StatusCode;
                    retryAfter = http.Headers["Retry-After"];
                    using (Stream stream = http.GetResponseStream())
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                        return reader.ReadToEnd();
                }
            }
            catch (WebException ex)
            {
                HttpWebResponse response = ex.Response as HttpWebResponse;
                if (response == null) throw;
                status = (int)response.StatusCode;
                retryAfter = response.Headers["Retry-After"];
                using (Stream stream = response.GetResponseStream())
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                    return reader.ReadToEnd();
            }
        }

        private static string StatusError(int status, string body)
        {
            string text = (body ?? "").Trim();
            if (text.Length > 0 && text[0] == '{')
            {
                try
                {
                    Dictionary<string, object> data =
                        serializer.Deserialize<Dictionary<string, object>>(text);
                    string reason = ReadString(data, "error").Trim();
                    if (reason.Length > 0) return reason;
                }
                catch
                {
                }
            }
            if (text.Length > 0 && text.Length <= 80 &&
                text[0] != '{' && text[0] != '[')
                return text;
            switch (status)
            {
                case 400: return "更新参数错误";
                case 403: return "更新链接已失效";
                case 404: return "应用未发布";
                case 429: return "请求太频繁";
                default: return "检查失败";
            }
        }

        private static int RetryAfterSeconds(string value, int fallback)
        {
            int seconds;
            if (int.TryParse((value ?? "").Trim(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out seconds) && seconds > 0)
                return seconds;
            return fallback;
        }

        private static string ReadString(Dictionary<string, object> data, string key)
        {
            object value;
            if (data == null || !data.TryGetValue(key, out value) || value == null)
                return "";
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        }

        private static bool ReadBool(Dictionary<string, object> data, string key)
        {
            object value;
            if (data == null || !data.TryGetValue(key, out value) || value == null)
                return false;
            if (value is bool) return (bool)value;
            bool result;
            return bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out result) && result;
        }

        private static long ReadLong(Dictionary<string, object> data, string key)
        {
            object value;
            if (data == null || !data.TryGetValue(key, out value) || value == null)
                return 0;
            long result;
            return long.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture),
                NumberStyles.Integer, CultureInfo.InvariantCulture, out result) ? result : 0;
        }

        private static bool IsSha256(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length != 64) return false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') ||
                    (c >= 'A' && c <= 'F');
                if (!hex) return false;
            }
            return true;
        }

        private static bool IsHttpsUrl(string value)
        {
            Uri uri;
            if (!Uri.TryCreate(value, UriKind.Absolute, out uri)) return false;
            return string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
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
