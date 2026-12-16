using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace AgyAuthManager
{
    #region Win32 Interop (DPI, DWM, Window Placement, Tray, Memory)

    internal static class Native
    {
        public const int WM_APP = 0x8000;
        public const int WM_TRAYICON = WM_APP + 101;
        public const int WM_SETICON = 0x0080;
        public const int WM_LBUTTONUP = 0x0202;
        public const int WM_LBUTTONDBLCLK = 0x0203;
        public const int WM_RBUTTONUP = 0x0205;
        public const int WM_CONTEXTMENU = 0x007B;

        public const int ICON_SMALL = 0;
        public const int ICON_BIG = 1;
        public const uint IMAGE_ICON = 1;
        public const uint LR_LOADFROMFILE = 0x0010;
        public const uint LR_DEFAULTSIZE = 0x0040;

        public const int SM_CXICON = 11;
        public const int SM_CYICON = 12;
        public const int SM_CXSMICON = 49;
        public const int SM_CYSMICON = 50;

        public const int NIM_ADD = 0x00000000;
        public const int NIM_MODIFY = 0x00000001;
        public const int NIM_DELETE = 0x00000002;
        public const int NIM_SETVERSION = 0x00000004;

        public const int NIF_MESSAGE = 0x00000001;
        public const int NIF_ICON = 0x00000002;
        public const int NIF_TIP = 0x00000004;
        public const int NIF_INFO = 0x00000010;
        public const int NIIF_INFO = 0x00000001;
        public const int NIIF_NOSOUND = 0x00000010;

        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        public const int DWMWA_CAPTION_COLOR = 35;
        public const int DWMWA_TEXT_COLOR = 36;

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        public struct WINDOWPLACEMENT
        {
            public int Length, Flags, ShowCommand;
            public POINT MinPosition, MaxPosition;
            public RECT NormalPosition;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct NOTIFYICONDATA
        {
            public int cbSize;
            public IntPtr hWnd;
            public int uID;
            public int uFlags;
            public int uCallbackMessage;
            public IntPtr hIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szTip;
            public int dwState;
            public int dwStateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string szInfo;
            public int uTimeoutOrVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
            public string szInfoTitle;
            public int dwInfoFlags;
            public Guid guidItem;
            public IntPtr hBalloonIcon;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SetCurrentProcessExplicitAppUserModelID(string AppID);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern bool Shell_NotifyIconW(int dwMessage, ref NOTIFYICONDATA lpData);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindowDpiAwarenessContext(IntPtr hwnd);

        [DllImport("user32.dll")]
        public static extern int GetAwarenessFromDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        public static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        public static extern bool GetWindowPlacement(IntPtr hwnd, ref WINDOWPLACEMENT placement);

        [DllImport("user32.dll")]
        public static extern bool SetWindowPlacement(IntPtr hwnd, ref WINDOWPLACEMENT placement);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr LoadImageW(IntPtr hInst, string name, uint type, int cx, int cy, uint fuLoad);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int nIndex);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern uint RegisterWindowMessageW(string lpString);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("kernel32.dll")]
        public static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetProcessWorkingSetSizeEx(IntPtr hProcess, IntPtr dwMinimumWorkingSetSize, IntPtr dwMaximumWorkingSetSize, uint flags);

        public static WINDOWPLACEMENT ReadPlacement(IntPtr hwnd)
        {
            var p = new WINDOWPLACEMENT { Length = Marshal.SizeOf(typeof(WINDOWPLACEMENT)) };
            if (!GetWindowPlacement(hwnd, ref p)) throw new InvalidOperationException("Cannot read window placement.");
            return p;
        }

        public static void RestorePlacement(IntPtr hwnd, int left, int top, int right, int bottom, bool maximized)
        {
            var p = ReadPlacement(hwnd);
            p.Flags = 0;
            p.ShowCommand = maximized ? 3 : 1;
            p.NormalPosition = new RECT { Left = left, Top = top, Right = right, Bottom = bottom };
            if (!SetWindowPlacement(hwnd, ref p)) throw new InvalidOperationException("Cannot restore window placement.");
        }

        public static void ApplyModernTitleBar(IntPtr hwnd)
        {
            try
            {
                int dark = 0;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
                // #F4F6FA in COLORREF (0x00BBGGRR)
                int captionColor = 0x00FAF6F4;
                DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref captionColor, sizeof(int));
                // #0F172A in COLORREF (0x00BBGGRR)
                int textColor = 0x002A170F;
                DwmSetWindowAttribute(hwnd, DWMWA_TEXT_COLOR, ref textColor, sizeof(int));
            }
            catch { /* Gracefully ignore on older Windows 10 builds */ }
        }

        public static void TrimMemory(bool trimWorkingSet)
        {
            try
            {
                GC.Collect(GC.MaxGeneration, trimWorkingSet ? GCCollectionMode.Forced : GCCollectionMode.Optimized, true);
                if (trimWorkingSet)
                {
                    GC.WaitForPendingFinalizers();
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
                    SetProcessWorkingSetSizeEx(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1), 0);
                }
            }
            catch { }
        }
    }

    #endregion

    #region Data Models & View Models

    internal sealed class AccountInfo
    {
        public string Id = "";
        public bool Stored;
        public bool Active;
        public string Email = "";
        public string Alias = "";
        public string AuthMethod = "";
        public string ProjectId = "";
        public string Region = "";
        public bool IsCloud { get { return string.Equals(AuthMethod, "gcp", StringComparison.OrdinalIgnoreCase); } }
    }

    internal sealed class AccountListData
    {
        public List<AccountInfo> Accounts = new List<AccountInfo>();
        public AccountInfo Current;
    }

    internal sealed class AccountDetailsResult
    {
        public string Email;
        public string Alias;
        public bool Cloud;
        public string Project;
    }

    internal static class Palette
    {
        public static readonly SolidColorBrush BlueSoft = Freeze("#EFF6FF");
        public static readonly SolidColorBrush BlueInk = Freeze("#1D4ED8");
        public static readonly SolidColorBrush BlueAccent = Freeze("#2563EB");
        public static readonly SolidColorBrush VioletSoft = Freeze("#F3EEFF");
        public static readonly SolidColorBrush VioletInk = Freeze("#6D28D9");
        public static readonly SolidColorBrush VioletAccent = Freeze("#7C3AED");
        public static readonly SolidColorBrush SlateSoft = Freeze("#F1F5F9");
        public static readonly SolidColorBrush SlateBorder = Freeze("#CBD5E1");
        public static readonly SolidColorBrush SlateInk = Freeze("#475569");
        public static readonly SolidColorBrush SlateAccent = Freeze("#94A3B8");
        public static readonly SolidColorBrush EmeraldSoft = Freeze("#ECFDF5");
        public static readonly SolidColorBrush EmeraldBorder = Freeze("#A7F3D0");
        public static readonly SolidColorBrush EmeraldInk = Freeze("#047857");
        public static readonly SolidColorBrush EmeraldDot = Freeze("#10B981");
        public static readonly SolidColorBrush AmberSoft = Freeze("#FFFBEB");
        public static readonly SolidColorBrush AmberBorder = Freeze("#FCD34D");
        public static readonly SolidColorBrush AmberInk = Freeze("#B45309");
        public static readonly SolidColorBrush AmberBar = Freeze("#F59E0B");
        public static readonly SolidColorBrush RedSoft = Freeze("#FEF2F2");
        public static readonly SolidColorBrush RedBorder = Freeze("#FCA5A5");
        public static readonly SolidColorBrush RedInk = Freeze("#DC2626");
        public static readonly SolidColorBrush RedBar = Freeze("#EF4444");
        public static readonly SolidColorBrush BarNormal = Freeze("#3B82F6");
        public static readonly SolidColorBrush BarToday = Freeze("#2563EB");
        public static readonly SolidColorBrush BarEmpty = Freeze("#E2E8F0");
        public static readonly SolidColorBrush StatusDefaultBg = Freeze("#EAEFF6");
        public static readonly SolidColorBrush StatusDefaultFg = Freeze("#475569");
        public static readonly SolidColorBrush StatusOkBg = Freeze("#ECFDF5");
        public static readonly SolidColorBrush StatusOkFg = Freeze("#047857");
        public static readonly SolidColorBrush StatusBusyBg = Freeze("#EFF6FF");
        public static readonly SolidColorBrush StatusBusyFg = Freeze("#1D4ED8");

        private static SolidColorBrush Freeze(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }
    }

    public sealed class AccountRowViewModel
    {
        internal AccountInfo Account { get; set; }
        public string Email { get; set; }
        public string Alias { get; set; }
        public string DisplayTitle { get; set; }
        public string DisplaySubtitle { get; set; }
        public string AvatarText { get; set; }
        public Brush AvatarBackground { get; set; }
        public Brush AvatarForeground { get; set; }
        public string Mode { get; set; }
        public Brush ModeBackground { get; set; }
        public Brush ModeForeground { get; set; }
        public string Project { get; set; }
        public string Region { get; set; }
        public string Status { get; set; }
        public Brush StatusBackground { get; set; }
        public Visibility StatusVisibility { get; set; }
        public string CreditBadgeText { get; set; }
        public Brush CreditBadgeBackground { get; set; }
        public Brush CreditBadgeBorder { get; set; }
        public Brush CreditBadgeForeground { get; set; }
        public Visibility CreditBadgeVisibility { get; set; }

        public Visibility CloudPanelVisibility { get; set; }
        public Visibility QuotaPanelVisibility { get; set; }
        public Visibility QuotaButtonVisibility { get; set; }
        public Visibility QuotaDualPillsVisibility { get; set; }
        public Visibility QuotaStateBadgeVisibility { get; set; }
        public string FiveHourText { get; set; }
        public double FiveHourBarWidth { get; set; }
        public Brush FiveHourBg { get; set; }
        public Brush FiveHourBorder { get; set; }
        public Brush FiveHourFg { get; set; }
        public Brush FiveHourBarBrush { get; set; }
        public string WeeklyText { get; set; }
        public double WeeklyBarWidth { get; set; }
        public Brush WeeklyBg { get; set; }
        public Brush WeeklyBorder { get; set; }
        public Brush WeeklyFg { get; set; }
        public Brush WeeklyBarBrush { get; set; }
        public string QuotaStateText { get; set; }
        public Brush QuotaStateBg { get; set; }
        public Brush QuotaStateBorder { get; set; }
        public Brush QuotaStateFg { get; set; }
        public string QuotaSubtext { get; set; }
        public Brush QuotaSubtextFg { get; set; }
        public string QuotaTooltip { get; set; }

        internal static AccountRowViewModel FromAccount(AccountInfo acc, CloudCreditSummary creditSummary = null, SubscriptionQuotaSummary quotaSummary = null)
        {
            bool cloud = acc.IsCloud;
            bool hasAlias = !string.IsNullOrWhiteSpace(acc.Alias);
            string email = acc.Email ?? "";
            string alias = hasAlias ? acc.Alias : "未设置别名";
            string title = hasAlias ? acc.Alias : (string.IsNullOrWhiteSpace(email) ? "(未命名配置)" : email);
            string subtitle = hasAlias ? email : "未设置别名";
            string avatarSource = !string.IsNullOrWhiteSpace(email) ? email : title;
            string avatarText = string.IsNullOrEmpty(avatarSource) ? "A" : avatarSource.Substring(0, 1).ToUpperInvariant();
            var q = quotaSummary ?? new SubscriptionQuotaSummary();

            return new AccountRowViewModel
            {
                Account = acc,
                Email = email,
                Alias = alias,
                DisplayTitle = title,
                DisplaySubtitle = subtitle,
                AvatarText = avatarText,
                AvatarBackground = cloud ? Palette.BlueSoft : Palette.VioletSoft,
                AvatarForeground = cloud ? Palette.BlueInk : Palette.VioletInk,
                Mode = cloud ? "Cloud 计费" : q.PlanBadgeLabel,
                ModeBackground = cloud ? Palette.BlueSoft : Palette.VioletSoft,
                ModeForeground = cloud ? Palette.BlueInk : Palette.VioletInk,
                Project = cloud ? (acc.ProjectId ?? "") : "Google 账号订阅",
                Region = cloud ? (acc.Region ?? "global") : "按账号权益使用",
                Status = acc.Active ? "当前生效" : "",
                StatusBackground = acc.Active ? Palette.EmeraldSoft : Brushes.Transparent,
                StatusVisibility = acc.Active ? Visibility.Visible : Visibility.Collapsed,
                CreditBadgeText = creditSummary != null ? creditSummary.RowBadgeText : "",
                CreditBadgeBackground = creditSummary != null ? creditSummary.RowBadgeBg : Brushes.Transparent,
                CreditBadgeBorder = creditSummary != null ? creditSummary.RowBadgeBorder : Brushes.Transparent,
                CreditBadgeForeground = creditSummary != null ? creditSummary.RowBadgeFg : Brushes.Transparent,
                CreditBadgeVisibility = (cloud && creditSummary != null) ? creditSummary.RowBadgeVisibility : Visibility.Collapsed,
                CloudPanelVisibility = cloud ? Visibility.Visible : Visibility.Collapsed,
                QuotaPanelVisibility = cloud ? Visibility.Collapsed : Visibility.Visible,
                QuotaButtonVisibility = cloud ? Visibility.Collapsed : Visibility.Visible,
                QuotaDualPillsVisibility = cloud ? Visibility.Collapsed : q.QuotaDualPillsVisibility,
                QuotaStateBadgeVisibility = cloud ? Visibility.Collapsed : q.QuotaStateBadgeVisibility,
                FiveHourText = q.FiveHourText,
                FiveHourBarWidth = q.FiveHourBarWidth,
                FiveHourBg = q.FiveHourBg,
                FiveHourBorder = q.FiveHourBorder,
                FiveHourFg = q.FiveHourFg,
                FiveHourBarBrush = q.FiveHourBarBrush,
                WeeklyText = q.WeeklyText,
                WeeklyBarWidth = q.WeeklyBarWidth,
                WeeklyBg = q.WeeklyBg,
                WeeklyBorder = q.WeeklyBorder,
                WeeklyFg = q.WeeklyFg,
                WeeklyBarBrush = q.WeeklyBarBrush,
                QuotaStateText = q.QuotaStateText,
                QuotaStateBg = q.QuotaStateBg,
                QuotaStateBorder = q.QuotaStateBorder,
                QuotaStateFg = q.QuotaStateFg,
                QuotaSubtext = q.QuotaSubtext,
                QuotaSubtextFg = q.QuotaSubtextFg,
                QuotaTooltip = q.QuotaTooltip
            };
        }
    }

    #endregion

    #region Auth Backend & Settings Helper

    internal sealed class AuthService
    {
        public const string DefaultAppVersion = "1.0.2";
        public const string DefaultRepositoryUrl = "https://github.com/unisong/agy-auth";

        public readonly string DeploymentRoot;
        public readonly string AuthBinary;
        public readonly string SettingsPath;
        public readonly string WindowStatePath;
        public readonly string AppIconPath;
        public readonly string TrayIconPath;

        public string AgyBinary = "";
        public string DesktopBinary = "";
        public bool MinimizeToTray = true;
        public string AppVersion = DefaultAppVersion;
        public string AppCommit = "";
        public string RepositoryUrl = DefaultRepositoryUrl;

        private Dictionary<string, object> _rawSettings = new Dictionary<string, object>(StringComparer.Ordinal);
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };

        // Optional hooks for --self-test isolated fake backend
        public Func<AccountListData> TestGetAccounts;
        public Action<string, string> TestSetAlias;
        public Action<string> TestRemoveProfile;

        public AuthService(string deploymentRoot)
        {
            DeploymentRoot = deploymentRoot;
            AuthBinary = Path.Combine(deploymentRoot, @"bin\agy-auth.exe");
            SettingsPath = Path.Combine(deploymentRoot, "settings.json");
            WindowStatePath = Path.Combine(deploymentRoot, "ui-state.json");
            AppIconPath = Path.Combine(deploymentRoot, @"ui\assets\agy-auth.ico");
            TrayIconPath = Path.Combine(deploymentRoot, @"ui\assets\agy-auth-tray.ico");
            LoadSettings();
            LoadAppMetadata();
        }

        private void LoadAppMetadata()
        {
            string version = "";
            string commit = "";
            string repo = "";
            try
            {
                string deployManifest = Path.Combine(DeploymentRoot, "deployment.json");
                if (File.Exists(deployManifest))
                {
                    var d = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(deployManifest, Encoding.UTF8));
                    if (d != null)
                    {
                        version = GetStr(d, "version").Trim();
                        commit = GetStr(d, "commit").Trim();
                        repo = GetStr(d, "repository").Trim();
                    }
                }
            }
            catch { }

            if (string.IsNullOrWhiteSpace(version))
            {
                foreach (var pkgCandidate in new[]
                {
                    Path.Combine(DeploymentRoot, @"source\package.json"),
                    Path.GetFullPath(Path.Combine(DeploymentRoot, @"..\..\package.json"))
                })
                {
                    try
                    {
                        if (File.Exists(pkgCandidate))
                        {
                            var pd = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(pkgCandidate, Encoding.UTF8));
                            if (pd != null)
                            {
                                version = GetStr(pd, "version").Trim();
                                if (!string.IsNullOrWhiteSpace(version)) break;
                            }
                        }
                    }
                    catch { }
                }
            }

            AppVersion = string.IsNullOrWhiteSpace(version) ? DefaultAppVersion : version.TrimStart('v', 'V');
            AppCommit = commit.Length > 7 ? commit.Substring(0, 7) : commit;
            string normalizedRepo = NormalizeGitHubUrl(repo);
            RepositoryUrl = string.IsNullOrWhiteSpace(normalizedRepo) ? DefaultRepositoryUrl : normalizedRepo;
        }

        public static string NormalizeGitHubUrl(string raw)
        {
            string s = (raw ?? "").Trim();
            if (string.IsNullOrEmpty(s)) return "";
            if (s.StartsWith("git+", StringComparison.OrdinalIgnoreCase)) s = s.Substring(4);
            if (s.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
            s = s.TrimEnd('/');
            if (!s.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase)) return "";
            return s;
        }

        public void LoadSettings()
        {
            if (!File.Exists(SettingsPath)) return;
            string raw = File.ReadAllText(SettingsPath, Encoding.UTF8);
            var dict = Json.Deserialize<Dictionary<string, object>>(raw);
            if (dict == null) return;
            _rawSettings = dict;
            AgyBinary = GetStr(dict, "agyBinary");
            DesktopBinary = GetStr(dict, "desktopBinary");
            if (dict.ContainsKey("minimizeToTray") && dict["minimizeToTray"] is bool)
                MinimizeToTray = (bool)dict["minimizeToTray"];
            else
                MinimizeToTray = true;
        }

        public void SaveMinimizeToTray(bool enabled, bool selfTest)
        {
            MinimizeToTray = enabled;
            if (selfTest) return;
            try
            {
                _rawSettings["minimizeToTray"] = enabled;
                string formatted = FormatSimpleJson(_rawSettings);
                File.WriteAllText(SettingsPath, formatted, new UTF8Encoding(false));
            }
            catch { }
        }

        private static string FormatSimpleJson(Dictionary<string, object> map)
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

        public static string ConvertToNativeArgument(string value)
        {
            string escaped = Regex.Replace(value ?? "", @"(\\*)" + "\"", "$1$1\\\"");
            escaped = Regex.Replace(escaped, @"(\\+)$", "$1$1");
            return "\"" + escaped + "\"";
        }

        public static string GetAliasValidationMessage(string alias)
        {
            if (string.IsNullOrEmpty(alias) ||
                !Regex.IsMatch(alias, @"\A[\p{L}0-9][\p{L}0-9_.-]*\z") ||
                Regex.IsMatch(alias, @"\A[0-9]+\z"))
            {
                return "别名以字母、汉字或数字开头，可包含点、下划线和短横线；不能是纯数字。";
            }
            if (Encoding.UTF8.GetByteCount(alias) > 32)
            {
                return "别名不能超过 32 个 UTF-8 字节（一般汉字每个占 3 字节）。";
            }
            return null;
        }

        public Process StartAuthProcess(IEnumerable<string> arguments, IDictionary<string, string> extraEnv = null)
        {
            var args = new List<string> { "--json" };
            args.AddRange(arguments);
            var psi = new ProcessStartInfo
            {
                FileName = AuthBinary,
                Arguments = string.Join(" ", args.Select(ConvertToNativeArgument).ToArray()),
                WorkingDirectory = DeploymentRoot,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                StandardOutputEncoding = new UTF8Encoding(false),
                StandardErrorEncoding = new UTF8Encoding(false)
            };
            psi.EnvironmentVariables["AGY_AUTH_HOME"] = Path.Combine(DeploymentRoot, @"private\accounts");
            psi.EnvironmentVariables["AGY_AUTH_AGY_PATH"] = AgyBinary ?? "";
            psi.EnvironmentVariables["AGY_DESKTOP_BIN"] = DesktopBinary ?? "";
            psi.EnvironmentVariables["AGY_AUTH_NO_UPDATE_CHECK"] = "1";
            if (extraEnv != null)
            {
                foreach (var kv in extraEnv) psi.EnvironmentVariables[kv.Key] = kv.Value;
            }
            var proc = new Process { StartInfo = psi };
            if (!proc.Start()) throw new InvalidOperationException("无法启动 agy-auth。");
            return proc;
        }

        public Dictionary<string, object> InvokeAuthJson(IEnumerable<string> arguments, IDictionary<string, string> extraEnv = null)
        {
            using (var proc = StartAuthProcess(arguments, extraEnv))
            {
                var outTask = proc.StandardOutput.ReadToEndAsync();
                var errTask = proc.StandardError.ReadToEndAsync();
                if (!proc.WaitForExit(70000))
                {
                    try { proc.Kill(); } catch { }
                    throw new TimeoutException("操作超时。若刚才正在切号，请刷新列表并核对客户端状态。");
                }
                string stdout = outTask.GetAwaiter().GetResult();
                errTask.GetAwaiter().GetResult();
                return ParseEnvelopeData(stdout, proc.ExitCode);
            }
        }

        public static Dictionary<string, object> ParseEnvelopeData(string stdout, int exitCode)
        {
            Dictionary<string, object> envelope;
            try
            {
                envelope = Json.Deserialize<Dictionary<string, object>>(stdout);
            }
            catch
            {
                throw new InvalidOperationException("agy-auth 未返回可识别的结果。请运行一键更新或检查客户端路径。");
            }
            if (envelope == null) throw new InvalidOperationException("agy-auth 未返回可识别的结果。");
            var errObj = GetDict(envelope, "error");
            if (exitCode != 0 || errObj != null)
            {
                string msg = errObj != null ? GetStr(errObj, "message") : "操作失败。";
                string hint = errObj != null ? GetStr(errObj, "hint") : "";
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(hint) ? msg : (msg + "\r\n" + hint));
            }
            return GetDict(envelope, "data");
        }

        public AccountListData GetAccounts(IDictionary<string, string> extraEnv = null)
        {
            if (extraEnv == null && TestGetAccounts != null) return TestGetAccounts();
            var data = InvokeAuthJson(new[] { "list", "--no-sync", "--no-usage" }, extraEnv);
            return ParseAccountList(data);
        }

        private static AccountListData ParseAccountList(Dictionary<string, object> data)
        {
            var result = new AccountListData();
            if (data == null) return result;
            var arr = data.ContainsKey("accounts") ? data["accounts"] as IEnumerable : null;
            if (arr != null)
            {
                foreach (var item in arr)
                {
                    var d = item as Dictionary<string, object>;
                    if (d != null) result.Accounts.Add(ParseAccount(d));
                }
            }
            var cur = GetDict(data, "current");
            if (cur != null) result.Current = ParseAccount(cur);
            return result;
        }

        private static AccountInfo ParseAccount(Dictionary<string, object> d)
        {
            return new AccountInfo
            {
                Id = GetStr(d, "id"),
                Stored = GetBool(d, "stored"),
                Active = GetBool(d, "active"),
                Email = GetStr(d, "email"),
                Alias = GetStr(d, "alias"),
                AuthMethod = GetStr(d, "auth_method"),
                ProjectId = GetStr(d, "project_id"),
                Region = GetStr(d, "region")
            };
        }

        public void SetSavedProfileAlias(string profileId, string alias)
        {
            if (TestSetAlias != null) { TestSetAlias(profileId, alias); return; }
            var data = GetAccounts();
            var saved = data.Accounts.Where(a => a.Stored && string.Equals(a.Id, profileId, StringComparison.Ordinal)).ToList();
            if (saved.Count != 1) throw new InvalidOperationException("该配置已不存在或未保存，请刷新列表。");
            if (data.Accounts.Any(a => !string.Equals(a.Id, profileId, StringComparison.Ordinal) && string.Equals(a.Alias, alias, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("此别名已被其他配置使用。");
            var res = InvokeAuthJson(new[] { "alias", "set", profileId, alias });
            if (res == null || !string.Equals(GetStr(res, "id"), profileId, StringComparison.Ordinal) || !string.Equals(GetStr(res, "alias"), alias, StringComparison.Ordinal))
                throw new InvalidOperationException("别名修改结果与目标配置不一致，请刷新列表。");
        }

        public void RemoveSavedProfile(string profileId)
        {
            if (TestRemoveProfile != null) { TestRemoveProfile(profileId); return; }
            var data = GetAccounts();
            var saved = data.Accounts.Where(a => a.Stored && string.Equals(a.Id, profileId, StringComparison.Ordinal)).ToList();
            if (saved.Count != 1) throw new InvalidOperationException("该配置已不存在或未保存，请刷新列表后重试。");
            // Never use --all or --logout.
            var res = InvokeAuthJson(new[] { "remove", "--yes", profileId });
            bool loggedOut = res != null && GetBool(res, "logged_out");
            var removedList = res != null && res.ContainsKey("removed") ? (res["removed"] as IEnumerable) : null;
            var removedDicts = removedList != null ? removedList.OfType<Dictionary<string, object>>().ToList() : new List<Dictionary<string, object>>();
            if (loggedOut || removedDicts.Count != 1 || !string.Equals(GetStr(removedDicts[0], "id"), profileId, StringComparison.Ordinal))
                throw new InvalidOperationException("删除结果与目标配置不一致，请刷新列表核对。");
        }

        public void SaveCurrentCliLogin()
        {
            InvokeAuthJson(new[] { "add", "--target=cli" });
        }

        public CloudBillingSnapshot FetchCloudBilling(string profileId, string bqSpec, int days)
        {
            var args = new List<string> { "billing", "--days", days.ToString() };
            string spec = (bqSpec ?? "").Trim();
            if (!string.IsNullOrEmpty(spec))
            {
                int dots = spec.Count(ch => ch == '.');
                if (dots >= 2 || spec.IndexOf("gcp_billing_export", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    args.Add("--table");
                    args.Add(spec);
                }
                else
                {
                    args.Add("--dataset");
                    args.Add(spec);
                }
            }
            args.Add(profileId);
            var data = InvokeAuthJson(args);
            return CloudCreditsStore.ParseCliBillingReport(data);
        }

        public Dictionary<string, SubscriptionQuotaSnapshot> FetchAllConsumerQuotas()
        {
            var data = InvokeAuthJson(new[] { "usage", "--all", "--consumer" });
            return SubscriptionQuotasStore.ParseBatchCliUsage(data);
        }

        public SubscriptionQuotaSnapshot FetchSingleSubscriptionQuota(AccountInfo acc)
        {
            try
            {
                var args = (acc != null && acc.Stored && !string.IsNullOrWhiteSpace(acc.Id))
                    ? new[] { "usage", acc.Id }
                    : new[] { "usage" };
                var data = InvokeAuthJson(args);
                return SubscriptionQuotasStore.ParseSingleCliUsage(data);
            }
            catch (Exception ex)
            {
                return new SubscriptionQuotaSnapshot
                {
                    UpdatedAt = DateTimeOffset.UtcNow.ToString("O"),
                    UsageError = SubscriptionQuotasStore.ClassifyCliErrorMessage(ex.Message)
                };
            }
        }

        public void StartOfficialDesktop()
        {
            if (string.IsNullOrWhiteSpace(DesktopBinary) || !File.Exists(DesktopBinary))
                throw new FileNotFoundException("未找到 Antigravity 客户端，请修改 settings.json 中的 desktopBinary。");
            Process.Start(new ProcessStartInfo
            {
                FileName = DesktopBinary,
                Arguments = "--remote-debugging-port=0",
                UseShellExecute = true
            });
        }

        public AccountInfo SwitchProfile(string profile)
        {
            if (profile != "-")
            {
                var data = GetAccounts();
                var matches = data.Accounts.Where(a =>
                    string.Equals(a.Id, profile, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a.Alias, profile, StringComparison.OrdinalIgnoreCase)).ToList();
                if (matches.Count != 1)
                    throw new InvalidOperationException("没有找到唯一的配置：" + profile + "。请在账号管理窗口添加账号或设置别名。");
            }
            var res = InvokeAuthJson(new[] { "switch", "--target=all", "--close-desktop", profile });
            bool cliSwitched = res != null && GetBool(res, "cli_switched");
            bool desktopSwitched = res != null && GetBool(res, "desktop_switched");
            var accDict = res != null ? GetDict(res, "account") : null;
            if (!cliSwitched || !desktopSwitched || accDict == null)
                throw new InvalidOperationException("凭据可能已更新，但客户端同步没有完整完成。请刷新列表并核对状态，勿连续重复切换。");
            var switchedAcc = ParseAccount(accDict);
            var current = GetAccounts().Current;
            if (current == null || !string.Equals(current.Id, switchedAcc.Id, StringComparison.Ordinal))
                throw new InvalidOperationException("切换后核对的账号与目标配置不一致。");
            StartOfficialDesktop();
            return switchedAcc;
        }

        public void RemoveLoginWorkspace(string path)
        {
            string allowed = Path.GetFullPath(Path.Combine(DeploymentRoot, @"private\login")) + Path.DirectorySeparatorChar;
            string resolved = Path.GetFullPath(path);
            if (!resolved.StartsWith(allowed, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("拒绝清理登录目录以外的路径。");
            if (Directory.Exists(resolved)) Directory.Delete(resolved, true);
        }

        public string CreateProfileShortcut(AccountInfo account)
        {
            string shortcutDir = Path.Combine(DeploymentRoot, "快捷切号");
            Directory.CreateDirectory(shortcutDir);
            string rawLabel = !string.IsNullOrWhiteSpace(account.Alias) ? account.Alias : account.Email;
            string safeLabel = Regex.Replace(rawLabel ?? "account", @"[<>:""/\\|?*]", "_");
            string shortcutPath = Path.Combine(shortcutDir, safeLabel + " - 切换 Antigravity.lnk");
            string launcherPath = Path.GetFullPath(Path.Combine(DeploymentRoot, @"..\launcher\AntigravityLauncher.exe"));
            string iconLocation = File.Exists(AppIconPath) ? (AppIconPath + ",0") : (DesktopBinary + ",0");

            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(shellType);
            try
            {
                object sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath });
                Type scType = sc.GetType();
                scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { launcherPath });
                scType.InvokeMember("Arguments", BindingFlags.SetProperty, null, sc, new object[] { "switch " + ConvertToNativeArgument(account.Id) });
                scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { DeploymentRoot });
                scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { iconLocation });
                scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
                Marshal.FinalReleaseComObject(sc);
            }
            finally
            {
                Marshal.FinalReleaseComObject(shell);
            }
            return shortcutDir;
        }

        public bool SaveWindowState(IntPtr handle)
        {
            try
            {
                var p = Native.ReadPlacement(handle);
                var b = p.NormalPosition;
                bool maximized = p.ShowCommand == 3 || ((p.Flags & 2) != 0);
                var state = new Dictionary<string, object>
                {
                    { "version", 1 },
                    { "left", b.Left },
                    { "top", b.Top },
                    { "right", b.Right },
                    { "bottom", b.Bottom },
                    { "maximized", maximized }
                };
                File.WriteAllText(WindowStatePath, FormatSimpleJson(state), new UTF8Encoding(false));
                return true;
            }
            catch { return false; }
        }

        public bool RestoreWindowState(IntPtr handle)
        {
            try
            {
                if (!File.Exists(WindowStatePath)) return false;
                var state = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(WindowStatePath, Encoding.UTF8));
                if (state == null) return false;
                if (GetInt(state, "version") != 1) return false;
                if (!state.ContainsKey("maximized") || !(state["maximized"] is bool)) return false;
                int left = GetInt(state, "left"), top = GetInt(state, "top"), right = GetInt(state, "right"), bottom = GetInt(state, "bottom");
                if (Math.Abs(left) > 1000000 || Math.Abs(top) > 1000000 || Math.Abs(right) > 1000000 || Math.Abs(bottom) > 1000000) return false;
                if ((right - left) < 200 || (bottom - top) < 150) return false;
                Native.RestorePlacement(handle, left, top, right, bottom, (bool)state["maximized"]);
                return true;
            }
            catch { return false; }
        }

        private static string GetStr(Dictionary<string, object> d, string k)
        {
            object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : "";
        }

        private static bool GetBool(Dictionary<string, object> d, string k)
        {
            object v; return d.TryGetValue(k, out v) && v is bool && (bool)v;
        }

        private static int GetInt(Dictionary<string, object> d, string k)
        {
            object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToInt32(v) : 0;
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> d, string k)
        {
            object v; return d.TryGetValue(k, out v) ? v as Dictionary<string, object> : null;
        }
    }

    #endregion

    #region Native Win32 Tray Icon Controller (Zero WinForms Dependency)

    internal sealed class TrayController : IDisposable
    {
        private readonly Window _window;
        private readonly string _trayIconPath;
        private readonly string _fallbackIconPath;
        private readonly Action _onLeftClick;
        private readonly Func<ContextMenu> _menuFactory;

        private IntPtr _hwnd;
        private IntPtr _hTrayIcon;
        private HwndSource _hwndSource;
        private uint _taskbarCreatedMsg;
        private bool _added;
        private bool _disposed;
        private string _currentTip = "Antigravity 账号管理";
        private ContextMenu _activeMenu;

        public bool IsActive { get { return _added; } }

        public TrayController(Window window, string trayIconPath, string fallbackIconPath, Action onLeftClick, Func<ContextMenu> menuFactory)
        {
            _window = window;
            _trayIconPath = trayIconPath;
            _fallbackIconPath = fallbackIconPath;
            _onLeftClick = onLeftClick;
            _menuFactory = menuFactory;
            _taskbarCreatedMsg = Native.RegisterWindowMessageW("TaskbarCreated");
        }

        public void Attach(IntPtr hwnd)
        {
            _hwnd = hwnd;
            _hwndSource = HwndSource.FromHwnd(hwnd);
            if (_hwndSource != null) _hwndSource.AddHook(WndProc);
            LoadTrayHandle();
        }

        private void LoadTrayHandle()
        {
            if (_hTrayIcon != IntPtr.Zero) return;
            string path = File.Exists(_trayIconPath) ? _trayIconPath : _fallbackIconPath;
            if (!File.Exists(path)) return;
            int cx = Native.GetSystemMetrics(Native.SM_CXSMICON);
            int cy = Native.GetSystemMetrics(Native.SM_CYSMICON);
            if (cx <= 0) cx = 16;
            if (cy <= 0) cy = 16;
            _hTrayIcon = Native.LoadImageW(IntPtr.Zero, path, Native.IMAGE_ICON, cx, cy, Native.LR_LOADFROMFILE);
        }

        public void Show()
        {
            if (_disposed || _hwnd == IntPtr.Zero || _added) return;
            LoadTrayHandle();
            var data = CreateData(Native.NIF_MESSAGE | Native.NIF_ICON | Native.NIF_TIP);
            if (Native.Shell_NotifyIconW(Native.NIM_ADD, ref data))
            {
                _added = true;
            }
        }

        public void Hide()
        {
            if (!_added || _hwnd == IntPtr.Zero) return;
            var data = CreateData(0);
            Native.Shell_NotifyIconW(Native.NIM_DELETE, ref data);
            _added = false;
        }

        public void UpdateTooltip(string tip)
        {
            if (string.IsNullOrEmpty(tip)) tip = "Antigravity 账号管理";
            if (tip.Length > 127) tip = tip.Substring(0, 127);
            _currentTip = tip;
            if (!_added || _hwnd == IntPtr.Zero) return;
            var data = CreateData(Native.NIF_TIP);
            Native.Shell_NotifyIconW(Native.NIM_MODIFY, ref data);
        }

        public void ShowBalloon(string title, string message)
        {
            if (!_added || _hwnd == IntPtr.Zero) return;
            var data = CreateData(Native.NIF_INFO);
            data.szInfoTitle = title.Length > 63 ? title.Substring(0, 63) : title;
            data.szInfo = message.Length > 255 ? message.Substring(0, 255) : message;
            data.dwInfoFlags = Native.NIIF_INFO | Native.NIIF_NOSOUND;
            Native.Shell_NotifyIconW(Native.NIM_MODIFY, ref data);
        }

        private Native.NOTIFYICONDATA CreateData(int flags)
        {
            return new Native.NOTIFYICONDATA
            {
                cbSize = Marshal.SizeOf(typeof(Native.NOTIFYICONDATA)),
                hWnd = _hwnd,
                uID = 1,
                uFlags = flags,
                uCallbackMessage = Native.WM_TRAYICON,
                hIcon = _hTrayIcon,
                szTip = _currentTip
            };
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (_taskbarCreatedMsg != 0 && (uint)msg == _taskbarCreatedMsg)
            {
                if (_added)
                {
                    _added = false;
                    Show();
                }
                return IntPtr.Zero;
            }
            if (msg == Native.WM_TRAYICON)
            {
                int mouseMsg = lParam.ToInt32() & 0xFFFF;
                if (mouseMsg == Native.WM_LBUTTONUP || mouseMsg == Native.WM_LBUTTONDBLCLK)
                {
                    if (_activeMenu != null) _activeMenu.IsOpen = false;
                    _window.Dispatcher.BeginInvoke(_onLeftClick);
                    handled = true;
                }
                else if (mouseMsg == Native.WM_RBUTTONUP || mouseMsg == Native.WM_CONTEXTMENU)
                {
                    _window.Dispatcher.BeginInvoke(new Action(ShowContextMenu));
                    handled = true;
                }
            }
            return IntPtr.Zero;
        }

        private void ShowContextMenu()
        {
            if (_disposed) return;
            if (_activeMenu != null) _activeMenu.IsOpen = false;
            _activeMenu = _menuFactory();
            if (_activeMenu == null) return;
            // Calling SetForegroundWindow ensures clicking outside dismisses the WPF ContextMenu reliably.
            Native.SetForegroundWindow(_hwnd);
            _activeMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            _activeMenu.IsOpen = true;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Hide();
            if (_hwndSource != null)
            {
                _hwndSource.RemoveHook(WndProc);
                _hwndSource = null;
            }
            if (_hTrayIcon != IntPtr.Zero)
            {
                Native.DestroyIcon(_hTrayIcon);
                _hTrayIcon = IntPtr.Zero;
            }
        }
    }

    #endregion

    #region Main Application & UI Controller

    internal sealed class ManagerApp
    {
        private readonly AuthService _auth;
        private readonly CloudCreditsStore _creditsStore;
        private readonly SubscriptionQuotasStore _quotasStore;
        private readonly bool _selfTest;

        private Window _mainWindow;
        private ListBox _accountList;
        private CheckBox _minimizeToggle;
        private RadioButton _filterAll;
        private RadioButton _filterConsumer;
        private RadioButton _filterCloud;

        private Button _switchBtn;
        private Button _previousBtn;
        private Button _addBtn;
        private Button _saveBtn;
        private Button _refreshBtn;
        private Button _shortcutBtn;
        private Button _removeBtn;
        private Button _editAliasBtn;
        private Button _creditsBtn;
        private Button _currentCreditOpenBtn;
        private Button _currentQuotaOpenBtn;
        private Button _checkUpdateBtn;
        private TextBlock _checkUpdateText;
        private Button[] _allButtons;

        private TrayController _tray;
        private AccountListData _latestData = new AccountListData();
        private string _activeFilter = "all";
        private bool _busy;
        private bool _forceExit;
        private bool _trayBalloonShown;
        private bool _isHiddenToTray;

        private ImageSource _cachedWindowIcon;
        private IntPtr _hBigIcon = IntPtr.Zero;
        private IntPtr _hSmallIcon = IntPtr.Zero;
        private DispatcherTimer _statusResetTimer;
        private DispatcherTimer _cloudAutoSyncTimer;
        private bool _cloudAutoSyncRunning;
        private DispatcherTimer _quotaAutoSyncTimer;
        private bool _quotaAutoSyncRunning;
        private DispatcherTimer _updateAutoCheckTimer;
        private bool _updateRunning;
        private OnlineReleaseInfo _availableRelease;
        private readonly string _updatedToVersion;
        private readonly bool _checkUpdateOnStart;
        private readonly HashSet<string> _warnedAccountIds = new HashSet<string>(StringComparer.Ordinal);

        public ManagerApp(AuthService auth, bool selfTest, string updatedToVersion = "", bool checkUpdateOnStart = false)
        {
            _auth = auth;
            _selfTest = selfTest;
            _updatedToVersion = (updatedToVersion ?? "").Trim();
            _checkUpdateOnStart = checkUpdateOnStart;
            _creditsStore = new CloudCreditsStore(auth.DeploymentRoot, selfTest);
            _quotasStore = new SubscriptionQuotasStore(auth.DeploymentRoot, selfTest);
            LoadWindowIcons();
        }

        private void LoadWindowIcons()
        {
            string iconPath = File.Exists(_auth.AppIconPath) ? _auth.AppIconPath : null;
            if (iconPath == null) return;
            try
            {
                using (var stream = File.OpenRead(iconPath))
                {
                    var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    // Pick the sharpest frame <= 48px (ideal for 100%-200% DPI title bar without wasting RAM on 256px)
                    var frame = decoder.Frames.Where(f => f.PixelWidth <= 48).OrderByDescending(f => f.PixelWidth).FirstOrDefault()
                                ?? decoder.Frames.OrderByDescending(f => f.PixelWidth).FirstOrDefault();
                    if (frame != null)
                    {
                        frame.Freeze();
                        _cachedWindowIcon = frame;
                    }
                }
                int bigCx = Native.GetSystemMetrics(Native.SM_CXICON);
                int smallCx = Native.GetSystemMetrics(Native.SM_CXSMICON);
                _hBigIcon = Native.LoadImageW(IntPtr.Zero, iconPath, Native.IMAGE_ICON, bigCx > 0 ? bigCx : 32, bigCx > 0 ? bigCx : 32, Native.LR_LOADFROMFILE);
                _hSmallIcon = Native.LoadImageW(IntPtr.Zero, iconPath, Native.IMAGE_ICON, smallCx > 0 ? smallCx : 16, smallCx > 0 ? smallCx : 16, Native.LR_LOADFROMFILE);
            }
            catch { }
        }

        public void CleanupNativeResources()
        {
            if (_updateAutoCheckTimer != null) { _updateAutoCheckTimer.Stop(); _updateAutoCheckTimer = null; }
            if (_quotaAutoSyncTimer != null) { _quotaAutoSyncTimer.Stop(); _quotaAutoSyncTimer = null; }
            if (_cloudAutoSyncTimer != null) { _cloudAutoSyncTimer.Stop(); _cloudAutoSyncTimer = null; }
            if (_statusResetTimer != null) { _statusResetTimer.Stop(); _statusResetTimer = null; }
            if (_tray != null) { _tray.Dispose(); _tray = null; }
            if (_hBigIcon != IntPtr.Zero) { Native.DestroyIcon(_hBigIcon); _hBigIcon = IntPtr.Zero; }
            if (_hSmallIcon != IntPtr.Zero) { Native.DestroyIcon(_hSmallIcon); _hSmallIcon = IntPtr.Zero; }
        }

        private Window LoadWindow(string xamlName)
        {
            string path = Path.Combine(Path.Combine(_auth.DeploymentRoot, "ui"), xamlName + ".xaml");
            var ctx = new ParserContext { BaseUri = new Uri(path) };
            Window window;
            using (var fs = File.OpenRead(path))
            {
                window = (Window)XamlReader.Load(fs, ctx);
            }
            if (_cachedWindowIcon != null) window.Icon = _cachedWindowIcon;
            window.SourceInitialized += delegate
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                Native.ApplyModernTitleBar(hwnd);
                if (_hBigIcon != IntPtr.Zero) Native.SendMessage(hwnd, Native.WM_SETICON, new IntPtr(Native.ICON_BIG), _hBigIcon);
                if (_hSmallIcon != IntPtr.Zero) Native.SendMessage(hwnd, Native.WM_SETICON, new IntPtr(Native.ICON_SMALL), _hSmallIcon);
            };
            return window;
        }

        public void InitializeMainWindow()
        {
            _mainWindow = LoadWindow("Main");

            // Load BrandIcon with low decode size to minimize bitmap RAM
            var brandImage = _mainWindow.FindName("BrandIcon") as Image;
            string pngPath = Path.Combine(_auth.DeploymentRoot, @"ui\assets\agy-auth.png");
            if (brandImage != null && File.Exists(pngPath))
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(pngPath);
                bmp.DecodePixelWidth = 80;
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
                brandImage.Source = bmp;
            }

            var versionText = _mainWindow.FindName("AppVersionText") as TextBlock;
            var versionBadge = _mainWindow.FindName("AppVersionBadge") as FrameworkElement;
            if (versionText != null) versionText.Text = "v" + _auth.AppVersion;
            if (versionBadge != null)
            {
                versionBadge.ToolTip = string.IsNullOrWhiteSpace(_auth.AppCommit)
                    ? ("Antigravity 账号切换中心 v" + _auth.AppVersion + " · 点击检查在线更新")
                    : string.Format("Antigravity 账号切换中心 v{0}（构建 {1}） · 点击检查在线更新", _auth.AppVersion, _auth.AppCommit);
                versionBadge.MouseLeftButtonUp += async delegate(object s, MouseButtonEventArgs e)
                {
                    if (e.Handled || _selfTest || _busy || _updateRunning) return;
                    e.Handled = true;
                    await CheckAndInstallUpdateAsync(manual: true);
                };
            }
            _checkUpdateBtn = _mainWindow.FindName("CheckUpdateButton") as Button;
            _checkUpdateText = _mainWindow.FindName("CheckUpdateText") as TextBlock;
            if (_checkUpdateBtn != null)
            {
                _checkUpdateBtn.Click += async delegate { await CheckAndInstallUpdateAsync(manual: true); };
            }
            var githubBtn = _mainWindow.FindName("GitHubLinkButton") as Button;
            if (githubBtn != null)
            {
                githubBtn.ToolTip = "打开 GitHub 仓库：" + _auth.RepositoryUrl;
                githubBtn.Click += delegate
                {
                    if (_selfTest) return;
                    string url = AuthService.NormalizeGitHubUrl(_auth.RepositoryUrl);
                    if (string.IsNullOrEmpty(url)) url = AuthService.DefaultRepositoryUrl;
                    try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); }
                    catch (Exception ex) { MessageBox.Show(_mainWindow, "无法打开浏览器：" + ex.Message, "打开失败", MessageBoxButton.OK, MessageBoxImage.Warning); }
                };
            }

            _accountList = (ListBox)_mainWindow.FindName("AccountList");
            _minimizeToggle = (CheckBox)_mainWindow.FindName("MinimizeToTrayToggle");
            _filterAll = (RadioButton)_mainWindow.FindName("FilterAll");
            _filterConsumer = (RadioButton)_mainWindow.FindName("FilterConsumer");
            _filterCloud = (RadioButton)_mainWindow.FindName("FilterCloud");

            _switchBtn = (Button)_mainWindow.FindName("SwitchButton");
            _previousBtn = (Button)_mainWindow.FindName("PreviousButton");
            _addBtn = (Button)_mainWindow.FindName("AddButton");
            _saveBtn = (Button)_mainWindow.FindName("SaveButton");
            _refreshBtn = (Button)_mainWindow.FindName("RefreshButton");
            _shortcutBtn = (Button)_mainWindow.FindName("ShortcutButton");
            _removeBtn = (Button)_mainWindow.FindName("RemoveButton");
            _editAliasBtn = (Button)_mainWindow.FindName("EditAliasButton");
            _creditsBtn = (Button)_mainWindow.FindName("CreditsButton");
            _currentCreditOpenBtn = _mainWindow.FindName("CurrentCreditOpenButton") as Button;
            _currentQuotaOpenBtn = _mainWindow.FindName("CurrentQuotaOpenButton") as Button;
            _allButtons = new[] { _switchBtn, _previousBtn, _addBtn, _saveBtn, _refreshBtn, _shortcutBtn, _removeBtn, _editAliasBtn, _creditsBtn };

            _minimizeToggle.IsChecked = _auth.MinimizeToTray;
            _minimizeToggle.Checked += delegate { OnMinimizeToggleChanged(true); };
            _minimizeToggle.Unchecked += delegate { OnMinimizeToggleChanged(false); };

            _filterAll.Checked += delegate { _activeFilter = "all"; ApplyListFilter(); };
            _filterConsumer.Checked += delegate { _activeFilter = "consumer"; ApplyListFilter(); };
            _filterCloud.Checked += delegate { _activeFilter = "gcp"; ApplyListFilter(); };

            _accountList.SelectionChanged += delegate { UpdateSelectionState(); };
            _accountList.PreviewMouseRightButtonDown += OnAccountListRightClick;
            _accountList.ContextMenuOpening += OnAccountListContextMenuOpening;
            _accountList.ContextMenu = BuildRowContextMenu();
            _accountList.AddHandler(Button.ClickEvent, new RoutedEventHandler(OnAccountListButtonClick));

            _switchBtn.Click += async delegate { await SwitchSelectedAsync(); };
            _previousBtn.Click += async delegate { await SwitchPreviousAsync(); };
            _addBtn.Click += async delegate { await AddAccountFlowAsync(); };
            _saveBtn.Click += async delegate { await RunAsyncOperation("正在保存当前登录…", "✓ 已保存当前登录", () => _auth.SaveCurrentCliLogin()); };
            _refreshBtn.Click += async delegate { await RefreshAccountsAsync(showToast: true); };
            _shortcutBtn.Click += async delegate { await CreateShortcutAsync(); };
            _removeBtn.Click += async delegate { await RemoveSelectedFlowAsync(); };
            _editAliasBtn.Click += delegate { EditSelectedAliasFlow(); };
            _creditsBtn.Click += delegate { OpenSelectedAccountDetails(); };
            if (_currentCreditOpenBtn != null)
            {
                _currentCreditOpenBtn.Click += delegate
                {
                    if (_latestData.Current != null && _latestData.Current.IsCloud)
                        OpenCloudCreditsForAccount(_latestData.Current);
                };
            }
            var creditStripPanel = _mainWindow.FindName("CurrentCreditStrip") as FrameworkElement;
            if (creditStripPanel != null)
            {
                creditStripPanel.Cursor = Cursors.Hand;
                creditStripPanel.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    if (e.Handled || _busy) return;
                    if (_latestData.Current != null && _latestData.Current.IsCloud)
                    {
                        e.Handled = true;
                        OpenCloudCreditsForAccount(_latestData.Current);
                    }
                };
            }
            if (_currentQuotaOpenBtn != null)
            {
                _currentQuotaOpenBtn.Click += delegate
                {
                    if (_latestData.Current != null && !_latestData.Current.IsCloud)
                        OpenSubscriptionQuotaForAccount(_latestData.Current);
                };
            }
            var quotaStripPanel = _mainWindow.FindName("CurrentQuotaStrip") as FrameworkElement;
            if (quotaStripPanel != null)
            {
                quotaStripPanel.Cursor = Cursors.Hand;
                quotaStripPanel.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    if (e.Handled || _busy) return;
                    if (_latestData.Current != null && !_latestData.Current.IsCloud)
                    {
                        e.Handled = true;
                        OpenSubscriptionQuotaForAccount(_latestData.Current);
                    }
                };
            }

            _tray = new TrayController(_mainWindow, _auth.TrayIconPath, _auth.AppIconPath, RestoreFromTray, BuildTrayContextMenu);

            if (!_selfTest && File.Exists(_auth.WindowStatePath))
            {
                _mainWindow.WindowStartupLocation = WindowStartupLocation.Manual;
            }

            _mainWindow.SourceInitialized += delegate
            {
                var hwnd = new WindowInteropHelper(_mainWindow).Handle;
                if (!_selfTest && File.Exists(_auth.WindowStatePath))
                {
                    if (!_auth.RestoreWindowState(hwnd))
                        _mainWindow.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                }
                if (!_selfTest)
                {
                    _tray.Attach(hwnd);
                    if (_auth.MinimizeToTray) _tray.Show();
                }
            };

            _mainWindow.Closing += OnMainWindowClosing;
            _mainWindow.StateChanged += delegate
            {
                if (_mainWindow.WindowState == WindowState.Minimized) Native.TrimMemory(true);
            };
            _mainWindow.PreviewKeyDown += async delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.F5 && !_busy)
                {
                    e.Handled = true;
                    await RefreshAccountsAsync(showToast: true);
                }
                else if (e.Key == Key.Q && Keyboard.Modifiers == ModifierKeys.Control)
                {
                    e.Handled = true;
                    ExitApplication();
                }
            };
        }

        private void OnMinimizeToggleChanged(bool enabled)
        {
            _auth.SaveMinimizeToTray(enabled, _selfTest);
            if (!_selfTest && _tray != null)
            {
                if (enabled) _tray.Show();
                else if (!_isHiddenToTray) _tray.Hide();
            }
            SetStatusPill(enabled ? "✓ 已开启：关闭窗口时缩小到系统托盘" : "已关闭：点击关闭将直接退出程序", true);
        }

        private void OnMainWindowClosing(object sender, CancelEventArgs e)
        {
            var hwnd = new WindowInteropHelper(_mainWindow).Handle;
            if (!_selfTest && hwnd != IntPtr.Zero)
            {
                _auth.SaveWindowState(hwnd);
            }
            if (!_forceExit && _auth.MinimizeToTray)
            {
                e.Cancel = true;
                _isHiddenToTray = true;
                if (!_selfTest && _tray != null)
                {
                    _tray.Show();
                    if (!_trayBalloonShown)
                    {
                        _trayBalloonShown = true;
                        _tray.ShowBalloon("Antigravity 账号管理已最小化到托盘", "单击托盘图标可恢复主窗口，右键可快速切号或彻底退出。");
                    }
                }
                _mainWindow.Hide();
                // Aggressively release working set after hiding to tray to keep standby RAM minimal.
                var trimTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                trimTimer.Tick += delegate
                {
                    trimTimer.Stop();
                    if (_isHiddenToTray) Native.TrimMemory(true);
                };
                trimTimer.Start();
                return;
            }
            if (_tray != null) _tray.Hide();
        }

        public void RestoreFromTray()
        {
            RestoreFromTray(true);
        }

        public void RestoreFromTray(bool triggerRefresh)
        {
            if (_mainWindow == null) return;
            _isHiddenToTray = false;
            if (!_mainWindow.IsVisible) _mainWindow.Show();
            if (_mainWindow.WindowState == WindowState.Minimized) _mainWindow.WindowState = WindowState.Normal;
            _mainWindow.Activate();
            _mainWindow.Topmost = true;
            _mainWindow.Topmost = false;
            _mainWindow.Focus();
            if (triggerRefresh && !_busy && !_selfTest)
            {
                var _ = RefreshAccountsAsync(showToast: false);
                var __ = AutoSyncSubscriptionQuotasAsync(force: false);
            }
        }

        private void ExitApplication()
        {
            _forceExit = true;
            _isHiddenToTray = false;
            if (_tray != null) _tray.Hide();
            _mainWindow.Close();
        }

        #region Context Menus (Row & System Tray)

        private static Button FindVisualChildButton(DependencyObject root)
        {
            if (root == null) return null;
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                var btn = child as Button;
                if (btn != null && btn.Visibility == Visibility.Visible && btn.Tag is AccountRowViewModel) return btn;
                var nested = FindVisualChildButton(child);
                if (nested != null) return nested;
            }
            return null;
        }

        private void OnAccountListButtonClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            var dep = e.OriginalSource as DependencyObject;
            Button btn = dep as Button;
            while (btn == null && dep != null)
            {
                dep = VisualTreeHelper.GetParent(dep);
                btn = dep as Button;
            }
            var row = btn != null ? btn.Tag as AccountRowViewModel : null;
            if (row == null || row.Account == null) return;
            e.Handled = true;
            _accountList.SelectedItem = row;
            if (row.Account.IsCloud) OpenCloudCreditsForAccount(row.Account);
            else OpenSubscriptionQuotaForAccount(row.Account);
        }

        private void OnAccountListRightClick(object sender, MouseButtonEventArgs e)
        {
            var dep = e.OriginalSource as DependencyObject;
            while (dep != null && !(dep is ListBoxItem)) dep = VisualTreeHelper.GetParent(dep);
            var item = dep as ListBoxItem;
            if (item != null) item.IsSelected = true;
        }

        private void OnAccountListContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var row = _accountList.SelectedItem as AccountRowViewModel;
            if (row == null || _busy) { e.Handled = true; return; }
            _accountList.ContextMenu = BuildRowContextMenu(row);
        }

        private ContextMenu BuildRowContextMenu(AccountRowViewModel row = null)
        {
            var menu = new ContextMenu();
            if (_mainWindow != null && _mainWindow.Resources.MergedDictionaries.Count > 0)
                menu.Resources.MergedDictionaries.Add(_mainWindow.Resources.MergedDictionaries[0]);
            if (row == null) return menu;

            var switchItem = new MenuItem { Header = "切换并启动此账号", FontWeight = FontWeights.SemiBold };
            switchItem.Click += async delegate { await SwitchSelectedAsync(); };
            menu.Items.Add(switchItem);

            if (row.Account.IsCloud)
            {
                var creditsItem = new MenuItem { Header = "查看赠金余额与历史消耗…" };
                creditsItem.Click += delegate { OpenCloudCreditsForAccount(row.Account); };
                menu.Items.Add(creditsItem);
            }
            else
            {
                var quotaItem = new MenuItem { Header = "查看 5h 与周限额详情…" };
                quotaItem.Click += delegate { OpenSubscriptionQuotaForAccount(row.Account); };
                menu.Items.Add(quotaItem);
            }

            var aliasItem = new MenuItem { Header = "修改别名", IsEnabled = row.Account.Stored };
            aliasItem.Click += delegate { EditSelectedAliasFlow(); };
            menu.Items.Add(aliasItem);

            var copyItem = new MenuItem { Header = "复制邮箱地址", IsEnabled = !string.IsNullOrWhiteSpace(row.Email) };
            copyItem.Click += delegate
            {
                try { Clipboard.SetText(row.Email); SetStatusPill("✓ 已复制邮箱：" + row.Email, true); } catch { }
            };
            menu.Items.Add(copyItem);

            var scItem = new MenuItem { Header = "生成一键入口" };
            scItem.Click += async delegate { await CreateShortcutAsync(); };
            menu.Items.Add(scItem);

            menu.Items.Add(new Separator());

            var delItem = new MenuItem { Header = "删除此配置…", IsEnabled = row.Account.Stored };
            delItem.Foreground = new SolidColorBrush(Color.FromRgb(0xDC, 0x26, 0x26));
            delItem.Click += async delegate { await RemoveSelectedFlowAsync(); };
            menu.Items.Add(delItem);

            return menu;
        }

        private ContextMenu BuildTrayContextMenu()
        {
            var menu = new ContextMenu();
            if (_mainWindow != null && _mainWindow.Resources.MergedDictionaries.Count > 0)
                menu.Resources.MergedDictionaries.Add(_mainWindow.Resources.MergedDictionaries[0]);

            string curLabel = "当前：未检测到登录";
            if (_latestData.Current != null)
            {
                string mode = _latestData.Current.IsCloud ? "Cloud" : "订阅";
                string name = !string.IsNullOrWhiteSpace(_latestData.Current.Alias) ? _latestData.Current.Alias : _latestData.Current.Email;
                curLabel = "当前：" + name + " (" + mode + ")";
            }
            menu.Items.Add(new MenuItem { Header = curLabel, IsEnabled = false });
            menu.Items.Add(new Separator());

            var openItem = new MenuItem { Header = "打开主界面", FontWeight = FontWeights.SemiBold };
            openItem.Click += delegate { RestoreFromTray(); };
            menu.Items.Add(openItem);

            if (_latestData.Accounts.Count > 0)
            {
                menu.Items.Add(new Separator());
                foreach (var acc in _latestData.Accounts)
                {
                    var captured = acc;
                    string label = !string.IsNullOrWhiteSpace(acc.Alias) ? acc.Alias : acc.Email;
                    string tag;
                    if (acc.IsCloud)
                    {
                        var csum = CloudCreditSummary.Compute(_creditsStore.Get(acc.Id), acc);
                        tag = csum.IsConfigured
                            ? ("Cloud · 余 " + CloudCreditSummary.FormatCompactMoney(csum.Remaining, csum.Currency))
                            : "Cloud";
                    }
                    else
                    {
                        var qsum = SubscriptionQuotaSummary.Compute(_quotasStore.Get(SubscriptionQuotasStore.CacheKey(acc)), acc);
                        tag = qsum.TrayTag;
                    }
                    var item = new MenuItem
                    {
                        Header = label,
                        InputGestureText = tag,
                        IsChecked = acc.Active,
                        IsEnabled = !_busy
                    };
                    item.Click += async delegate
                    {
                        await RunAsyncOperation("正在切换到 " + label + "…", "✓ 已切换到 " + label, () => _auth.SwitchProfile(captured.Id));
                    };
                    menu.Items.Add(item);
                }
            }

            menu.Items.Add(new Separator());

            var prevItem = new MenuItem { Header = "切回上个账号", IsEnabled = !_busy };
            prevItem.Click += async delegate { await SwitchPreviousAsync(); };
            menu.Items.Add(prevItem);

            var refreshItem = new MenuItem { Header = "刷新账号状态", IsEnabled = !_busy };
            refreshItem.Click += async delegate { await RefreshAccountsAsync(showToast: false); };
            menu.Items.Add(refreshItem);

            string updateMenuHeader = _availableRelease != null
                ? ("立即更新至 v" + _availableRelease.Version)
                : "检查在线更新";
            var updateItem = new MenuItem { Header = updateMenuHeader, IsEnabled = !_busy && !_updateRunning };
            updateItem.Click += delegate
            {
                RestoreFromTray(false);
                var _ = CheckAndInstallUpdateAsync(manual: true);
            };
            menu.Items.Add(updateItem);

            menu.Items.Add(new Separator());

            var trayToggle = new MenuItem { Header = "关闭时缩小到托盘", IsChecked = _auth.MinimizeToTray };
            trayToggle.Click += delegate
            {
                bool next = !_auth.MinimizeToTray;
                _minimizeToggle.IsChecked = next;
            };
            menu.Items.Add(trayToggle);

            menu.Items.Add(new Separator());

            var exitItem = new MenuItem { Header = "退出程序" };
            exitItem.Click += delegate { ExitApplication(); };
            menu.Items.Add(exitItem);

            return menu;
        }

        #endregion

        #region UI State & Rendering

        private void SetStatusPill(string text, bool highlightSuccess = false, bool highlightBusy = false)
        {
            var pill = _mainWindow.FindName("StatusPill") as Border;
            var hint = _mainWindow.FindName("SelectionHint") as TextBlock;
            if (hint != null) hint.Text = text;
            if (pill != null && hint != null)
            {
                if (highlightBusy)
                {
                    pill.Background = Palette.StatusBusyBg;
                    hint.Foreground = Palette.StatusBusyFg;
                }
                else if (highlightSuccess)
                {
                    pill.Background = Palette.StatusOkBg;
                    hint.Foreground = Palette.StatusOkFg;
                    if (_statusResetTimer == null)
                    {
                        _statusResetTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.2) };
                        _statusResetTimer.Tick += delegate { _statusResetTimer.Stop(); UpdateSelectionState(); };
                    }
                    _statusResetTimer.Stop();
                    _statusResetTimer.Start();
                }
                else
                {
                    pill.Background = Palette.StatusDefaultBg;
                    hint.Foreground = Palette.StatusDefaultFg;
                }
            }
        }

        private void UpdateSelectionState()
        {
            var selected = _accountList.SelectedItem as AccountRowViewModel;
            _switchBtn.IsEnabled = !_busy && selected != null;
            _shortcutBtn.IsEnabled = !_busy && selected != null;
            _removeBtn.IsEnabled = !_busy && selected != null && selected.Account.Stored;
            _editAliasBtn.IsEnabled = _removeBtn.IsEnabled;
            _creditsBtn.IsEnabled = !_busy && selected != null;
            _creditsBtn.Content = (selected != null && !selected.Account.IsCloud) ? "限额详情" : "赠金与消耗";
            _previousBtn.IsEnabled = !_busy;
            _addBtn.IsEnabled = !_busy;
            _saveBtn.IsEnabled = !_busy;
            _refreshBtn.IsEnabled = !_busy;
            if (_checkUpdateBtn != null) _checkUpdateBtn.IsEnabled = !_busy && !_updateRunning;

            if (_updateRunning)
                return;
            if (_busy)
                SetStatusPill("正在处理，请稍候…", highlightBusy: true);
            else if (selected != null)
                SetStatusPill("已选择：" + selected.DisplayTitle);
            else
                SetStatusPill("请先选择一个配置");
        }

        public void SetAccountList(AccountListData data)
        {
            _latestData = data ?? new AccountListData();
            ApplyListFilter();
            UpdateCurrentCard(_latestData.Current);
            UpdateTrayTooltip();
        }

        private void ApplyListFilter()
        {
            var prevSelected = _accountList.SelectedItem as AccountRowViewModel;
            string selectedId = prevSelected != null ? prevSelected.Account.Id : null;

            IEnumerable<AccountInfo> filtered = _latestData.Accounts;
            if (_activeFilter == "gcp") filtered = filtered.Where(a => a.IsCloud);
            else if (_activeFilter == "consumer") filtered = filtered.Where(a => !a.IsCloud);

            var rows = filtered.Select(a => AccountRowViewModel.FromAccount(
                a,
                a.IsCloud ? CloudCreditSummary.Compute(_creditsStore.Get(a.Id), a) : null,
                a.IsCloud ? null : SubscriptionQuotaSummary.Compute(_quotasStore.Get(SubscriptionQuotasStore.CacheKey(a)), a)
            )).ToList();
            _accountList.ItemsSource = rows;

            var match = rows.FirstOrDefault(r => !string.IsNullOrEmpty(selectedId) && string.Equals(r.Account.Id, selectedId, StringComparison.Ordinal))
                        ?? rows.FirstOrDefault(r => r.Account.Active)
                        ?? rows.FirstOrDefault();
            if (match != null) _accountList.SelectedItem = match;

            var countBlock = (TextBlock)_mainWindow.FindName("AccountCount");
            countBlock.Text = _activeFilter == "all"
                ? (_latestData.Accounts.Count + " 个")
                : (rows.Count + " / " + _latestData.Accounts.Count + " 个");

            var emptyPanel = (FrameworkElement)_mainWindow.FindName("EmptyState");
            var emptyTitle = (TextBlock)_mainWindow.FindName("EmptyStateTitle");
            var emptyHint = (TextBlock)_mainWindow.FindName("EmptyStateHint");
            if (rows.Count == 0)
            {
                emptyPanel.Visibility = Visibility.Visible;
                if (_latestData.Accounts.Count == 0)
                {
                    emptyTitle.Text = "还没有保存账号";
                    emptyHint.Text = "点击右上角“添加账号”授权新邮箱，或点击“保存当前登录”纳管现有凭据。";
                }
                else
                {
                    emptyTitle.Text = _activeFilter == "gcp" ? "当前筛选下暂无 Cloud 配置" : "当前筛选下暂无订阅配置";
                    emptyHint.Text = "切换筛选标签查看全部配置，或添加一个新的配置。";
                }
            }
            else
            {
                emptyPanel.Visibility = Visibility.Collapsed;
            }
            UpdateSelectionState();
        }

        private void UpdateCurrentCard(AccountInfo current)
        {
            var emailText = (TextBlock)_mainWindow.FindName("CurrentEmail");
            var projectText = (TextBlock)_mainWindow.FindName("CurrentProject");
            var modeText = (TextBlock)_mainWindow.FindName("CurrentMode");
            var modeBadge = (Border)_mainWindow.FindName("CurrentBadge");
            var modeDot = (Ellipse)_mainWindow.FindName("CurrentModeDot");
            var accentBar = (Border)_mainWindow.FindName("CurrentAccentBar");
            var avatarBg = (Border)_mainWindow.FindName("CurrentAvatarBg");
            var avatarText = (TextBlock)_mainWindow.FindName("CurrentAvatarText");
            var onlineDot = (Border)_mainWindow.FindName("CurrentOnlineDot");
            var aliasBadge = (Border)_mainWindow.FindName("CurrentAliasBadge");
            var aliasText = (TextBlock)_mainWindow.FindName("CurrentAliasText");
            var creditStrip = _mainWindow.FindName("CurrentCreditStrip") as UIElement;
            var creditFill = _mainWindow.FindName("CurrentCreditFill") as Border;
            var creditText = _mainWindow.FindName("CurrentCreditText") as TextBlock;
            var quotaStrip = _mainWindow.FindName("CurrentQuotaStrip") as UIElement;
            var quotaDualPanel = _mainWindow.FindName("CurrentQuotaDualPanel") as UIElement;
            var cur5hFill = _mainWindow.FindName("Current5hFill") as Border;
            var cur5hText = _mainWindow.FindName("Current5hText") as TextBlock;
            var curWkFill = _mainWindow.FindName("CurrentWeeklyFill") as Border;
            var curWkText = _mainWindow.FindName("CurrentWeeklyText") as TextBlock;
            var curResetText = _mainWindow.FindName("CurrentQuotaResetText") as TextBlock;
            var curFallbackText = _mainWindow.FindName("CurrentQuotaFallbackText") as TextBlock;

            if (current == null)
            {
                emailText.Text = "尚未检测到当前登录";
                projectText.Text = "添加 Google 账号，或保存官方客户端的当前登录。";
                modeText.Text = "未登录";
                modeText.Foreground = Palette.SlateInk;
                modeBadge.Background = Palette.SlateSoft;
                modeDot.Fill = Palette.SlateAccent;
                accentBar.Background = Palette.SlateAccent;
                avatarBg.Background = Palette.SlateSoft;
                avatarText.Text = "?";
                avatarText.Foreground = Palette.SlateInk;
                onlineDot.Background = Palette.SlateAccent;
                aliasBadge.Visibility = Visibility.Collapsed;
                if (creditStrip != null) creditStrip.Visibility = Visibility.Collapsed;
                if (quotaStrip != null) quotaStrip.Visibility = Visibility.Collapsed;
                return;
            }

            bool cloud = current.IsCloud;
            var qsum = cloud ? null : SubscriptionQuotaSummary.Compute(_quotasStore.Get(SubscriptionQuotasStore.CacheKey(current)), current);
            emailText.Text = string.IsNullOrWhiteSpace(current.Email) ? "(未知邮箱)" : current.Email;
            projectText.Text = cloud
                ? ("项目  " + current.ProjectId + "    ·    地区  " + (string.IsNullOrWhiteSpace(current.Region) ? "global" : current.Region))
                : "使用此 Google 账号的可用订阅权益";
            modeText.Text = cloud ? "Cloud 按量计费" : (qsum != null ? qsum.HeroModeLabel : "Google 订阅模式");
            modeText.Foreground = cloud ? Palette.BlueInk : Palette.VioletInk;
            modeBadge.Background = cloud ? Palette.BlueSoft : Palette.VioletSoft;
            modeDot.Fill = cloud ? Palette.BlueAccent : Palette.VioletAccent;
            accentBar.Background = cloud ? Palette.BlueAccent : Palette.VioletAccent;
            avatarBg.Background = cloud ? Palette.BlueSoft : Palette.VioletSoft;
            avatarText.Foreground = cloud ? Palette.BlueInk : Palette.VioletInk;
            avatarText.Text = !string.IsNullOrWhiteSpace(current.Email) ? current.Email.Substring(0, 1).ToUpperInvariant() : "A";
            onlineDot.Background = Palette.EmeraldDot;

            if (creditStrip != null && creditFill != null && creditText != null)
            {
                if (cloud)
                {
                    creditStrip.Visibility = Visibility.Visible;
                    var sum = CloudCreditSummary.Compute(_creditsStore.Get(current.Id), current);
                    if (!sum.IsConfigured)
                    {
                        creditFill.Width = 0;
                        creditFill.Background = Palette.SlateAccent;
                        creditText.Text = "赠金额度待配置 · 可点击查看或同步云端账单";
                        creditText.Foreground = Palette.SlateInk;
                    }
                    else
                    {
                        creditFill.Width = Math.Round(96.0 * (sum.RemainingPercent / 100.0), 1);
                        creditFill.Background = sum.RiskLevel == 2 ? Palette.RedBar : (sum.RiskLevel == 1 ? Palette.AmberBar : Palette.EmeraldDot);
                        creditText.Foreground = sum.RiskLevel == 2 ? Palette.RedInk : (sum.RiskLevel == 1 ? Palette.AmberInk : Palette.EmeraldInk);
                        if (sum.NetOverage > 0.005)
                            creditText.Text = string.Format("⚠ 已超额自费 {0} · 赠金余额 {1}",
                                CloudCreditSummary.FormatMoney(sum.NetOverage, sum.Currency),
                                CloudCreditSummary.FormatMoney(sum.Remaining, sum.Currency));
                        else
                            creditText.Text = string.Format("赠金余 {0} / {1} ({2:0}%)",
                                CloudCreditSummary.FormatMoney(sum.Remaining, sum.Currency),
                                CloudCreditSummary.FormatMoney(sum.TotalGrant, sum.Currency),
                                sum.RemainingPercent);
                    }
                }
                else
                {
                    creditStrip.Visibility = Visibility.Collapsed;
                }
            }

            if (quotaStrip != null && quotaDualPanel != null && cur5hFill != null && cur5hText != null &&
                curWkFill != null && curWkText != null && curResetText != null && curFallbackText != null)
            {
                if (!cloud && qsum != null)
                {
                    quotaStrip.Visibility = Visibility.Visible;
                    if (qsum.HasWindows)
                    {
                        quotaDualPanel.Visibility = Visibility.Visible;
                        curFallbackText.Visibility = Visibility.Collapsed;
                        cur5hFill.Width = qsum.HasFiveHour ? (qsum.FiveHourPct <= 0 ? 0.0 : Math.Max(3.0, Math.Round(52.0 * (qsum.FiveHourPct / 100.0), 1))) : 0.0;
                        cur5hFill.Background = qsum.FiveHourBarBrush;
                        cur5hText.Text = qsum.FiveHourText;
                        cur5hText.Foreground = qsum.FiveHourFg;
                        curWkFill.Width = qsum.HasWeekly ? (qsum.WeeklyPct <= 0 ? 0.0 : Math.Max(3.0, Math.Round(52.0 * (qsum.WeeklyPct / 100.0), 1))) : 0.0;
                        curWkFill.Background = qsum.WeeklyBarBrush;
                        curWkText.Text = qsum.WeeklyText;
                        curWkText.Foreground = qsum.WeeklyFg;
                        curResetText.Text = qsum.HeroResetSummary;
                        curResetText.Foreground = (qsum.FiveHourRisk == 2 || qsum.WeeklyRisk == 2) ? Palette.RedInk : Palette.SlateInk;
                    }
                    else
                    {
                        quotaDualPanel.Visibility = Visibility.Collapsed;
                        curFallbackText.Visibility = Visibility.Visible;
                        curFallbackText.Text = qsum.QuotaStateText + " · " + qsum.QuotaSubtext;
                        curFallbackText.Foreground = qsum.QuotaSubtextFg;
                    }
                }
                else
                {
                    quotaStrip.Visibility = Visibility.Collapsed;
                }
            }

            if (!string.IsNullOrWhiteSpace(current.Alias))
            {
                aliasText.Text = current.Alias;
                aliasBadge.Visibility = Visibility.Visible;
            }
            else if (!current.Stored)
            {
                aliasText.Text = "未保存到账号库";
                aliasBadge.Visibility = Visibility.Visible;
            }
            else
            {
                aliasBadge.Visibility = Visibility.Collapsed;
            }
        }

        private void UpdateTrayTooltip()
        {
            if (_tray == null || _selfTest) return;
            if (_latestData.Current == null)
            {
                _tray.UpdateTooltip("Antigravity 账号管理\n当前：未检测到登录");
                return;
            }
            string mode = _latestData.Current.IsCloud ? "Cloud 按量计费" : "Google 订阅";
            if (_latestData.Current.IsCloud)
            {
                var csum = CloudCreditSummary.Compute(_creditsStore.Get(_latestData.Current.Id), _latestData.Current);
                if (csum.IsConfigured)
                    mode = "Cloud · 余 " + CloudCreditSummary.FormatMoney(csum.Remaining, csum.Currency);
            }
            else
            {
                var qsum = SubscriptionQuotaSummary.Compute(_quotasStore.Get(SubscriptionQuotasStore.CacheKey(_latestData.Current)), _latestData.Current);
                if (qsum.HasWindows)
                    mode = "5h " + qsum.FiveHourText + " · 周 " + qsum.WeeklyText;
            }
            string name = !string.IsNullOrWhiteSpace(_latestData.Current.Alias)
                ? (_latestData.Current.Alias + " · " + _latestData.Current.Email)
                : _latestData.Current.Email;
            _tray.UpdateTooltip("Antigravity 账号管理\n" + name + " (" + mode + ")");
        }

        #endregion

        #region Async Operations & Dialog Flows

        private void ShowError(Exception ex)
        {
            if (_selfTest) throw ex;
            var msg = ex is AggregateException ? ((AggregateException)ex).Flatten().InnerExceptions[0].Message : ex.Message;
            MessageBox.Show(_mainWindow, msg, "操作未完成", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private AccountInfo GetSelectedAccountOrThrow()
        {
            var row = _accountList.SelectedItem as AccountRowViewModel;
            if (row == null) throw new InvalidOperationException("请先在列表中选择一个已保存的账号配置。");
            return row.Account;
        }

        private async Task RefreshAccountsAsync(bool showToast)
        {
            if (_selfTest)
            {
                SetAccountList(_auth.GetAccounts());
                return;
            }
            await RunAsyncOperation("正在刷新账号列表…", showToast ? "✓ 已刷新本机凭据状态" : null, () => { });
            if (showToast && !_forceExit)
            {
                var _ = AutoSyncSubscriptionQuotasAsync(force: true, showStatus: true);
            }
        }

        private async Task RunAsyncOperation(string busyText, string successToast, Action work)
        {
            if (_busy) return;
            _busy = true;
            foreach (var b in _allButtons) b.IsEnabled = false;
            if (_checkUpdateBtn != null) _checkUpdateBtn.IsEnabled = false;
            _mainWindow.Cursor = Cursors.Wait;
            SetStatusPill(busyText, highlightBusy: true);
            try
            {
                AccountListData refreshed;
                if (_selfTest)
                {
                    work();
                    refreshed = _auth.GetAccounts();
                }
                else
                {
                    refreshed = await Task.Run(() =>
                    {
                        work();
                        return _auth.GetAccounts();
                    });
                }
                SetAccountList(refreshed);
                if (!string.IsNullOrEmpty(successToast)) SetStatusPill(successToast, highlightSuccess: true);
            }
            catch (Exception ex)
            {
                ShowError(ex);
            }
            finally
            {
                _busy = false;
                _mainWindow.Cursor = null;
                UpdateSelectionState();
            }
        }

        private async Task SwitchSelectedAsync()
        {
            try
            {
                var acc = GetSelectedAccountOrThrow();
                string label = !string.IsNullOrWhiteSpace(acc.Alias) ? acc.Alias : acc.Email;
                await RunAsyncOperation("正在切换到 " + label + " 并启动 Antigravity…", "✓ 已切换到 " + label, () => _auth.SwitchProfile(acc.Id));
                if (!_selfTest && !_forceExit)
                {
                    var _ = AutoSyncSubscriptionQuotasAsync(force: false);
                }
            }
            catch (Exception ex) { ShowError(ex); }
        }

        private async Task SwitchPreviousAsync()
        {
            await RunAsyncOperation("正在切回上个账号并启动 Antigravity…", "✓ 已切回上个账号", () => _auth.SwitchProfile("-"));
            if (!_selfTest && !_forceExit)
            {
                var _ = AutoSyncSubscriptionQuotasAsync(force: false);
            }
        }

        private async Task CreateShortcutAsync()
        {
            try
            {
                var acc = GetSelectedAccountOrThrow();
                string dir = null;
                await RunAsyncOperation("正在生成一键切号入口…", "✓ 已生成一键切号入口", () => { dir = _auth.CreateProfileShortcut(acc); });
                if (!string.IsNullOrEmpty(dir) && !_selfTest)
                {
                    Process.Start("explorer.exe", AuthService.ConvertToNativeArgument(dir));
                }
            }
            catch (Exception ex) { ShowError(ex); }
        }

        private AccountDetailsResult RequestAccountDetails()
        {
            var dialog = LoadWindow("AccountDetails");
            dialog.Owner = _mainWindow;
            var emailInput = (TextBox)dialog.FindName("EmailInput");
            var aliasInput = (TextBox)dialog.FindName("AliasInput");
            var projectInput = (TextBox)dialog.FindName("ProjectInput");
            var cloudCheck = (CheckBox)dialog.FindName("CloudCheck");
            var validation = (TextBlock)dialog.FindName("ValidationMessage");
            var validationBanner = dialog.FindName("ValidationBanner") as UIElement;
            var nextBtn = (Button)dialog.FindName("NextButton");

            cloudCheck.Checked += delegate { projectInput.IsEnabled = true; };
            cloudCheck.Unchecked += delegate { projectInput.IsEnabled = false; };
            nextBtn.Click += delegate
            {
                string msg = "";
                string email = emailInput.Text.Trim();
                string alias = aliasInput.Text.Trim();
                string proj = projectInput.Text.Trim();
                bool isCloud = cloudCheck.IsChecked == true;
                if (!Regex.IsMatch(email, @"^[^\s@]+@[^\s@]+\.[^\s@]+$")) msg = "请填写要授权的邮箱。";
                else if ((msg = AuthService.GetAliasValidationMessage(alias)) != null) { }
                else if (isCloud && !Regex.IsMatch(proj, @"^[a-z][a-z0-9-]{4,61}[a-z0-9]$")) msg = "请填写有效的 Google Cloud 项目 ID。";

                if (!string.IsNullOrEmpty(msg))
                {
                    validation.Text = msg;
                    validation.Visibility = Visibility.Visible;
                    if (validationBanner != null) validationBanner.Visibility = Visibility.Visible;
                    return;
                }
                dialog.DialogResult = true;
            };
            dialog.ContentRendered += delegate { emailInput.Focus(); };
            if (dialog.ShowDialog() != true) return null;
            return new AccountDetailsResult
            {
                Email = emailInput.Text.Trim(),
                Alias = aliasInput.Text.Trim(),
                Cloud = cloudCheck.IsChecked == true,
                Project = projectInput.Text.Trim()
            };
        }

        private async Task AddAccountFlowAsync()
        {
            if (_busy) return;
            AccountDetailsResult details;
            try { details = RequestAccountDetails(); }
            catch (Exception ex) { ShowError(ex); return; }
            if (details == null) return;

            _busy = true;
            foreach (var b in _allButtons) b.IsEnabled = false;
            if (_checkUpdateBtn != null) _checkUpdateBtn.IsEnabled = false;
            SetStatusPill("正在进行 Google OAuth 授权…", highlightBusy: true);
            try
            {
                bool accepted = RunGoogleOAuthDialog(details);
                if (accepted)
                {
                    var refreshed = await Task.Run(() => _auth.GetAccounts());
                    SetAccountList(refreshed);
                    SetStatusPill("✓ 已添加账号配置：" + details.Alias, highlightSuccess: true);
                    if (!details.Cloud && !_forceExit)
                    {
                        var _ = AutoSyncSubscriptionQuotasAsync(force: true);
                    }
                }
            }
            catch (Exception ex)
            {
                ShowError(ex);
            }
            finally
            {
                _busy = false;
                _mainWindow.Cursor = null;
                UpdateSelectionState();
            }
        }

        private bool RunGoogleOAuthDialog(AccountDetailsResult details)
        {
            string loginDir = Path.Combine(Path.Combine(_auth.DeploymentRoot, @"private\login"), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(loginDir);
            string tokenPath = Path.Combine(loginDir, "oauth-token");
            var isolatedEnv = new Dictionary<string, string>
            {
                { "AGY_AUTH_HOME", Path.Combine(loginDir, "registry") },
                { "AGY_AUTH_STORAGE", "file" },
                { "AGY_AUTH_AGY_TOKEN_FILE", tokenPath },
                { "AGY_DESKTOP_HOME", Path.Combine(loginDir, "desktop") },
                { "AGY_DESKTOP_DATA_DIR", Path.Combine(loginDir, "desktop-data") },
                { "AGY_AUTH_DESKTOP_TOKEN_FILE", Path.Combine(loginDir, "desktop-token") },
                { "AGY_DESKTOP_BIN", Path.Combine(loginDir, "no-desktop.exe") }
            };
            var args = new List<string> { "login", "--no-browser", "--alias", details.Alias };
            if (details.Cloud) args.AddRange(new[] { "--gcp", "--project", details.Project, "--region", "global" });

            var dialog = LoadWindow("GoogleAuthorization");
            dialog.Owner = _mainWindow;
            ((TextBlock)dialog.FindName("TargetEmail")).Text = details.Email;
            var instructions = (TextBlock)dialog.FindName("Instructions");
            var openBtn = (Button)dialog.FindName("OpenEdgeButton");
            var codeInput = (PasswordBox)dialog.FindName("CodeInput");
            var submitBtn = (Button)dialog.FindName("SubmitButton");

            var proc = _auth.StartAuthProcess(args, isolatedEnv);
            var outTask = proc.StandardOutput.ReadToEndAsync();
            char[] buf = new char[4096];
            var readTask = proc.StandardError.ReadAsync(buf, 0, buf.Length);
            string errText = "";
            string oauthUrl = null;
            Exception dialogError = null;

            openBtn.Click += delegate
            {
                if (string.IsNullOrEmpty(oauthUrl)) return;
                string edge = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe");
                if (!File.Exists(edge)) edge = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Microsoft\Edge\Application\msedge.exe");
                if (File.Exists(edge))
                    Process.Start(edge, AuthService.ConvertToNativeArgument(oauthUrl));
                else
                    MessageBox.Show(dialog, "未找到 Edge。请安装 Edge 后再授权。", "无法打开浏览器", MessageBoxButton.OK, MessageBoxImage.Warning);
            };

            submitBtn.Click += delegate
            {
                string code = codeInput.Password.Trim();
                if (string.IsNullOrEmpty(code)) { instructions.Text = "请先粘贴 Google 页面显示的授权码。"; return; }
                try
                {
                    proc.StandardInput.WriteLine(code);
                    proc.StandardInput.Flush();
                    codeInput.Clear();
                    submitBtn.IsEnabled = false;
                    instructions.Text = "正在验证授权，成功后会自动返回账号列表…";
                }
                catch (Exception ex) { dialogError = ex; dialog.Close(); }
            };

            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            timer.Tick += delegate
            {
                try
                {
                    if (readTask.IsCompleted)
                    {
                        int count = readTask.GetAwaiter().GetResult();
                        if (count > 0)
                        {
                            errText += new string(buf, 0, count);
                            if (oauthUrl == null)
                            {
                                var m = Regex.Match(errText, @"https://accounts\.google\.com/[^\s]+");
                                if (m.Success)
                                {
                                    oauthUrl = m.Value;
                                    openBtn.Content = "打开 Edge，选择目标 Google 账号";
                                    openBtn.IsEnabled = true;
                                }
                            }
                            readTask = proc.StandardError.ReadAsync(buf, 0, buf.Length);
                        }
                    }
                    if (proc.HasExited) { timer.Stop(); dialog.DialogResult = true; }
                }
                catch (Exception ex) { dialogError = ex; timer.Stop(); dialog.Close(); }
            };

            try
            {
                timer.Start();
                dialog.ShowDialog();
                if (dialogError != null) throw dialogError;
                if (!proc.HasExited) { proc.Kill(); throw new InvalidOperationException("Google 授权已取消。当前客户端账号没有切换。"); }
                AuthService.ParseEnvelopeData(outTask.GetAwaiter().GetResult(), proc.ExitCode);
                var metadata = _auth.GetAccounts(isolatedEnv);
                if (metadata.Current == null || !string.Equals(metadata.Current.Email, details.Email, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("实际授权邮箱与填写的目标邮箱不一致，未导入。请重新授权并切换到正确的 Google 账号。");
                _auth.InvokeAuthJson(new[] { "import", tokenPath, "--alias", details.Alias });
                return true;
            }
            finally
            {
                timer.Stop();
                codeInput.Clear();
                if (!proc.HasExited) { try { proc.Kill(); proc.WaitForExit(); } catch { } }
                proc.Dispose();
                oauthUrl = null;
                errText = null;
                _auth.RemoveLoginWorkspace(loginDir);
            }
        }

        private void OpenSelectedAccountDetails()
        {
            var row = _accountList.SelectedItem as AccountRowViewModel;
            if (row == null || _busy) return;
            if (row.Account.IsCloud) OpenCloudCreditsForAccount(row.Account);
            else OpenSubscriptionQuotaForAccount(row.Account);
        }

        private void OpenCloudCreditsForAccount(AccountInfo account)
        {
            if (account == null || !account.IsCloud || _busy) return;
            var dlg = CloudCreditsUi.BuildDashboardWindow(account, _mainWindow, LoadWindow, _auth, _creditsStore, _selfTest, delegate
            {
                ApplyListFilter();
                UpdateCurrentCard(_latestData.Current);
                UpdateTrayTooltip();
            });
            dlg.ShowDialog();
        }

        private void OpenSubscriptionQuotaForAccount(AccountInfo account)
        {
            if (account == null || account.IsCloud || _busy) return;
            var dlg = SubscriptionQuotaUi.BuildQuotaWindow(account, _mainWindow, LoadWindow, _auth, _quotasStore, _selfTest, delegate
            {
                ApplyListFilter();
                UpdateCurrentCard(_latestData.Current);
                UpdateTrayTooltip();
            });
            dlg.ShowDialog();
        }

        private async Task AutoSyncSubscriptionQuotasAsync(bool force, bool showStatus = false)
        {
            if (_selfTest || _quotaAutoSyncRunning || _forceExit) return;
            var consumerStored = _latestData.Accounts.Where(a => a.Stored && !a.IsCloud).ToList();
            AccountInfo unstoredLive = (_latestData.Current != null && !_latestData.Current.IsCloud && !_latestData.Current.Stored)
                ? _latestData.Current
                : null;
            if (consumerStored.Count == 0 && unstoredLive == null) return;

            DateTimeOffset nowUtc = DateTimeOffset.UtcNow;
            bool needStored = consumerStored.Count > 0 && (force || consumerStored.Any(a =>
                SubscriptionQuotasStore.NeedsRefresh(_quotasStore.Get(SubscriptionQuotasStore.CacheKey(a)), TimeSpan.FromMinutes(3), nowUtc)));
            bool needLive = unstoredLive != null && (force ||
                SubscriptionQuotasStore.NeedsRefresh(_quotasStore.Get(SubscriptionQuotasStore.CacheKey(unstoredLive)), TimeSpan.FromMinutes(3), nowUtc));
            if (!needStored && !needLive) return;

            _quotaAutoSyncRunning = true;
            if (showStatus && !_busy && !_forceExit)
                SetStatusPill("正在同步订阅 5h 与周限额…", highlightBusy: true);
            bool anyUpdated = false;
            try
            {
                var batchUpdates = new Dictionary<string, SubscriptionQuotaSnapshot>(StringComparer.Ordinal);
                if (needStored)
                {
                    try
                    {
                        var fetched = await Task.Run(() => _auth.FetchAllConsumerQuotas());
                        if (fetched != null)
                        {
                            foreach (var kv in fetched) batchUpdates[kv.Key] = kv.Value;
                        }
                    }
                    catch { }
                }
                if (needLive && !_forceExit)
                {
                    try
                    {
                        var liveSnap = await Task.Run(() => _auth.FetchSingleSubscriptionQuota(unstoredLive));
                        if (liveSnap != null)
                        {
                            batchUpdates[SubscriptionQuotasStore.CacheKey(unstoredLive)] = liveSnap;
                        }
                    }
                    catch { }
                }

                if (!_forceExit && batchUpdates.Count > 0)
                {
                    _quotasStore.MergeAndSaveBatch(batchUpdates);
                    anyUpdated = true;
                    if (_mainWindow != null)
                    {
                        ApplyListFilter();
                        UpdateCurrentCard(_latestData.Current);
                        UpdateTrayTooltip();
                    }
                    if (showStatus && !_busy)
                        SetStatusPill("✓ 已同步订阅 5h 与周限额", highlightSuccess: true);
                }
                else if (showStatus && !_busy && !_forceExit)
                {
                    UpdateSelectionState();
                }
            }
            finally
            {
                _quotaAutoSyncRunning = false;
                if (anyUpdated && !_forceExit) Native.TrimMemory(_isHiddenToTray);
            }
        }

        private async Task AutoSyncCloudAccountsAsync(bool staleOnly)
        {
            if (_selfTest || _cloudAutoSyncRunning || _forceExit) return;
            var targets = _latestData.Accounts
                .Where(a => a.Stored && a.IsCloud)
                .Where(a =>
                {
                    var c = _creditsStore.Get(a.Id);
                    if (!c.Configured || !c.AutoSync) return false;
                    return !staleOnly || CloudCreditsStore.IsSyncStale(c.LastSync, TimeSpan.FromMinutes(15));
                })
                .ToList();
            if (targets.Count == 0) return;

            _cloudAutoSyncRunning = true;
            bool anyUpdated = false;
            try
            {
                foreach (var acc in targets)
                {
                    if (_forceExit) break;
                    var cfg = _creditsStore.Get(acc.Id);
                    string bqSpec = cfg.BigQuerySpec;
                    CloudBillingSnapshot snap = null;
                    try
                    {
                        snap = await Task.Run(() => _auth.FetchCloudBilling(acc.Id, bqSpec, 30));
                    }
                    catch
                    {
                        continue;
                    }
                    if (_forceExit || snap == null) break;

                    // Re-read latest config in case user edited settings while sync was in-flight
                    cfg = _creditsStore.Get(acc.Id);
                    cfg.LastSync = CloudCreditsStore.MergeSync(cfg.LastSync, snap);
                    if (cfg.LastSync != null && !string.IsNullOrWhiteSpace(cfg.LastSync.Currency) && string.IsNullOrWhiteSpace(cfg.Currency))
                        cfg.Currency = cfg.LastSync.Currency;
                    _creditsStore.Set(acc.Id, cfg);
                    anyUpdated = true;

                    var sum = CloudCreditSummary.Compute(cfg, acc);
                    if (sum.IsConfigured && sum.RiskLevel >= 1 && !_warnedAccountIds.Contains(acc.Id))
                    {
                        _warnedAccountIds.Add(acc.Id);
                        if (_tray != null && _tray.IsActive)
                        {
                            string label = !string.IsNullOrWhiteSpace(acc.Alias) ? acc.Alias : acc.Email;
                            string msg = sum.NetOverage > 0.005
                                ? string.Format("{0} 已产生净自费 {1}，请立即核对并避免继续超额。", label, CloudCreditSummary.FormatMoney(sum.NetOverage, sum.Currency))
                                : string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} 赠金剩余 {1}（已用 {2:0.0}%），请注意控制用量。", label, CloudCreditSummary.FormatMoney(sum.Remaining, sum.Currency), sum.UsedPercent);
                            _tray.ShowBalloon("Cloud 赠金余额预警", msg);
                        }
                    }
                }

                if (anyUpdated && _mainWindow != null && !_forceExit)
                {
                    ApplyListFilter();
                    UpdateCurrentCard(_latestData.Current);
                    UpdateTrayTooltip();
                }
            }
            finally
            {
                _cloudAutoSyncRunning = false;
                if (anyUpdated && !_forceExit) Native.TrimMemory(_isHiddenToTray);
            }
        }

        private void EditSelectedAliasFlow()
        {
            var row = _accountList.SelectedItem as AccountRowViewModel;
            if (row == null || !row.Account.Stored || _busy) return;
            var dialog = LoadWindow("EditAlias");
            dialog.Owner = _mainWindow;
            ((TextBlock)dialog.FindName("ProfileEmail")).Text = row.Email;
            ((TextBlock)dialog.FindName("ProfileDetails")).Text = row.Mode + " · " + row.Project;
            var inputBox = (TextBox)dialog.FindName("AliasInput");
            inputBox.Text = row.Account.Alias ?? "";
            var validation = (TextBlock)dialog.FindName("ValidationMessage");
            var validationBanner = dialog.FindName("ValidationBanner") as UIElement;
            dialog.ContentRendered += delegate { inputBox.Focus(); inputBox.SelectAll(); };

            ((Button)dialog.FindName("SaveAliasButton")).Click += delegate
            {
                string alias = inputBox.Text.Trim();
                if (string.Equals(alias, row.Account.Alias ?? "", StringComparison.Ordinal)) { dialog.DialogResult = false; return; }
                string msg = AuthService.GetAliasValidationMessage(alias);
                if (string.IsNullOrEmpty(msg))
                {
                    try { _auth.SetSavedProfileAlias(row.Account.Id, alias); }
                    catch (Exception ex) { msg = ex.Message; }
                }
                if (!string.IsNullOrEmpty(msg))
                {
                    validation.Text = msg;
                    validation.Visibility = Visibility.Visible;
                    if (validationBanner != null) validationBanner.Visibility = Visibility.Visible;
                    inputBox.Focus();
                    return;
                }
                dialog.DialogResult = true;
            };

            if (dialog.ShowDialog() == true)
            {
                if (_selfTest) SetAccountList(_auth.GetAccounts());
                else { var _ = RefreshAccountsAsync(showToast: false); SetStatusPill("✓ 配置别名已更新", highlightSuccess: true); }
            }
        }

        private Window CreateRemoveProfileDialog(AccountInfo account)
        {
            var dialog = LoadWindow("RemoveProfile");
            dialog.Owner = _mainWindow;
            ((TextBlock)dialog.FindName("ProfileEmail")).Text = account.Email ?? "";
            string mode = account.IsCloud ? "Cloud 按量计费" : "Google 订阅模式";
            string alias = !string.IsNullOrWhiteSpace(account.Alias) ? account.Alias : "未设置别名";
            string details = "别名：" + alias + "\r\n模式：" + mode;
            if (account.IsCloud) details += "\r\n项目：" + account.ProjectId + "\r\n地区：" + (string.IsNullOrWhiteSpace(account.Region) ? "global" : account.Region);
            ((TextBlock)dialog.FindName("ProfileDetails")).Text = details;
            if (account.Active)
            {
                ((UIElement)dialog.FindName("CurrentNotice")).Visibility = Visibility.Visible;
                var banner = dialog.FindName("CurrentNoticeBanner") as UIElement;
                if (banner != null) banner.Visibility = Visibility.Visible;
            }
            ((Button)dialog.FindName("ConfirmRemoveButton")).Click += delegate { dialog.DialogResult = true; };
            dialog.ContentRendered += delegate { ((Button)dialog.FindName("CancelRemoveButton")).Focus(); };
            return dialog;
        }

        private async Task RemoveSelectedFlowAsync()
        {
            try
            {
                var acc = GetSelectedAccountOrThrow();
                if (!acc.Stored) throw new InvalidOperationException("请选择已保存的配置。");
                var dialog = CreateRemoveProfileDialog(acc);
                if (dialog.ShowDialog() != true) return;
                await RunAsyncOperation("正在移除配置…", "✓ 已从账号库移除配置", () => _auth.RemoveSavedProfile(acc.Id));
            }
            catch (Exception ex) { ShowError(ex); }
        }

        #endregion

        #region Online Self-Update

        private void ApplyUpdateAvailableBadge(OnlineReleaseInfo rel)
        {
            _availableRelease = rel;
            if (_checkUpdateBtn != null && _checkUpdateText != null)
            {
                var accent = _mainWindow.TryFindResource("AccentButton") as Style;
                if (accent != null) _checkUpdateBtn.Style = accent;
                _checkUpdateText.Text = "⬆ 更新 v" + rel.Version;
                _checkUpdateBtn.ToolTip = string.Format("发现新版本 v{0}（当前 v{1}），点击立即下载并自动无感安装", rel.Version, _auth.AppVersion);
            }
        }

        private void ResetUpdateButtonDefault()
        {
            _availableRelease = null;
            if (_checkUpdateBtn != null && _checkUpdateText != null)
            {
                _checkUpdateBtn.ClearValue(FrameworkElement.StyleProperty);
                _checkUpdateText.Text = "↻ 检查更新";
                _checkUpdateBtn.ToolTip = "检查 GitHub 最新版本并自动无感安装";
            }
        }

        private async Task SilentCheckForUpdateAsync()
        {
            if (_selfTest || _updateRunning || _forceExit) return;
            try
            {
                var rel = await Task.Run(() => AppUpdater.FetchLatestRelease(_auth.RepositoryUrl, _auth.AppVersion));
                if (_forceExit || _updateRunning || rel == null) return;
                if (AppUpdater.CompareVersions(rel.Version, _auth.AppVersion) > 0 &&
                    rel.ZipAsset != null && rel.SumsAsset != null)
                {
                    ApplyUpdateAvailableBadge(rel);
                    if (!_busy && _mainWindow != null && _mainWindow.IsVisible)
                    {
                        SetStatusPill("发现新版本 v" + rel.Version + " · 点击右上角即可在线无感更新", highlightSuccess: true);
                    }
                }
            }
            catch
            {
                // Silent background check never disrupts user
            }
        }

        private async Task CheckAndInstallUpdateAsync(bool manual)
        {
            if (_selfTest || _updateRunning || _busy || _forceExit) return;

            _updateRunning = true;
            _busy = true;
            foreach (var b in _allButtons) b.IsEnabled = false;
            if (_checkUpdateBtn != null) _checkUpdateBtn.IsEnabled = false;
            _mainWindow.Cursor = Cursors.Wait;

            try
            {
                OnlineReleaseInfo rel = _availableRelease;
                if (rel == null)
                {
                    if (_checkUpdateText != null) _checkUpdateText.Text = "检查中…";
                    SetStatusPill("正在检查 GitHub 最新版本…", highlightBusy: true);
                    rel = await Task.Run(() => AppUpdater.FetchLatestRelease(_auth.RepositoryUrl, _auth.AppVersion));
                }

                if (_forceExit) return;

                if (rel == null || AppUpdater.CompareVersions(rel.Version, _auth.AppVersion) <= 0)
                {
                    ResetUpdateButtonDefault();
                    _busy = false;
                    _updateRunning = false;
                    _mainWindow.Cursor = null;
                    UpdateSelectionState();
                    SetStatusPill("✓ 当前已是最新版本 (v" + _auth.AppVersion + ")", highlightSuccess: true);
                    return;
                }

                if (rel.ZipAsset == null || rel.SumsAsset == null)
                {
                    ResetUpdateButtonDefault();
                    _busy = false;
                    _updateRunning = false;
                    _mainWindow.Cursor = null;
                    UpdateSelectionState();
                    SetStatusPill("发现新版本 v" + rel.Version + "（暂未发布 Windows 自动更新包）", highlightBusy: false);
                    if (manual && !string.IsNullOrWhiteSpace(rel.HtmlUrl) &&
                        rel.HtmlUrl.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
                    {
                        var choice = MessageBox.Show(
                            _mainWindow,
                            string.Format("发现新版本 v{0}，但该版本暂未包含 Windows 自动更新包。\r\n是否打开 GitHub 发布页查看？", rel.Version),
                            "发现新版本",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Information);
                        if (choice == MessageBoxResult.Yes)
                        {
                            try { Process.Start(new ProcessStartInfo { FileName = rel.HtmlUrl, UseShellExecute = true }); } catch { }
                        }
                    }
                    return;
                }

                ApplyUpdateAvailableBadge(rel);
                if (_checkUpdateText != null) _checkUpdateText.Text = "准备下载…";
                SetStatusPill("发现新版本 v" + rel.Version + "，正在下载并校验…", highlightBusy: true);

                Action<int, string> progressCb = delegate(int pct, string statusMsg)
                {
                    if (_mainWindow == null || _forceExit) return;
                    _mainWindow.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_forceExit) return;
                        if (_checkUpdateText != null)
                            _checkUpdateText.Text = pct >= 0 ? ("下载 " + pct + "%") : "预检中…";
                        if (!string.IsNullOrEmpty(statusMsg))
                            SetStatusPill(statusMsg, highlightBusy: true);
                    }));
                };

                string stagedPayloadRoot = await Task.Run(() =>
                    AppUpdater.DownloadAndStageRelease(rel, _auth.DeploymentRoot, _auth.AppVersion, progressCb));

                if (_forceExit) return;

                if (_checkUpdateText != null) _checkUpdateText.Text = "安装中…";
                SetStatusPill("正在自动无感安装 v" + rel.Version + " 并重启…", highlightBusy: true);

                await Task.Run(() => AppUpdater.ApplyStagedUpdate(stagedPayloadRoot, _auth.DeploymentRoot, rel));

                var hwnd = new WindowInteropHelper(_mainWindow).Handle;
                if (hwnd != IntPtr.Zero) _auth.SaveWindowState(hwnd);

                string targetExe = Path.Combine(_auth.DeploymentRoot, @"bin\AgyAuthManager.exe");
                int currentPid = Process.GetCurrentProcess().Id;
                string restartArgs = string.Format(
                    "--after-update --wait-pid={0} --updated-to={1}",
                    currentPid,
                    AuthService.ConvertToNativeArgument(rel.Version));
                Process.Start(new ProcessStartInfo
                {
                    FileName = targetExe,
                    Arguments = restartArgs,
                    WorkingDirectory = _auth.DeploymentRoot,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });

                ExitApplication();
            }
            catch (Exception ex)
            {
                var inner = ex is AggregateException ? ((AggregateException)ex).Flatten().InnerExceptions[0] : ex;
                try { AppUpdater.CleanupStaleFiles(_auth.DeploymentRoot); } catch { }
                _busy = false;
                _updateRunning = false;
                _mainWindow.Cursor = null;
                if (_availableRelease != null) ApplyUpdateAvailableBadge(_availableRelease);
                else ResetUpdateButtonDefault();
                UpdateSelectionState();
                SetStatusPill("更新检查未完成：" + inner.Message, highlightBusy: false);
                if (manual)
                {
                    MessageBox.Show(_mainWindow, inner.Message, "在线更新未完成", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        #endregion

        #region Entry & Self-Test Suite

        public void RunInteractive(EventWaitHandle activateEvent, EventWaitHandle checkUpdateEvent)
        {
            InitializeMainWindow();
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

            RegisteredWaitHandle rwh = null;
            if (activateEvent != null)
            {
                rwh = ThreadPool.RegisterWaitForSingleObject(activateEvent, delegate
                {
                    _mainWindow.Dispatcher.BeginInvoke(new Action(RestoreFromTray));
                }, null, -1, false);
            }

            RegisteredWaitHandle rwhUpdate = null;
            if (checkUpdateEvent != null)
            {
                rwhUpdate = ThreadPool.RegisterWaitForSingleObject(checkUpdateEvent, delegate
                {
                    _mainWindow.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        RestoreFromTray(false);
                        var _ = CheckAndInstallUpdateAsync(manual: true);
                    }));
                }, null, -1, false);
            }

            _mainWindow.Closed += delegate { app.Shutdown(); };
            _mainWindow.ContentRendered += async delegate
            {
                await RefreshAccountsAsync(showToast: false);
                if (!string.IsNullOrWhiteSpace(_updatedToVersion))
                {
                    SetStatusPill("✓ 已自动无感更新至 v" + _updatedToVersion, highlightSuccess: true);
                }

                // Release cold startup/XAML-parse pages once initial UI render settles
                var idleTrim = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
                idleTrim.Tick += delegate { idleTrim.Stop(); Native.TrimMemory(true); };
                idleTrim.Start();

                // Online update check: immediate if invoked with --check-update, else silent check on startup + every 6h
                if (_checkUpdateOnStart)
                {
                    var immediateUpdate = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                    immediateUpdate.Tick += delegate
                    {
                        immediateUpdate.Stop();
                        var _ = CheckAndInstallUpdateAsync(manual: true);
                    };
                    immediateUpdate.Start();
                }
                else
                {
                    var startupUpdateCheck = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
                    startupUpdateCheck.Tick += delegate
                    {
                        startupUpdateCheck.Stop();
                        var _ = SilentCheckForUpdateAsync();
                    };
                    startupUpdateCheck.Start();
                }

                _updateAutoCheckTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
                _updateAutoCheckTimer.Tick += delegate
                {
                    if (!_isHiddenToTray)
                    {
                        var _ = SilentCheckForUpdateAsync();
                    }
                };
                _updateAutoCheckTimer.Start();

                // Background Subscription 5h/weekly quota sync (fast startup check + 5-min visible-only refresh)
                var quotaStartupSync = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
                quotaStartupSync.Tick += delegate
                {
                    quotaStartupSync.Stop();
                    var _ = AutoSyncSubscriptionQuotasAsync(force: false);
                };
                quotaStartupSync.Start();

                _quotaAutoSyncTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
                _quotaAutoSyncTimer.Tick += delegate
                {
                    if (!_isHiddenToTray)
                    {
                        var _ = AutoSyncSubscriptionQuotasAsync(force: false);
                    }
                };
                _quotaAutoSyncTimer.Start();

                // Background Cloud billing auto-sync (delayed startup check + hourly refresh)
                var startupSync = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
                startupSync.Tick += delegate
                {
                    startupSync.Stop();
                    var _ = AutoSyncCloudAccountsAsync(staleOnly: true);
                };
                startupSync.Start();

                _cloudAutoSyncTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(60) };
                _cloudAutoSyncTimer.Tick += delegate
                {
                    var _ = AutoSyncCloudAccountsAsync(staleOnly: false);
                };
                _cloudAutoSyncTimer.Start();
            };

            try
            {
                _mainWindow.Show();
                app.Run();
            }
            finally
            {
                if (rwhUpdate != null) rwhUpdate.Unregister(null);
                if (rwh != null) rwh.Unregister(null);
                CleanupNativeResources();
            }
        }

        public int RunSelfTest()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            InitializeMainWindow();

            var cloudAcc = new AccountInfo { Id = "preview-cloud", Stored = true, Active = true, Email = "writer@example.com", Alias = "cloud-credit", AuthMethod = "gcp", ProjectId = "example-project", Region = "global" };
            var proAcc = new AccountInfo { Id = "preview-pro", Stored = true, Active = false, Email = "studio@example.com", Alias = "pro-main", AuthMethod = "consumer", ProjectId = "", Region = "" };
            _auth.TestGetAccounts = () => new AccountListData { Accounts = new List<AccountInfo> { cloudAcc, proAcc }, Current = cloudAcc };

            // Seed in-memory synthetic Cloud credit & BigQuery daily history for preview & verification (never touches disk)
            DateTime today = DateTime.Now.Date;
            var demoDaily = new List<DailySpendPoint>();
            double[] sampleAmounts = new[] { 2.4, 3.1, 1.8, 4.5, 5.2, 2.9, 6.4, 3.7, 2.1, 4.8, 3.5, 2.6, 1.4, 1.1 };
            for (int i = 0; i < sampleAmounts.Length; i++)
            {
                demoDaily.Add(new DailySpendPoint
                {
                    Date = today.AddDays(-(13 - i)).ToString("yyyy-MM-dd"),
                    GrossCost = sampleAmounts[i],
                    CreditUsed = sampleAmounts[i],
                    NetCost = 0.0
                });
            }
            _creditsStore.Set(cloudAcc.Id, new CloudCreditConfig
            {
                Currency = "USD",
                TotalGrant = 300.0,
                BaselineUsed = 0.0,
                WarningPercent = 80,
                ExpiresAt = today.AddDays(76).ToString("yyyy-MM-dd"),
                Configured = true,
                LastSync = new CloudBillingSnapshot
                {
                    UpdatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                    BillingEnabled = true,
                    BillingAccountId = "012345-6789AB-CDEF01",
                    BillingAccountName = "Free Trial Credit",
                    BillingOpen = true,
                    Currency = "USD",
                    BillingStatus = "ok",
                    BudgetsStatus = "ok",
                    Budgets = new List<BillingBudgetItem> { new BillingBudgetItem { Name = "Credit Guard", Amount = 300, Currency = "USD", Thresholds = new List<double> { 50, 80, 100 } } },
                    BqStatus = "ok",
                    BqTable = "example-project.billing_export.gcp_billing_export_v1_012345",
                    BqFirstDate = today.AddDays(-13).ToString("yyyy-MM-dd"),
                    BqLastDate = today.ToString("yyyy-MM-dd"),
                    BqGrossCost = 45.50,
                    BqCreditsUsed = 45.50,
                    BqNetCost = 0.0,
                    Daily = demoDaily,
                    Services = new List<ServiceSpendItem>
                    {
                        new ServiceSpendItem { Service = "Vertex AI", GrossCost = 41.20, CreditUsed = 41.20, NetCost = 0.0 },
                        new ServiceSpendItem { Service = "Gemini API / Cloud Code", GrossCost = 3.80, CreditUsed = 3.80, NetCost = 0.0 },
                        new ServiceSpendItem { Service = "Cloud Storage", GrossCost = 0.50, CreditUsed = 0.50, NetCost = 0.0 }
                    }
                }
            });

            // Seed in-memory synthetic Subscription 5h & weekly quota for preview & verification (never touches disk)
            DateTimeOffset nowUtc = DateTimeOffset.UtcNow;
            string demo5hReset = nowUtc.AddHours(4).AddMinutes(25).ToString("O");
            string demoWkReset = nowUtc.AddDays(5).AddHours(11).ToString("O");
            _quotasStore.Set(proAcc.Id, new SubscriptionQuotaSnapshot
            {
                UpdatedAt = nowUtc.ToString("O"),
                Plan = "Pro",
                Description = "Within each group, models share a weekly limit and a 5-hour limit.",
                FiveHour = new QuotaWindowInfo { RemainingPercent = 62, ResetsAt = demo5hReset, Group = "Gemini Models" },
                Weekly = new QuotaWindowInfo { RemainingPercent = 48, ResetsAt = demoWkReset, Group = "Gemini Models" },
                Groups = new List<QuotaGroupInfo>
                {
                    new QuotaGroupInfo
                    {
                        Name = "Gemini Models",
                        Description = "Gemini Pro / Flash models share 5-hour and weekly quotas.",
                        Buckets = new List<QuotaBucketInfo>
                        {
                            new QuotaBucketInfo { Id = "gemini-5h", Name = "Five Hour Limit Remaining", Window = "5h", RemainingPercent = 62, ResetTime = demo5hReset },
                            new QuotaBucketInfo { Id = "gemini-weekly", Name = "Weekly Limit Remaining", Window = "weekly", RemainingPercent = 48, ResetTime = demoWkReset }
                        }
                    },
                    new QuotaGroupInfo
                    {
                        Name = "Claude and GPT models",
                        Description = "Third-party models share an independent 5-hour and weekly quota.",
                        Buckets = new List<QuotaBucketInfo>
                        {
                            new QuotaBucketInfo { Id = "3p-5h", Name = "Five Hour Limit Remaining", Window = "5h", RemainingPercent = 100, ResetTime = "" },
                            new QuotaBucketInfo { Id = "3p-weekly", Name = "Weekly Limit Remaining", Window = "weekly", RemainingPercent = 100, ResetTime = "" }
                        }
                    }
                }
            });

            Action<Window> showOffscreen = w =>
            {
                w.ShowInTaskbar = false;
                w.WindowStartupLocation = WindowStartupLocation.Manual;
                w.Left = -12000;
                w.Top = -12000;
                w.Show();
                w.UpdateLayout();
            };

            Action<Window, string, double> exportPreview = (w, file, scale) =>
            {
                w.Dispatcher.Invoke(new Action(() => { }), DispatcherPriority.ApplicationIdle);
                w.UpdateLayout();
                var visual = (FrameworkElement)w.Content;
                double width = visual.ActualWidth + visual.Margin.Left + visual.Margin.Right;
                double height = visual.ActualHeight + visual.Margin.Top + visual.Margin.Bottom;
                var bmp = new RenderTargetBitmap((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                var bgVisual = new DrawingVisual();
                using (var dc = bgVisual.RenderOpen())
                {
                    dc.DrawRectangle(w.Background, null, new Rect(0, 0, width, height));
                }
                bmp.Render(bgVisual);
                bmp.Render(visual);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bmp));
                using (var fs = File.Create(Path.Combine(_auth.DeploymentRoot, file)))
                {
                    encoder.Save(fs);
                }
            };

            try
            {
                if (_accountList == null || _allButtons.Length != 9 || _minimizeToggle == null || _creditsBtn == null)
                    throw new InvalidOperationException("界面组件检查失败。");
                var verBlock = _mainWindow.FindName("AppVersionText") as TextBlock;
                var ghBtn = _mainWindow.FindName("GitHubLinkButton") as Button;
                if (verBlock == null || string.IsNullOrWhiteSpace(verBlock.Text) || !verBlock.Text.StartsWith("v", StringComparison.Ordinal))
                    throw new InvalidOperationException("主界面版本号展示缺失或格式无效。");
                if (ghBtn == null || !ghBtn.IsEnabled || !_auth.RepositoryUrl.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("主界面 GitHub 仓库直达链接按钮检查失败。");
                ghBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (_checkUpdateBtn == null || _checkUpdateText == null || !_checkUpdateBtn.IsEnabled)
                    throw new InvalidOperationException("主界面检查更新按钮缺失或未启用。");
                _checkUpdateBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

                // Verify AppUpdater version comparison, strict Release JSON parsing, SHA-256 parsing, and NTFS hot-swap safety
                if (AppUpdater.CompareVersions("1.0.2", "1.0.1") <= 0 ||
                    AppUpdater.CompareVersions("1.0.10", "1.0.2") <= 0 ||
                    AppUpdater.CompareVersions("1.0.2", "v1.0.2") != 0 ||
                    AppUpdater.CompareVersions("1.0.2", "1.0.2-beta.1") <= 0 ||
                    AppUpdater.CompareVersions("1.0.1", "1.0.2") >= 0)
                    throw new InvalidOperationException("在线更新 SemVer 版本比较检查失败。");

                string validRelJson = "{\"tag_name\":\"v1.0.9\",\"name\":\"v1.0.9\",\"draft\":false,\"prerelease\":false,\"html_url\":\"https://github.com/unisong/agy-auth/releases/tag/v1.0.9\",\"assets\":[{\"name\":\"agy-auth-windows-x64-v1.0.9.zip\",\"browser_download_url\":\"https://github.com/unisong/agy-auth/releases/download/v1.0.9/agy-auth-windows-x64-v1.0.9.zip\",\"size\":12345},{\"name\":\"SHA256SUMS.txt\",\"browser_download_url\":\"https://github.com/unisong/agy-auth/releases/download/v1.0.9/SHA256SUMS.txt\",\"size\":128}]}";
                var parsedRel = AppUpdater.ParseLatestReleaseJson(validRelJson, "https://github.com/unisong/agy-auth/releases/download/");
                if (parsedRel == null || parsedRel.Version != "1.0.9" || parsedRel.ZipAsset == null || parsedRel.SumsAsset == null)
                    throw new InvalidOperationException("在线更新 Release JSON 解析检查失败。");

                string badOriginJson = validRelJson.Replace("https://github.com/unisong/agy-auth/releases/download/", "https://evil.example.com/releases/download/");
                var parsedBad = AppUpdater.ParseLatestReleaseJson(badOriginJson, "https://github.com/unisong/agy-auth/releases/download/");
                if (parsedBad != null && (parsedBad.ZipAsset != null || parsedBad.SumsAsset != null))
                    throw new InvalidOperationException("在线更新未拦截非可信来源的资产下载地址。");

                string sampleHash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
                if (AppUpdater.ParseExpectedSha256(sampleHash + "  agy-auth-windows-x64-v1.0.9.zip\r\n", "agy-auth-windows-x64-v1.0.9.zip") != sampleHash ||
                    AppUpdater.ParseExpectedSha256(sampleHash + " *agy-auth-windows-x64-v1.0.9.zip\n", "agy-auth-windows-x64-v1.0.9.zip") != sampleHash)
                    throw new InvalidOperationException("在线更新 SHA256SUMS 解析检查失败。");

                string updaterSandbox = Path.Combine(Path.GetTempPath(), "agy-updater-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                try
                {
                    string sbDeployAgy = Path.Combine(updaterSandbox, @"deploy\agy-auth");
                    string sbDeployBin = Path.Combine(sbDeployAgy, "bin");
                    string sbDeployPriv = Path.Combine(sbDeployAgy, @"private\accounts");
                    string sbDeployLauncherDir = Path.Combine(updaterSandbox, @"deploy\launcher");
                    Directory.CreateDirectory(sbDeployBin);
                    Directory.CreateDirectory(sbDeployPriv);
                    Directory.CreateDirectory(sbDeployLauncherDir);

                    string liveMgr = Path.Combine(sbDeployBin, "AgyAuthManager.exe");
                    string liveCli = Path.Combine(sbDeployBin, "agy-auth.exe");
                    string liveLauncher = Path.Combine(sbDeployLauncherDir, "AntigravityLauncher.exe");
                    string livePrivAcct = Path.Combine(sbDeployPriv, "acct_test.json");
                    string liveSettings = Path.Combine(sbDeployAgy, "settings.json");
                    string liveUiState = Path.Combine(sbDeployAgy, "ui-state.json");
                    File.WriteAllText(liveMgr, "old-manager-v1", new UTF8Encoding(false));
                    File.WriteAllText(liveCli, "old-cli-v1", new UTF8Encoding(false));
                    File.WriteAllText(liveLauncher, "old-launcher-v1", new UTF8Encoding(false));
                    File.WriteAllText(livePrivAcct, "keep-private", new UTF8Encoding(false));
                    File.WriteAllText(liveSettings, "keep-settings", new UTF8Encoding(false));
                    File.WriteAllText(liveUiState, "keep-ui-state", new UTF8Encoding(false));

                    string sbPayload = Path.Combine(updaterSandbox, "payload");
                    string sbPayAgy = Path.Combine(sbPayload, "agy-auth");
                    Directory.CreateDirectory(Path.Combine(sbPayAgy, "bin"));
                    Directory.CreateDirectory(Path.Combine(sbPayAgy, "ui"));
                    Directory.CreateDirectory(Path.Combine(sbPayAgy, @"private\accounts"));
                    Directory.CreateDirectory(Path.Combine(sbPayload, "launcher"));
                    File.WriteAllText(Path.Combine(sbPayAgy, @"bin\AgyAuthManager.exe"), "new-manager-v2", new UTF8Encoding(false));
                    File.WriteAllText(Path.Combine(sbPayAgy, @"bin\agy-auth.exe"), "new-cli-v2", new UTF8Encoding(false));
                    File.WriteAllText(Path.Combine(sbPayAgy, @"ui\Main.xaml"), "<Window/>", new UTF8Encoding(false));
                    File.WriteAllText(Path.Combine(sbPayAgy, @"private\accounts\acct_test.json"), "MUST-NOT-OVERWRITE", new UTF8Encoding(false));
                    File.WriteAllText(Path.Combine(sbPayAgy, "settings.json"), "MUST-NOT-OVERWRITE", new UTF8Encoding(false));
                    File.WriteAllText(Path.Combine(sbPayload, @"launcher\AntigravityLauncher.exe"), "new-launcher-v2", new UTF8Encoding(false));

                    // Mark liveMgr ReadOnly to deterministically trigger the exact NTFS UnauthorizedAccessException -> rename-aside hot-swap path
                    File.SetAttributes(liveMgr, FileAttributes.ReadOnly);
                    AppUpdater.ApplyStagedUpdate(sbPayload, sbDeployAgy, new OnlineReleaseInfo { Version = "1.0.9", TagName = "v1.0.9" });
                    var asideFiles = Directory.GetFiles(sbDeployBin, "AgyAuthManager.old.*.exe");
                    if (File.ReadAllText(liveMgr, Encoding.UTF8) != "new-manager-v2" ||
                        File.ReadAllText(liveCli, Encoding.UTF8) != "new-cli-v2" ||
                        File.ReadAllText(liveLauncher, Encoding.UTF8) != "new-launcher-v2" ||
                        asideFiles.Length != 1)
                        throw new InvalidOperationException("在线更新 NTFS 进程中热替换检查失败。");
                    if (File.ReadAllText(livePrivAcct, Encoding.UTF8) != "keep-private" ||
                        File.ReadAllText(liveSettings, Encoding.UTF8) != "keep-settings" ||
                        File.ReadAllText(liveUiState, Encoding.UTF8) != "keep-ui-state")
                        throw new InvalidOperationException("在线更新未保护用户私密数据或本地配置。");
                    if (!File.ReadAllText(Path.Combine(sbDeployAgy, "deployment.json"), Encoding.UTF8).Contains("\"1.0.9\""))
                        throw new InvalidOperationException("在线更新未刷新 deployment.json 版本元数据。");

                    foreach (var af in asideFiles) { File.SetAttributes(af, FileAttributes.Normal); }
                    AppUpdater.CleanupStaleFiles(sbDeployAgy);
                    if (Directory.GetFiles(sbDeployBin, "*.old.*.exe").Length != 0)
                        throw new InvalidOperationException("在线更新重启后未清理旧版本残留文件。");
                }
                finally
                {
                    try { if (Directory.Exists(updaterSandbox)) Directory.Delete(updaterSandbox, true); } catch { }
                }

                showOffscreen(_mainWindow);
                SetAccountList(_auth.GetAccounts());
                _mainWindow.Dispatcher.Invoke(new Action(() => { }), DispatcherPriority.ApplicationIdle);
                Native.TrimMemory(false);

                // Measure real active memory footprint BEFORE RenderTargetBitmap preview exports
                double activeWsMb, activePrivMb;
                using (var curProc = Process.GetCurrentProcess())
                {
                    curProc.Refresh();
                    activeWsMb = Math.Round(curProc.WorkingSet64 / (1024.0 * 1024.0), 1);
                    activePrivMb = Math.Round(curProc.PrivateMemorySize64 / (1024.0 * 1024.0), 1);
                }

                exportPreview(_mainWindow, "ui-check.png", 1.0);
                exportPreview(_mainWindow, "ui-check-150.png", 1.5);
                exportPreview(_mainWindow, "ui-check-200.png", 2.0);

                // Verify DPI awareness
                var hwnd = new WindowInteropHelper(_mainWindow).Handle;
                int awareness = Native.GetAwarenessFromDpiAwarenessContext(Native.GetWindowDpiAwarenessContext(hwnd));
                if (awareness != 2) throw new InvalidOperationException("窗口没有启用每显示器 DPI 感知。");
                uint dpi = Native.GetDpiForWindow(hwnd);
                double renderDpi = VisualTreeHelper.GetDpi(_mainWindow).PixelsPerInchX;

                // Verify Mode Filter pills
                _filterCloud.IsChecked = true;
                if (_accountList.Items.Count != 1 || ((AccountRowViewModel)_accountList.Items[0]).Account.Id != "preview-cloud")
                    throw new InvalidOperationException("Cloud 模式筛选检查失败。");
                _filterConsumer.IsChecked = true;
                if (_accountList.Items.Count != 1 || ((AccountRowViewModel)_accountList.Items[0]).Account.Id != "preview-pro")
                    throw new InvalidOperationException("订阅模式筛选检查失败。");
                _filterAll.IsChecked = true;
                if (_accountList.Items.Count != 2) throw new InvalidOperationException("全部模式筛选检查失败。");

                // Verify Details button adapts for subscription account ("限额详情") and Cloud account ("赠金与消耗")
                if (!_creditsBtn.IsEnabled || Convert.ToString(_creditsBtn.Content) != "限额详情")
                    throw new InvalidOperationException("选中订阅账号时未启用并切换为限额详情按钮。");

                // Verify direct click on inline Subscription 5h/Weekly quota pill opens SubscriptionQuota detail window
                _accountList.UpdateLayout();
                var proItemContainer = _accountList.ItemContainerGenerator.ContainerFromIndex(1) as DependencyObject;
                Button rowQuotaBtn = FindVisualChildButton(proItemContainer);
                if (rowQuotaBtn == null || !(rowQuotaBtn.Tag is AccountRowViewModel))
                    throw new InvalidOperationException("未找到订阅账号行内嵌的可点击限额入口按钮。");
                bool pillOpenedQuota = false;
                var qt = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
                qt.Tick += delegate
                {
                    qt.Stop();
                    var dlg = _mainWindow.OwnedWindows.Count > 0 ? _mainWindow.OwnedWindows[0] : null;
                    if (dlg != null)
                    {
                        pillOpenedQuota = dlg.FindName("Kpi5hValue") != null && dlg.FindName("KpiWeeklyValue") != null;
                        dlg.Close();
                    }
                };
                qt.Start();
                rowQuotaBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                qt.Stop();
                if (!pillOpenedQuota || _accountList.SelectedIndex != 1)
                    throw new InvalidOperationException("点击行内订阅限额入口未直接打开 5h/周限额详情窗口。");

                var quotaPreview = SubscriptionQuotaUi.BuildQuotaWindow(proAcc, _mainWindow, LoadWindow, _auth, _quotasStore, true, null);
                try
                {
                    showOffscreen(quotaPreview);
                    exportPreview(quotaPreview, "ui-check-SubscriptionQuota.png", 1.5);
                }
                finally { quotaPreview.Close(); }

                // Verify SubscriptionQuotaSummary risk tiers, countdowns, and MergeSnapshot resilience
                var qRefNow = new DateTimeOffset(2026, 12, 16, 0, 0, 0, TimeSpan.Zero);
                var qTestSnap = new SubscriptionQuotaSnapshot
                {
                    UpdatedAt = qRefNow.ToString("O"),
                    Plan = "Pro",
                    FiveHour = new QuotaWindowInfo { RemainingPercent = 0, ResetsAt = qRefNow.AddHours(3).AddMinutes(45).ToString("O"), Group = "Gemini Models" },
                    Weekly = new QuotaWindowInfo { RemainingPercent = 20, ResetsAt = qRefNow.AddDays(2).AddHours(5).ToString("O"), Group = "Gemini Models" }
                };
                var qTestSum = SubscriptionQuotaSummary.Compute(qTestSnap, proAcc, qRefNow);
                if (!qTestSum.HasWindows || qTestSum.FiveHourRisk != 2 || qTestSum.WeeklyRisk != 1 ||
                    qTestSum.FiveHourResetShort != "3h45m" || qTestSum.WeeklyResetShort != "2天5h" ||
                    qTestSum.PlanBadgeLabel != "Pro 订阅")
                    throw new InvalidOperationException("订阅限额风险等级或重置倒计时计算失败。");

                var qTransientMerged = SubscriptionQuotasStore.MergeSnapshot(qTestSnap, new SubscriptionQuotaSnapshot
                {
                    UpdatedAt = qRefNow.AddMinutes(5).ToString("O"),
                    UsageError = "network"
                });
                if (!string.IsNullOrEmpty(qTransientMerged.UsageError) || qTransientMerged.Weekly == null ||
                    qTransientMerged.Weekly.RemainingPercent != 20 || string.IsNullOrWhiteSpace(qTransientMerged.LastError))
                    throw new InvalidOperationException("订阅限额瞬态网络失败未保留缓存数据。");

                var qForbiddenMerged = SubscriptionQuotasStore.MergeSnapshot(qTestSnap, new SubscriptionQuotaSnapshot
                {
                    UpdatedAt = qRefNow.AddMinutes(5).ToString("O"),
                    UsageError = "forbidden"
                });
                if (qForbiddenMerged.UsageError != "forbidden" || qForbiddenMerged.FiveHour != null || qForbiddenMerged.Weekly != null)
                    throw new InvalidOperationException("订阅限额 403 权限变更未正确更新状态。");

                // Verify direct click on inline CreditPillButton opens dashboard even while another row is selected
                _accountList.UpdateLayout();
                var cloudItemContainer = _accountList.ItemContainerGenerator.ContainerFromIndex(0) as DependencyObject;
                Button rowCreditBtn = FindVisualChildButton(cloudItemContainer);
                if (rowCreditBtn == null || !(rowCreditBtn.Tag is AccountRowViewModel))
                    throw new InvalidOperationException("未找到账号行内嵌的可点击赠金余额入口按钮。");
                bool pillOpenedDashboard = false;
                var pt = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
                pt.Tick += delegate
                {
                    pt.Stop();
                    var dlg = _mainWindow.OwnedWindows.Count > 0 ? _mainWindow.OwnedWindows[0] : null;
                    if (dlg != null)
                    {
                        pillOpenedDashboard = dlg.FindName("KpiRemaining") != null;
                        dlg.Close();
                    }
                };
                pt.Start();
                rowCreditBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                pt.Stop();
                if (!pillOpenedDashboard || _accountList.SelectedIndex != 0)
                    throw new InvalidOperationException("点击行内赠金余额入口未直接打开详情窗口。");

                if (!_creditsBtn.IsEnabled || Convert.ToString(_creditsBtn.Content) != "赠金与消耗")
                    throw new InvalidOperationException("选中 Cloud 账号时未启用赠金与消耗按钮。");
                var creditsPreview = CloudCreditsUi.BuildDashboardWindow(cloudAcc, _mainWindow, LoadWindow, _auth, _creditsStore, true, null);
                try
                {
                    showOffscreen(creditsPreview);
                    exportPreview(creditsPreview, "ui-check-CloudCredits.png", 1.5);
                }
                finally { creditsPreview.Close(); }

                foreach (var creditDlg in new[] { "CloudCreditSettings", "CloudCreditRecord" })
                {
                    var cp = LoadWindow(creditDlg);
                    try
                    {
                        if (creditDlg == "CloudCreditSettings")
                        {
                            var chk = cp.FindName("AutoSyncCheck") as CheckBox;
                            if (chk == null) throw new InvalidOperationException("缺少自动同步复选框。");
                            chk.IsChecked = true;
                        }
                        showOffscreen(cp);
                        exportPreview(cp, "ui-check-" + creditDlg + ".png", 1.5);
                    }
                    finally { cp.Close(); }
                }

                // Verify AutoSync default & staleness detection
                if (!new CloudCreditConfig().AutoSync)
                    throw new InvalidOperationException("自动同步默认开关应为开启。");
                if (!CloudCreditsStore.IsSyncStale(null, TimeSpan.FromMinutes(15)) ||
                    CloudCreditsStore.IsSyncStale(new CloudBillingSnapshot { UpdatedAt = DateTimeOffset.UtcNow.ToString("O") }, TimeSpan.FromMinutes(15)) ||
                    !CloudCreditsStore.IsSyncStale(new CloudBillingSnapshot { UpdatedAt = DateTimeOffset.UtcNow.AddMinutes(-20).ToString("O") }, TimeSpan.FromMinutes(15)))
                    throw new InvalidOperationException("云端同步过期检测逻辑失败。");

                // Verify local calibration math & warning threshold transition (warning -> critical)
                var localCfg = new CloudCreditConfig
                {
                    Currency = "USD",
                    TotalGrant = 300.0,
                    WarningPercent = 80,
                    Configured = true,
                    Records = new List<CreditLedgerRecord>
                    {
                        new CreditLedgerRecord { Id = "r1", Date = today.AddDays(-2).ToString("yyyy-MM-dd"), Kind = "balance", Amount = 260.0 },
                        new CreditLedgerRecord { Id = "r2", Date = today.AddDays(-1).ToString("yyyy-MM-dd"), Kind = "balance", Amount = 50.0 }
                    }
                };
                var warnSum = CloudCreditSummary.Compute(localCfg, cloudAcc, today);
                if (Math.Abs(warnSum.UsedTotal - 250.0) > 0.01 || Math.Abs(warnSum.Remaining - 50.0) > 0.01 || Math.Abs(warnSum.Recent7dSpend - 210.0) > 0.01 || warnSum.RiskLevel != 1)
                    throw new InvalidOperationException("本地赠金余额校准与预警阈值计算失败。");

                // Verify MergeSync preserves previous good BigQuery data when transient network error occurs
                var prevGood = _creditsStore.Get(cloudAcc.Id).LastSync;
                var failedFresh = new CloudBillingSnapshot
                {
                    UpdatedAt = DateTimeOffset.UtcNow.ToString("O"),
                    BillingStatus = "error",
                    BillingMessage = "quota network failure",
                    BqStatus = "error",
                    BqMessage = "quota network failure"
                };
                var mergedKeep = CloudCreditsStore.MergeSync(prevGood, failedFresh);
                if (mergedKeep.BqStatus != "ok" || Math.Abs(mergedKeep.BqCreditsUsed - 45.50) > 0.01 ||
                    mergedKeep.Budgets.Count != 1 || string.IsNullOrWhiteSpace(mergedKeep.LastError))
                    throw new InvalidOperationException("瞬态同步失败未保留上次有效的 BigQuery 与预算数据。");

                // Verify post-BigQuery balance calibration bridges export lag without double-counting and auto-expires once BigQuery catches up
                string yesterdayStr = today.AddDays(-1).ToString("yyyy-MM-dd");
                string todayStr = today.ToString("yyyy-MM-dd");
                var handoffCfg = new CloudCreditConfig
                {
                    Currency = "JPY",
                    TotalGrant = 50000.0,
                    BaselineUsed = 0.0,
                    WarningPercent = 80,
                    Configured = true,
                    Records = new List<CreditLedgerRecord>
                    {
                        new CreditLedgerRecord { Id = "h1", Date = todayStr, Kind = "balance", Amount = 37500.0 }
                    },
                    LastSync = new CloudBillingSnapshot
                    {
                        UpdatedAt = DateTimeOffset.UtcNow.ToString("O"),
                        BillingStatus = "ok",
                        BqStatus = "ok",
                        BqFirstDate = today.AddDays(-10).ToString("yyyy-MM-dd"),
                        BqLastDate = yesterdayStr,
                        BqGrossCost = 10000.0,
                        BqCreditsUsed = 10000.0,
                        Daily = new List<DailySpendPoint>
                        {
                            new DailySpendPoint { Date = yesterdayStr, GrossCost = 500.0, CreditUsed = 500.0 }
                        }
                    }
                };
                var pendingSum = CloudCreditSummary.Compute(handoffCfg, cloudAcc, today);
                if (Math.Abs(pendingSum.UsedTotal - 12500.0) > 0.02 || Math.Abs(pendingSum.Remaining - 37500.0) > 0.02 ||
                    Math.Abs(pendingSum.Recent7dSpend - 3000.0) > 0.05)
                    throw new InvalidOperationException("BigQuery 延迟期实时校准差额桥接计算失败。");

                // Simulate BigQuery catching up with today's export: pending gap must auto-expire to 0 (no double-counting!)
                handoffCfg.LastSync.BqLastDate = todayStr;
                handoffCfg.LastSync.BqGrossCost = 12500.0;
                handoffCfg.LastSync.BqCreditsUsed = 12500.0;
                handoffCfg.LastSync.Daily.Add(new DailySpendPoint { Date = todayStr, GrossCost = 2500.0, CreditUsed = 2500.0 });
                var caughtUpSum = CloudCreditSummary.Compute(handoffCfg, cloudAcc, today);
                if (Math.Abs(caughtUpSum.UsedTotal - 12500.0) > 0.02 || Math.Abs(caughtUpSum.Remaining - 37500.0) > 0.02)
                    throw new InvalidOperationException("BigQuery 追平当日账单后发生重复累计。");

                // Preview RemoveProfile dialog
                var removePreview = CreateRemoveProfileDialog(cloudAcc);
                try { showOffscreen(removePreview); exportPreview(removePreview, "ui-check-RemoveProfile.png", 1.5); }
                finally { removePreview.Close(); }

                // Verify empty state
                SetAccountList(new AccountListData());
                if (_switchBtn.IsEnabled || _shortcutBtn.IsEnabled || _removeBtn.IsEnabled || _editAliasBtn.IsEnabled || _creditsBtn.IsEnabled)
                    throw new InvalidOperationException("空列表仍可操作配置。");
                exportPreview(_mainWindow, "ui-check-empty.png", 1.0);

                // Verify selection & EditAlias dialog
                var demo = new AccountInfo { Id = "preview", Stored = true, Active = true, Email = "writer@example.com", Alias = "pro", AuthMethod = "consumer" };
                var sibling = new AccountInfo { Id = "preview-cloud", Stored = true, Active = false, Email = "writer@example.com", Alias = "cloud-credit", AuthMethod = "gcp", ProjectId = "example-project", Region = "global" };
                var aliasData = new AccountListData { Accounts = new List<AccountInfo> { demo, sibling }, Current = demo };
                int aliasCalls = 0;
                _auth.TestGetAccounts = () => aliasData;
                _auth.TestSetAlias = (id, alias) =>
                {
                    if (id != sibling.Id) throw new InvalidOperationException("选中了错误的配置。");
                    aliasCalls++;
                    sibling.Alias = alias;
                };
                SetAccountList(aliasData);
                _accountList.SelectedIndex = 1;

                foreach (bool confirmAlias in new[] { false, true })
                {
                    Exception aliasErr = null;
                    var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
                    t.Tick += delegate
                    {
                        t.Stop();
                        var dlg = _mainWindow.OwnedWindows.Count > 0 ? _mainWindow.OwnedWindows[0] : null;
                        if (dlg == null) return;
                        try
                        {
                            if (!confirmAlias) exportPreview(dlg, "ui-check-EditAlias.png", 1.5);
                            var field = (TextBox)dlg.FindName("AliasInput");
                            var save = (Button)dlg.FindName("SaveAliasButton");
                            if (field.Text != "cloud-credit") throw new InvalidOperationException("未显示所选配置的原别名。");
                            field.Text = "123";
                            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            if (((UIElement)dlg.FindName("ValidationMessage")).Visibility != Visibility.Visible || aliasCalls != 0)
                                throw new InvalidOperationException("无效别名未被拦截。");
                            field.Text = "工作-cloud";
                            if (confirmAlias) save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            else dlg.DialogResult = false;
                        }
                        catch (Exception ex) { aliasErr = ex; dlg.Close(); }
                    };
                    t.Start();
                    EditSelectedAliasFlow();
                    t.Stop();
                    if (aliasErr != null) throw aliasErr;
                    string expected = confirmAlias ? "工作-cloud" : "cloud-credit";
                    var curSel = (AccountRowViewModel)_accountList.SelectedItem;
                    if (aliasCalls != (confirmAlias ? 1 : 0) || curSel.Alias != expected || ((AccountRowViewModel)_accountList.Items[0]).Alias != "pro")
                        throw new InvalidOperationException("保存或取消别名后列表状态错误。");
                }

                // Compact preview
                SetAccountList(new AccountListData { Accounts = new List<AccountInfo> { demo }, Current = demo });
                _mainWindow.Width = _mainWindow.MinWidth;
                _mainWindow.Height = _mainWindow.MinHeight;
                exportPreview(_mainWindow, "ui-check-compact.png", 1.0);

                // Preview AccountDetails and GoogleAuthorization dialogs
                foreach (var dlgName in new[] { "AccountDetails", "GoogleAuthorization" })
                {
                    var preview = LoadWindow(dlgName);
                    try
                    {
                        if (dlgName == "GoogleAuthorization") ((TextBlock)preview.FindName("TargetEmail")).Text = "writer@example.com";
                        showOffscreen(preview);
                        exportPreview(preview, "ui-check-" + dlgName + ".png", 1.5);
                    }
                    finally { preview.Close(); }
                }

                // Validate AccountDetails form logic
                Exception formErr = null;
                AccountDetailsResult testDetails = null;
                var ft = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
                ft.Tick += delegate
                {
                    ft.Stop();
                    var dlg = _mainWindow.OwnedWindows.Count > 0 ? _mainWindow.OwnedWindows[0] : null;
                    if (dlg == null) return;
                    try
                    {
                        var next = (Button)dlg.FindName("NextButton");
                        next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        if (((UIElement)dlg.FindName("ValidationMessage")).Visibility != Visibility.Visible)
                            throw new InvalidOperationException("空邮箱校验失效。");
                        ((CheckBox)dlg.FindName("CloudCheck")).IsChecked = true;
                        if (!((TextBox)dlg.FindName("ProjectInput")).IsEnabled)
                            throw new InvalidOperationException("Cloud 项目输入状态失效。");
                        ((TextBox)dlg.FindName("EmailInput")).Text = "preview@example.com";
                        ((TextBox)dlg.FindName("AliasInput")).Text = "ui-preview";
                        ((TextBox)dlg.FindName("ProjectInput")).Text = "preview-project";
                        next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                    catch (Exception ex) { formErr = ex; dlg.Close(); }
                };
                ft.Start();
                testDetails = RequestAccountDetails();
                ft.Stop();
                if (formErr != null) throw formErr;
                if (testDetails == null || !testDetails.Cloud || testDetails.Email != "preview@example.com" || testDetails.Project != "preview-project")
                    throw new InvalidOperationException("账号表单返回值检查失败。");

                // Validate Delete Cancel & Confirm with fake backend
                var removeRows = new List<AccountInfo> { demo };
                int removeCalls = 0;
                string lastRemovedId = null;
                _auth.TestGetAccounts = () => new AccountListData { Accounts = new List<AccountInfo>(removeRows), Current = demo };
                _auth.TestRemoveProfile = id => { removeCalls++; lastRemovedId = id; removeRows.RemoveAll(r => r.Id == id); };
                SetAccountList(_auth.GetAccounts());
                _busy = true;
                UpdateSelectionState();
                if (_removeBtn.IsEnabled || _editAliasBtn.IsEnabled) throw new InvalidOperationException("操作进行中仍允许删除或编辑。");
                _busy = false;
                UpdateSelectionState();

                foreach (bool confirm in new[] { false, true })
                {
                    Exception remErr = null;
                    var rt = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
                    rt.Tick += delegate
                    {
                        rt.Stop();
                        var dlg = _mainWindow.OwnedWindows.Count > 0 ? _mainWindow.OwnedWindows[0] : null;
                        if (dlg == null) return;
                        try
                        {
                            if (((TextBlock)dlg.FindName("ProfileEmail")).Text != "writer@example.com" || !((TextBlock)dlg.FindName("ProfileDetails")).Text.Contains("pro"))
                                throw new InvalidOperationException("删除确认未显示目标配置。");
                            if (!((Button)dlg.FindName("CancelRemoveButton")).IsDefault || ((UIElement)dlg.FindName("CurrentNotice")).Visibility != Visibility.Visible)
                                throw new InvalidOperationException("删除确认的默认按钮或当前登录提示不正确。");
                            if (confirm) ((Button)dlg.FindName("ConfirmRemoveButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            else dlg.DialogResult = false;
                        }
                        catch (Exception ex) { remErr = ex; dlg.Close(); }
                    };
                    rt.Start();
                    RemoveSelectedFlowAsync().GetAwaiter().GetResult();
                    rt.Stop();
                    if (remErr != null) throw remErr;
                    if (!confirm && (removeCalls != 0 || _accountList.Items.Count != 1))
                        throw new InvalidOperationException("取消删除仍改动了配置。");
                }
                if (removeCalls != 1 || lastRemovedId != "preview" || _accountList.Items.Count != 0 || _removeBtn.IsEnabled)
                    throw new InvalidOperationException("确认删除或刷新列表失败。");
                if (((TextBlock)_mainWindow.FindName("CurrentEmail")).Text != "writer@example.com")
                    throw new InvalidOperationException("删除保存配置后当前登录信息丢失。");

                // Validate Close-to-Tray intercept + memory trim
                _minimizeToggle.IsChecked = true;
                _mainWindow.Close(); // Should intercept & hide instead of closing!
                if (_mainWindow.IsVisible || !_isHiddenToTray)
                    throw new InvalidOperationException("开启最小化到托盘后关闭窗口未隐藏到托盘。");

                Native.TrimMemory(true);
                double trayWsMb;
                using (var curProc = Process.GetCurrentProcess())
                {
                    curProc.Refresh();
                    trayWsMb = Math.Round(curProc.WorkingSet64 / (1024.0 * 1024.0), 1);
                }

                // Verify tray restore & force exit
                _mainWindow.Show();
                _isHiddenToTray = false;
                _minimizeToggle.IsChecked = false;
                if (_auth.MinimizeToTray) throw new InvalidOperationException("关闭最小化到托盘开关未生效。");

                _forceExit = true;
                _mainWindow.Close();

                Console.WriteLine(string.Format(
                    "GUI_COMPONENTS_OK; Host=NativeWPF; PerMonitorDpiAware=True; WindowDpi={0}; RenderDpi={1}; PreviewScales=100,150,200; FilterPills=OK; CloudCredits=OK; OnlineUpdater=OK; EmptyAndSelection=OK; DialogsAndValidation=OK; DeleteCancelAndConfirm=OK; EditAlias=OK; CloseToTray=OK; ActiveWS={2}MB; ActivePriv={3}MB; TrayWS={4}MB",
                    dpi, renderDpi, activeWsMb, activePrivMb, trayWsMb));
                return 0;
            }
            finally
            {
                _forceExit = true;
                try { if (_mainWindow != null && _mainWindow.IsLoaded) _mainWindow.Close(); } catch { }
                CleanupNativeResources();
            }
        }

        #endregion
    }

    #endregion

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Native.SetCurrentProcessExplicitAppUserModelID("Antigravity.AccountManager");
            Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
            Native.SetThreadDpiAwarenessContext(new IntPtr(-4));
            AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges", false);
            AppContext.SetSwitch("Switch.System.Windows.DoNotUsePresentationDpiCapabilityTier2OrGreater", false);

            // Software rendering avoids loading heavy Direct3D9 / GPU driver heaps (~80-110 MB on NVIDIA GPUs)
            // while remaining instant and razor-sharp for static Fluent desktop UI.
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;

            bool selfTest = false;
            bool afterUpdate = false;
            bool checkUpdate = false;
            int waitPid = 0;
            string updatedTo = "";
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i] ?? "";
                if (string.Equals(a, "--self-test", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "-SelfTest", StringComparison.OrdinalIgnoreCase))
                {
                    selfTest = true;
                }
                else if (string.Equals(a, "--after-update", StringComparison.OrdinalIgnoreCase))
                {
                    afterUpdate = true;
                }
                else if (string.Equals(a, "--check-update", StringComparison.OrdinalIgnoreCase))
                {
                    checkUpdate = true;
                }
                else if (a.StartsWith("--wait-pid=", StringComparison.OrdinalIgnoreCase))
                {
                    int parsed;
                    if (int.TryParse(a.Substring("--wait-pid=".Length).Trim(), out parsed) && parsed > 0)
                        waitPid = parsed;
                }
                else if (a.StartsWith("--updated-to=", StringComparison.OrdinalIgnoreCase))
                {
                    updatedTo = a.Substring("--updated-to=".Length).Trim().Trim('"');
                }
            }

            string exeDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            string deploymentRoot = Path.GetFileName(exeDir).Equals("bin", StringComparison.OrdinalIgnoreCase)
                ? Directory.GetParent(exeDir).FullName
                : exeDir;

            if (!selfTest && waitPid > 0)
            {
                try
                {
                    using (var oldProc = Process.GetProcessById(waitPid))
                    {
                        if (!oldProc.HasExited) oldProc.WaitForExit(8000);
                    }
                }
                catch { }
            }

            try
            {
                var auth = new AuthService(deploymentRoot);
                var app = new ManagerApp(auth, selfTest, updatedTo, checkUpdate);
                if (selfTest) return app.RunSelfTest();

                Mutex mutex = null;
                bool createdNew = false;
                try
                {
                    int attempts = afterUpdate ? 30 : 1;
                    for (int attempt = 0; attempt < attempts; attempt++)
                    {
                        mutex = new Mutex(true, @"Local\Antigravity.AccountManager.SingleInstance.v1", out createdNew);
                        if (createdNew) break;
                        if (attempt + 1 < attempts)
                        {
                            mutex.Dispose();
                            mutex = null;
                            Thread.Sleep(100);
                        }
                    }

                    if (!createdNew)
                    {
                        if (checkUpdate)
                        {
                            bool signaledUpdate = false;
                            try
                            {
                                using (var updEvt = EventWaitHandle.OpenExisting(@"Local\Antigravity.AccountManager.CheckUpdate.v1"))
                                {
                                    updEvt.Set();
                                    signaledUpdate = true;
                                }
                            }
                            catch { }
                            if (signaledUpdate) return 0;
                        }
                        try
                        {
                            using (var evt = EventWaitHandle.OpenExisting(@"Local\Antigravity.AccountManager.Activate.v1"))
                            {
                                evt.Set();
                            }
                        }
                        catch { }
                        return 0;
                    }

                    // Clean up leftover .old.*.exe / .next / update-stage files from a prior seamless update
                    AppUpdater.CleanupStaleFiles(deploymentRoot);

                    using (var activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Antigravity.AccountManager.Activate.v1"))
                    using (var checkUpdateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Antigravity.AccountManager.CheckUpdate.v1"))
                    {
                        app.RunInteractive(activateEvent, checkUpdateEvent);
                        return 0;
                    }
                }
                finally
                {
                    if (mutex != null) mutex.Dispose();
                }
            }
            catch (Exception ex)
            {
                if (selfTest)
                {
                    Console.Error.WriteLine(ex.ToString());
                    return 1;
                }
                MessageBox.Show(ex.Message, "Antigravity 账号管理启动失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                return 1;
            }
        }
    }
}
