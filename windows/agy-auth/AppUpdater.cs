using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Path = System.IO.Path;

namespace AgyAuthManager
{
    internal sealed class ReleaseAssetInfo
    {
        public string Name = "";
        public string DownloadUrl = "";
        public long Size;
    }

    internal sealed class OnlineReleaseInfo
    {
        public string TagName = "";
        public string Version = "";
        public string Title = "";
        public string Body = "";
        public string HtmlUrl = "";
        public string PublishedAt = "";
        public ReleaseAssetInfo ZipAsset;
        public ReleaseAssetInfo SumsAsset;
    }

    internal static class AppUpdater
    {
        private const int ApiTimeoutMs = 15000;
        private const int DownloadTimeoutMs = 30000;
        private const long MaxSumsBytes = 64 * 1024;
        private const long MaxZipBytes = 150L * 1024 * 1024;
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };

        public static string ExtractOwnerRepo(string repositoryUrl)
        {
            string normalized = AuthService.NormalizeGitHubUrl(repositoryUrl);
            if (string.IsNullOrEmpty(normalized)) normalized = AuthService.DefaultRepositoryUrl;
            const string prefix = "https://github.com/";
            if (!normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return "unisong/agy-auth";
            string rest = normalized.Substring(prefix.Length).Trim('/');
            string[] parts = rest.Split('/');
            if (parts.Length >= 2 && !string.IsNullOrWhiteSpace(parts[0]) && !string.IsNullOrWhiteSpace(parts[1]))
            {
                return parts[0] + "/" + parts[1];
            }
            return "unisong/agy-auth";
        }

        public static int CompareVersions(string left, string right)
        {
            int[] aNums, bNums;
            string aPre, bPre;
            ParseSemVer(left, out aNums, out aPre);
            ParseSemVer(right, out bNums, out bPre);

            int maxLen = Math.Max(aNums.Length, bNums.Length);
            for (int i = 0; i < maxLen; i++)
            {
                int av = i < aNums.Length ? aNums[i] : 0;
                int bv = i < bNums.Length ? bNums[i] : 0;
                if (av != bv) return av > bv ? 1 : -1;
            }
            bool aHasPre = !string.IsNullOrEmpty(aPre);
            bool bHasPre = !string.IsNullOrEmpty(bPre);
            if (!aHasPre && !bHasPre) return 0;
            if (!aHasPre && bHasPre) return 1;
            if (aHasPre && !bHasPre) return -1;
            return string.CompareOrdinal(aPre, bPre);
        }

        private static void ParseSemVer(string raw, out int[] nums, out string prerelease)
        {
            string s = (raw ?? "").Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            int plusIdx = s.IndexOf('+');
            if (plusIdx >= 0) s = s.Substring(0, plusIdx);
            int dashIdx = s.IndexOf('-');
            if (dashIdx >= 0)
            {
                prerelease = s.Substring(dashIdx + 1).Trim();
                s = s.Substring(0, dashIdx);
            }
            else
            {
                prerelease = "";
            }
            string[] parts = s.Split('.');
            var list = new List<int>();
            foreach (var p in parts)
            {
                int val;
                if (int.TryParse(p.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out val))
                    list.Add(val);
                else
                    list.Add(0);
            }
            if (list.Count == 0) list.Add(0);
            nums = list.ToArray();
        }

        private static HttpWebRequest CreateGitHubRequest(string url, string currentVersion, int timeoutMs, string accept)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch { }

            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AllowAutoRedirect = true;
            req.MaximumAutomaticRedirections = 5;
            req.UserAgent = "AgyAuthManager/" + (string.IsNullOrWhiteSpace(currentVersion) ? AuthService.DefaultAppVersion : currentVersion);
            if (!string.IsNullOrEmpty(accept)) req.Accept = accept;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

            // Use env HTTPS_PROXY if explicitly provided; otherwise let .NET use Windows System Proxy (DefaultWebProxy)
            string envProxy = Environment.GetEnvironmentVariable("HTTPS_PROXY")
                              ?? Environment.GetEnvironmentVariable("https_proxy")
                              ?? Environment.GetEnvironmentVariable("HTTP_PROXY")
                              ?? Environment.GetEnvironmentVariable("http_proxy");
            if (!string.IsNullOrWhiteSpace(envProxy))
            {
                try { req.Proxy = new WebProxy(envProxy.Trim()); } catch { }
            }
            return req;
        }

        public static OnlineReleaseInfo FetchLatestRelease(string repositoryUrl, string currentVersion)
        {
            string ownerRepo = ExtractOwnerRepo(repositoryUrl);
            string apiUrl = "https://api.github.com/repos/" + ownerRepo + "/releases/latest";
            string expectedDownloadPrefix = "https://github.com/" + ownerRepo + "/releases/download/";

            try
            {
                var req = CreateGitHubRequest(apiUrl, currentVersion, ApiTimeoutMs, "application/vnd.github+json");
                req.Headers["X-GitHub-Api-Version"] = "2022-11-28";
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var stream = resp.GetResponseStream())
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    string body = reader.ReadToEnd();
                    return ParseLatestReleaseJson(body, expectedDownloadPrefix);
                }
            }
            catch (WebException wex)
            {
                var httpResp = wex.Response as HttpWebResponse;
                if (httpResp != null)
                {
                    int code = (int)httpResp.StatusCode;
                    if (code == 404) return null;
                    if (code == 403) throw new InvalidOperationException("GitHub API 访问受限或触发频率限制（HTTP 403），请稍后再试。");
                    throw new InvalidOperationException("检查更新失败（GitHub HTTP " + code + "）。");
                }
                throw new InvalidOperationException("连接 GitHub 失败，请检查网络连接或系统代理设置。");
            }
        }

        public static OnlineReleaseInfo ParseLatestReleaseJson(string json, string expectedDownloadPrefix)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            var root = Json.Deserialize<Dictionary<string, object>>(json);
            if (root == null) return null;
            if (GetBool(root, "draft") || GetBool(root, "prerelease")) return null;

            string tag = GetStr(root, "tag_name").Trim();
            if (string.IsNullOrEmpty(tag)) return null;
            string ver = tag.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? tag.Substring(1) : tag;

            var rel = new OnlineReleaseInfo
            {
                TagName = tag,
                Version = ver,
                Title = GetStr(root, "name").Trim(),
                Body = GetStr(root, "body").Trim(),
                HtmlUrl = GetStr(root, "html_url").Trim(),
                PublishedAt = GetStr(root, "published_at").Trim()
            };
            if (string.IsNullOrEmpty(rel.Title)) rel.Title = tag;

            var assets = root.ContainsKey("assets") ? root["assets"] as IEnumerable : null;
            if (assets != null)
            {
                foreach (var item in assets)
                {
                    var ad = item as Dictionary<string, object>;
                    if (ad == null) continue;
                    string name = GetStr(ad, "name").Trim();
                    string dlUrl = GetStr(ad, "browser_download_url").Trim();
                    long size = GetLong(ad, "size");
                    if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(dlUrl)) continue;
                    if (!string.IsNullOrEmpty(expectedDownloadPrefix) &&
                        !dlUrl.StartsWith(expectedDownloadPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (name.StartsWith("agy-auth-windows-x64-", StringComparison.OrdinalIgnoreCase) &&
                        name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        rel.ZipAsset = new ReleaseAssetInfo { Name = name, DownloadUrl = dlUrl, Size = size };
                    }
                    else if (string.Equals(name, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                    {
                        rel.SumsAsset = new ReleaseAssetInfo { Name = name, DownloadUrl = dlUrl, Size = size };
                    }
                }
            }
            return rel;
        }

        public static string ParseExpectedSha256(string sumsText, string assetFileName)
        {
            if (string.IsNullOrWhiteSpace(sumsText) || string.IsNullOrWhiteSpace(assetFileName)) return "";
            string[] lines = sumsText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var rawLine in lines)
            {
                string line = rawLine.Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("#", StringComparison.Ordinal)) continue;
                var m = Regex.Match(line, @"^([0-9a-fA-F]{64})\s+\*?(.+)$");
                if (!m.Success) continue;
                string hash = m.Groups[1].Value.Trim().ToLowerInvariant();
                string file = m.Groups[2].Value.Trim();
                if (string.Equals(file, assetFileName, StringComparison.OrdinalIgnoreCase))
                    return hash;
            }
            return "";
        }

        public static string ComputeFileSha256(string filePath)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(filePath))
            {
                byte[] hash = sha.ComputeHash(fs);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        public static string DownloadAndStageRelease(
            OnlineReleaseInfo rel,
            string deploymentRoot,
            string currentVersion,
            Action<int, string> onProgress)
        {
            if (rel == null || rel.ZipAsset == null || rel.SumsAsset == null)
                throw new InvalidOperationException("该版本缺少 Windows 便携更新包或 SHA-256 校验文件。");

            string stageBase = Path.Combine(deploymentRoot, @"private\update-stage");
            string stageDir = Path.Combine(stageBase, "stage-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(stageDir);

            try
            {
                if (onProgress != null) onProgress(0, "正在获取 v" + rel.Version + " 校验摘要…");
                string sumsText = DownloadSmallText(rel.SumsAsset.DownloadUrl, currentVersion, MaxSumsBytes);
                string expectedHash = ParseExpectedSha256(sumsText, rel.ZipAsset.Name);
                if (string.IsNullOrEmpty(expectedHash))
                    throw new InvalidOperationException("SHA256SUMS.txt 中未找到 " + rel.ZipAsset.Name + " 的校验值，已中止安装。");

                string zipPath = Path.Combine(stageDir, "package.zip");
                DownloadFileWithProgress(rel.ZipAsset.DownloadUrl, zipPath, currentVersion, rel.ZipAsset.Size, rel.Version, onProgress);

                if (onProgress != null) onProgress(-1, "正在校验更新包 SHA-256 完整性…");
                string actualHash = ComputeFileSha256(zipPath);
                if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("更新包 SHA-256 校验不一致，已取消安装。");

                if (onProgress != null) onProgress(-1, "正在解压更新包…");
                string extractDir = Path.Combine(stageDir, "extracted");
                ExtractZipSafely(zipPath, extractDir);

                string payloadRoot = LocatePayloadRoot(extractDir);
                if (string.IsNullOrEmpty(payloadRoot))
                    throw new InvalidOperationException("更新包目录结构不完整，已保留当前版本。");

                string stagedAgyDir = Path.Combine(payloadRoot, "agy-auth");
                string stagedManagerExe = Path.Combine(stagedAgyDir, @"bin\AgyAuthManager.exe");
                if (onProgress != null) onProgress(-1, "正在预检新版本 v" + rel.Version + "…");
                RunStagedSelfTest(stagedManagerExe, stagedAgyDir);

                return payloadRoot;
            }
            catch
            {
                try { if (Directory.Exists(stageDir)) Directory.Delete(stageDir, true); } catch { }
                throw;
            }
        }

        private static string DownloadSmallText(string url, string currentVersion, long maxBytes)
        {
            var req = CreateGitHubRequest(url, currentVersion, ApiTimeoutMs, "*/*");
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var stream = resp.GetResponseStream())
            using (var ms = new MemoryStream())
            {
                byte[] buf = new byte[8192];
                long total = 0;
                int read;
                while ((read = stream.Read(buf, 0, buf.Length)) > 0)
                {
                    total += read;
                    if (total > maxBytes) throw new InvalidOperationException("校验文件超出预期大小，已取消更新。");
                    ms.Write(buf, 0, read);
                }
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        private static void DownloadFileWithProgress(
            string url,
            string destPath,
            string currentVersion,
            long knownSize,
            string targetVersion,
            Action<int, string> onProgress)
        {
            var req = CreateGitHubRequest(url, currentVersion, DownloadTimeoutMs, "application/octet-stream");
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var input = resp.GetResponseStream())
            using (var output = File.Create(destPath))
            {
                long totalBytes = resp.ContentLength > 0 ? resp.ContentLength : knownSize;
                if (totalBytes > MaxZipBytes)
                    throw new InvalidOperationException("更新包体积超出安全上限，已取消下载。");

                byte[] buf = new byte[81920];
                long downloaded = 0;
                int lastPct = -1;
                DateTime lastReport = DateTime.MinValue;
                int read;
                while ((read = input.Read(buf, 0, buf.Length)) > 0)
                {
                    downloaded += read;
                    if (downloaded > MaxZipBytes)
                        throw new InvalidOperationException("更新包体积超出安全上限，已取消下载。");
                    output.Write(buf, 0, read);

                    if (onProgress != null)
                    {
                        int pct = totalBytes > 0 ? (int)Math.Min(100, (downloaded * 100L) / totalBytes) : 0;
                        DateTime now = DateTime.UtcNow;
                        if (pct != lastPct && ((now - lastReport).TotalMilliseconds >= 80 || pct == 100))
                        {
                            lastPct = pct;
                            lastReport = now;
                            string mb = (downloaded / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture);
                            string totalMb = totalBytes > 0 ? (" / " + (totalBytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " MB") : " MB";
                            onProgress(pct, string.Format(CultureInfo.InvariantCulture, "正在下载 v{0}（{1}% · {2}{3}）…", targetVersion, pct, mb, totalMb));
                        }
                    }
                }
            }
        }

        public static void ExtractZipSafely(string zipPath, string extractDir)
        {
            Directory.CreateDirectory(extractDir);
            string fullRoot = Path.GetFullPath(extractDir);
            if (!fullRoot.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
                fullRoot += Path.DirectorySeparatorChar;

            using (var archive = ZipFile.OpenRead(zipPath))
            {
                foreach (var entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.FullName)) continue;
                    string relative = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                    string destPath = Path.GetFullPath(Path.Combine(extractDir, relative));
                    if (!destPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("更新包包含非法路径，已中止解压。");

                    if (entry.FullName.EndsWith("/", StringComparison.Ordinal) || entry.FullName.EndsWith("\\", StringComparison.Ordinal))
                    {
                        Directory.CreateDirectory(destPath);
                        continue;
                    }
                    string parent = Path.GetDirectoryName(destPath);
                    if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent))
                        Directory.CreateDirectory(parent);
                    entry.ExtractToFile(destPath, true);
                }
            }
        }

        public static string LocatePayloadRoot(string extractDir)
        {
            if (HasRequiredPayload(extractDir)) return extractDir;
            foreach (var sub in Directory.GetDirectories(extractDir))
            {
                if (HasRequiredPayload(sub)) return sub;
            }
            return "";
        }

        private static bool HasRequiredPayload(string candidateRoot)
        {
            string agyDir = Path.Combine(candidateRoot, "agy-auth");
            return File.Exists(Path.Combine(agyDir, @"bin\AgyAuthManager.exe")) &&
                   File.Exists(Path.Combine(agyDir, @"bin\agy-auth.exe")) &&
                   File.Exists(Path.Combine(agyDir, @"ui\Main.xaml"));
        }

        private static void RunStagedSelfTest(string stagedManagerExe, string stagedAgyDir)
        {
            var psi = new ProcessStartInfo
            {
                FileName = stagedManagerExe,
                Arguments = "--self-test",
                WorkingDirectory = stagedAgyDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = new UTF8Encoding(false),
                StandardErrorEncoding = new UTF8Encoding(false)
            };
            using (var proc = Process.Start(psi))
            {
                if (proc == null) throw new InvalidOperationException("无法启动新版本预检进程。");
                var outTask = proc.StandardOutput.ReadToEndAsync();
                var errTask = proc.StandardError.ReadToEndAsync();
                if (!proc.WaitForExit(25000))
                {
                    try { proc.Kill(); } catch { }
                    throw new InvalidOperationException("新版本预检超时，已保留当前程序。");
                }
                outTask.GetAwaiter().GetResult();
                string err = errTask.GetAwaiter().GetResult();
                try
                {
                    foreach (var png in Directory.GetFiles(stagedAgyDir, "ui-check*.png"))
                    {
                        try { File.Delete(png); } catch { }
                    }
                }
                catch { }
                if (proc.ExitCode != 0)
                {
                    string detail = string.IsNullOrWhiteSpace(err) ? ("退出码 " + proc.ExitCode) : err.Trim();
                    throw new InvalidOperationException("新版本预检未通过，已保留当前程序：" + detail);
                }
            }
        }

        private static bool IsProtectedRelativePath(string relPath)
        {
            string norm = (relPath ?? "").Replace('/', '\\').TrimStart('\\');
            if (string.IsNullOrEmpty(norm)) return true;
            if (norm.Equals("settings.json", StringComparison.OrdinalIgnoreCase) ||
                norm.Equals("ui-state.json", StringComparison.OrdinalIgnoreCase) ||
                norm.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            string[] protectedDirs = new[] { "private\\", "source\\", "toolchain\\", "快捷切号\\" };
            foreach (var dir in protectedDirs)
            {
                if (norm.StartsWith(dir, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        public static void ApplyStagedUpdate(string payloadRoot, string deploymentRoot, OnlineReleaseInfo rel)
        {
            string srcAgyDir = Path.Combine(payloadRoot, "agy-auth");
            if (!Directory.Exists(srcAgyDir))
                throw new InvalidOperationException("更新包缺少 agy-auth 目录。");

            string srcAgyFull = Path.GetFullPath(srcAgyDir);
            if (!srcAgyFull.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
                srcAgyFull += Path.DirectorySeparatorChar;

            string stagedCommit = "";
            string stagedRepo = AuthService.DefaultRepositoryUrl + ".git";
            string stagedManifest = Path.Combine(srcAgyDir, "deployment.json");
            if (File.Exists(stagedManifest))
            {
                try
                {
                    var md = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(stagedManifest, Encoding.UTF8));
                    if (md != null)
                    {
                        stagedCommit = GetStr(md, "commit").Trim();
                        string r = GetStr(md, "repository").Trim();
                        if (!string.IsNullOrEmpty(r)) stagedRepo = r;
                    }
                }
                catch { }
            }

            foreach (var srcFile in Directory.GetFiles(srcAgyDir, "*", SearchOption.AllDirectories))
            {
                string fullSrc = Path.GetFullPath(srcFile);
                if (!fullSrc.StartsWith(srcAgyFull, StringComparison.OrdinalIgnoreCase)) continue;
                string relPath = fullSrc.Substring(srcAgyFull.Length);
                if (IsProtectedRelativePath(relPath)) continue;
                if (relPath.Equals("deployment.json", StringComparison.OrdinalIgnoreCase)) continue;
                string dstFile = Path.Combine(deploymentRoot, relPath);
                ReplaceFileSafe(fullSrc, dstFile);
            }

            // Update sibling launcher executable if present in both package and deployment layout
            string srcLauncher = Path.Combine(payloadRoot, @"launcher\AntigravityLauncher.exe");
            if (File.Exists(srcLauncher))
            {
                string parentDir = Directory.GetParent(Path.GetFullPath(deploymentRoot).TrimEnd('\\')) != null
                    ? Directory.GetParent(Path.GetFullPath(deploymentRoot).TrimEnd('\\')).FullName
                    : "";
                if (!string.IsNullOrEmpty(parentDir))
                {
                    string dstLauncherDir = Path.Combine(parentDir, "launcher");
                    if (Directory.Exists(dstLauncherDir))
                    {
                        ReplaceFileSafe(srcLauncher, Path.Combine(dstLauncherDir, "AntigravityLauncher.exe"));
                    }
                }
            }

            // Write updated deployment.json
            string liveCli = Path.Combine(deploymentRoot, @"bin\agy-auth.exe");
            string cliHash = File.Exists(liveCli) ? ComputeFileSha256(liveCli).ToUpperInvariant() : "";
            var manifest = new Dictionary<string, object>
            {
                { "repository", stagedRepo },
                { "commit", stagedCommit },
                { "version", rel != null && !string.IsNullOrWhiteSpace(rel.Version) ? rel.Version : AuthService.DefaultAppVersion },
                { "binary_sha256", cliHash },
                { "updated_at", DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture) }
            };
            string manifestPath = Path.Combine(deploymentRoot, "deployment.json");
            string tmpManifest = manifestPath + ".tmp";
            File.WriteAllText(tmpManifest, FormatIndentedJson(manifest), new UTF8Encoding(false));
            ReplaceFileSafe(tmpManifest, manifestPath);
            try { if (File.Exists(tmpManifest)) File.Delete(tmpManifest); } catch { }
        }

        public static void ReplaceFileSafe(string sourceFile, string targetFile)
        {
            string dir = Path.GetDirectoryName(targetFile);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

            string nextFile = targetFile + ".next";
            File.Copy(sourceFile, nextFile, true);

            if (!File.Exists(targetFile))
            {
                File.Move(nextFile, targetFile);
                return;
            }

            try
            {
                File.Delete(targetFile);
                File.Move(nextFile, targetFile);
                return;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            // Running executable on Windows NTFS: rename aside first, then swap new binary into place
            string baseName = Path.GetFileNameWithoutExtension(targetFile);
            string ext = Path.GetExtension(targetFile);
            string asideFile = Path.Combine(dir, baseName + ".old." + Guid.NewGuid().ToString("N").Substring(0, 8) + ext);
            File.Move(targetFile, asideFile);
            try
            {
                File.Move(nextFile, targetFile);
            }
            catch
            {
                try { if (!File.Exists(targetFile) && File.Exists(asideFile)) File.Move(asideFile, targetFile); } catch { }
                try { if (File.Exists(nextFile)) File.Delete(nextFile); } catch { }
                throw;
            }
        }

        public static void CleanupStaleFiles(string deploymentRoot)
        {
            if (string.IsNullOrWhiteSpace(deploymentRoot)) return;
            var dirs = new List<string> { Path.Combine(deploymentRoot, "bin") };
            try
            {
                var parent = Directory.GetParent(Path.GetFullPath(deploymentRoot).TrimEnd('\\'));
                if (parent != null) dirs.Add(Path.Combine(parent.FullName, "launcher"));
            }
            catch { }

            foreach (var dir in dirs)
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var pattern in new[] { "*.old.*.exe", "*.next" })
                {
                    try
                    {
                        foreach (var f in Directory.GetFiles(dir, pattern))
                        {
                            try { File.Delete(f); } catch { }
                        }
                    }
                    catch { }
                }
            }

            try
            {
                string stageBase = Path.Combine(deploymentRoot, @"private\update-stage");
                if (Directory.Exists(stageBase)) Directory.Delete(stageBase, true);
            }
            catch { }
        }

        private static string FormatIndentedJson(Dictionary<string, object> map)
        {
            var sb = new StringBuilder();
            sb.AppendLine("{");
            int idx = 0;
            foreach (var kv in map)
            {
                idx++;
                sb.Append("  ");
                sb.Append(Json.Serialize(kv.Key));
                sb.Append(": ");
                sb.Append(Json.Serialize(kv.Value));
                sb.AppendLine(idx < map.Count ? "," : "");
            }
            sb.Append("}");
            return sb.ToString();
        }

        private static string GetStr(Dictionary<string, object> d, string k)
        {
            object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : "";
        }

        private static bool GetBool(Dictionary<string, object> d, string k)
        {
            object v; return d.TryGetValue(k, out v) && v is bool && (bool)v;
        }

        private static long GetLong(Dictionary<string, object> d, string k)
        {
            object v;
            if (d.TryGetValue(k, out v) && v != null)
            {
                try { return Convert.ToInt64(v, CultureInfo.InvariantCulture); } catch { }
            }
            return 0;
        }
    }
}
