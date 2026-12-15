using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace AgyAuthManager
{
    #region Subscription Quota Models & View Models

    internal sealed class QuotaWindowInfo
    {
        public int RemainingPercent;
        public string ResetsAt = "";
        public string Group = "";
    }

    internal sealed class QuotaBucketInfo
    {
        public string Id = "";
        public string Name = "";
        public string Window = "";
        public int RemainingPercent;
        public string ResetTime = "";
    }

    internal sealed class QuotaGroupInfo
    {
        public string Name = "";
        public string Description = "";
        public List<QuotaBucketInfo> Buckets = new List<QuotaBucketInfo>();
    }

    internal sealed class SubscriptionQuotaSnapshot
    {
        public string UpdatedAt = "";
        public string Plan = "";
        public string Description = "";
        public string UsageError = "";
        public string LastError = "";
        public QuotaWindowInfo FiveHour;
        public QuotaWindowInfo Weekly;
        public List<QuotaGroupInfo> Groups = new List<QuotaGroupInfo>();
    }

    public sealed class QuotaGroupCardViewModel
    {
        public string GroupName { get; set; }
        public string GroupDesc { get; set; }
        public Visibility GroupDescVisibility { get; set; }
        public string FiveHourPctText { get; set; }
        public string FiveHourResetText { get; set; }
        public double FiveHourBarWidth { get; set; }
        public Brush FiveHourBarBrush { get; set; }
        public Brush FiveHourFg { get; set; }
        public string WeeklyPctText { get; set; }
        public string WeeklyResetText { get; set; }
        public double WeeklyBarWidth { get; set; }
        public Brush WeeklyBarBrush { get; set; }
        public Brush WeeklyFg { get; set; }
    }

    internal sealed class SubscriptionQuotaSummary
    {
        public bool HasSnapshot;
        public bool HasWindows;
        public bool HasFiveHour;
        public bool HasWeekly;
        public bool IsStaleWarning;
        public string Plan = "";
        public string PlanBadgeLabel = "订阅模式";
        public string HeroModeLabel = "Google 订阅模式";
        public string UsageError = "";
        public string LastError = "";
        public string UpdatedAt = "";

        public int FiveHourPct;
        public int FiveHourRisk; // 0=healthy, 1=warning, 2=critical
        public string FiveHourText = "—";
        public string FiveHourGroup = "";
        public string FiveHourResetShort = "";
        public string FiveHourResetFull = "未触发计时";
        public double FiveHourBarWidth;
        public Brush FiveHourBg = Palette.SlateSoft;
        public Brush FiveHourBorder = Palette.SlateBorder;
        public Brush FiveHourFg = Palette.SlateInk;
        public Brush FiveHourBarBrush = Palette.SlateAccent;

        public int WeeklyPct;
        public int WeeklyRisk; // 0=healthy, 1=warning, 2=critical
        public string WeeklyText = "—";
        public string WeeklyGroup = "";
        public string WeeklyResetShort = "";
        public string WeeklyResetFull = "未触发计时";
        public double WeeklyBarWidth;
        public Brush WeeklyBg = Palette.SlateSoft;
        public Brush WeeklyBorder = Palette.SlateBorder;
        public Brush WeeklyFg = Palette.SlateInk;
        public Brush WeeklyBarBrush = Palette.SlateAccent;

        public Visibility QuotaDualPillsVisibility = Visibility.Collapsed;
        public Visibility QuotaStateBadgeVisibility = Visibility.Visible;
        public string QuotaStateText = "正在读取限额…";
        public Brush QuotaStateBg = Palette.SlateSoft;
        public Brush QuotaStateBorder = Palette.SlateBorder;
        public Brush QuotaStateFg = Palette.SlateInk;
        public string QuotaSubtext = "后台同步 5h 与周限额…";
        public Brush QuotaSubtextFg = Palette.SlateInk;
        public string QuotaTooltip = "点击查看订阅 5h 与周限额详情";
        public string HeroResetSummary = "";
        public string TrayTag = "订阅";

        public List<QuotaGroupCardViewModel> GroupCards = new List<QuotaGroupCardViewModel>();

        public static int GetWindowRisk(int pct)
        {
            if (pct <= 10) return 2;
            if (pct <= 30) return 1;
            return 0;
        }

        private static void ApplyRiskPalette(int risk, out Brush bg, out Brush border, out Brush fg, out Brush bar)
        {
            if (risk == 2)
            {
                bg = Palette.RedSoft;
                border = Palette.RedBorder;
                fg = Palette.RedInk;
                bar = Palette.RedBar;
            }
            else if (risk == 1)
            {
                bg = Palette.AmberSoft;
                border = Palette.AmberBorder;
                fg = Palette.AmberInk;
                bar = Palette.AmberBar;
            }
            else
            {
                bg = Palette.EmeraldSoft;
                border = Palette.EmeraldBorder;
                fg = Palette.EmeraldInk;
                bar = Palette.EmeraldDot;
            }
        }

        public static string NormalizeWindow(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            if (s == "5h" || s == "5-hour" || s == "five_hour" || s == "five-hour") return "5h";
            if (s == "weekly" || s == "week") return "weekly";
            return "";
        }

        public static string FormatResetShort(string raw, DateTimeOffset nowUtc)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            DateTimeOffset dto;
            if (!DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out dto))
                return "";
            TimeSpan rem = dto.ToUniversalTime() - nowUtc;
            if (rem.TotalSeconds <= 0) return "即将重置";
            if (rem.TotalMinutes < 1) return "<1分";
            if (rem.TotalHours < 1)
                return string.Format(CultureInfo.InvariantCulture, "{0}分", (int)Math.Ceiling(rem.TotalMinutes));
            if (rem.TotalHours < 24)
            {
                int h = (int)rem.TotalHours;
                int m = rem.Minutes;
                return m > 0
                    ? string.Format(CultureInfo.InvariantCulture, "{0}h{1:00}m", h, m)
                    : string.Format(CultureInfo.InvariantCulture, "{0}h", h);
            }
            int d = (int)rem.TotalDays;
            int rh = rem.Hours;
            return rh > 0
                ? string.Format(CultureInfo.InvariantCulture, "{0}天{1}h", d, rh)
                : string.Format(CultureInfo.InvariantCulture, "{0}天", d);
        }

        public static string FormatResetFull(string raw, DateTimeOffset nowUtc)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "满额未触发重置计时";
            DateTimeOffset dto;
            if (!DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out dto))
                return raw;
            DateTimeOffset localReset = dto.ToLocalTime();
            DateTimeOffset localNow = nowUtc.ToLocalTime();
            string stamp = localReset.Date == localNow.Date
                ? ("今天 " + localReset.ToString("HH:mm", CultureInfo.InvariantCulture))
                : localReset.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
            string shortRem = FormatResetShort(raw, nowUtc);
            if (shortRem == "即将重置")
                return stamp + "（已到重置时间，可刷新）";
            return string.Format("{0}（{1} 后重置）", stamp, shortRem);
        }

        public static string FormatResetCompact(string raw, DateTimeOffset nowUtc)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "未触发计时";
            DateTimeOffset dto;
            if (!DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out dto))
                return raw;
            DateTimeOffset localReset = dto.ToLocalTime();
            DateTimeOffset localNow = nowUtc.ToLocalTime();
            string stamp = localReset.Date == localNow.Date
                ? localReset.ToString("HH:mm", CultureInfo.InvariantCulture)
                : localReset.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
            string shortRem = FormatResetShort(raw, nowUtc);
            if (shortRem == "即将重置")
                return stamp + "（即将重置）";
            return string.Format("{0}（剩 {1}）", stamp, shortRem);
        }

        public static string FormatSyncStamp(string raw)
        {
            DateTimeOffset dto;
            if (!string.IsNullOrWhiteSpace(raw) &&
                DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out dto))
            {
                return dto.ToLocalTime().ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
            }
            return raw ?? "";
        }

        private static string FormatPlanBadge(string plan)
        {
            string p = (plan ?? "").Trim();
            if (string.IsNullOrEmpty(p)) return "订阅模式";
            if (string.Equals(p, "Pro", StringComparison.OrdinalIgnoreCase)) return "Pro 订阅";
            if (string.Equals(p, "Ultra", StringComparison.OrdinalIgnoreCase)) return "Ultra 订阅";
            if (string.Equals(p, "Free", StringComparison.OrdinalIgnoreCase)) return "Free 订阅";
            if (string.Equals(p, "Standard", StringComparison.OrdinalIgnoreCase)) return "标准订阅";
            return p + " 订阅";
        }

        private static string FormatHeroMode(string plan)
        {
            string p = (plan ?? "").Trim();
            if (string.IsNullOrEmpty(p)) return "Google 订阅模式";
            return "Google " + p + " 订阅";
        }

        private static int ClampPct(int pct)
        {
            if (pct < 0) return 0;
            if (pct > 100) return 100;
            return pct;
        }

        public static SubscriptionQuotaSummary Compute(SubscriptionQuotaSnapshot snap, AccountInfo acc, DateTimeOffset? nowOverride = null)
        {
            DateTimeOffset nowUtc = (nowOverride ?? DateTimeOffset.UtcNow).ToUniversalTime();
            var s = new SubscriptionQuotaSummary();
            if (snap == null)
            {
                s.HasSnapshot = false;
                s.QuotaDualPillsVisibility = Visibility.Collapsed;
                s.QuotaStateBadgeVisibility = Visibility.Visible;
                s.QuotaStateText = "正在读取限额…";
                s.QuotaStateBg = Palette.SlateSoft;
                s.QuotaStateBorder = Palette.SlateBorder;
                s.QuotaStateFg = Palette.SlateInk;
                s.QuotaSubtext = "后台同步 5h 与周限额…";
                s.QuotaSubtextFg = Palette.SlateInk;
                s.QuotaTooltip = "正在后台查询 Google Antigravity 5h 与周限额，点击也可立即查看并刷新";
                s.TrayTag = "订阅";
                return s;
            }

            s.HasSnapshot = true;
            s.UpdatedAt = snap.UpdatedAt ?? "";
            s.Plan = snap.Plan ?? "";
            s.PlanBadgeLabel = FormatPlanBadge(s.Plan);
            s.HeroModeLabel = FormatHeroMode(s.Plan);
            s.UsageError = snap.UsageError ?? "";
            s.LastError = snap.LastError ?? "";
            s.IsStaleWarning = !string.IsNullOrWhiteSpace(s.LastError);

            QuotaWindowInfo fh = snap.FiveHour;
            QuotaWindowInfo wk = snap.Weekly;
            if ((fh == null || wk == null) && snap.Groups != null && snap.Groups.Count > 0)
            {
                QuotaWindowInfo derivedFh, derivedWk;
                SubscriptionQuotasStore.DeriveWindowsFromGroups(snap.Groups, out derivedFh, out derivedWk);
                if (fh == null) fh = derivedFh;
                if (wk == null) wk = derivedWk;
            }

            s.HasFiveHour = fh != null && string.IsNullOrEmpty(s.UsageError);
            s.HasWeekly = wk != null && string.IsNullOrEmpty(s.UsageError);
            s.HasWindows = s.HasFiveHour || s.HasWeekly;

            if (s.HasFiveHour)
            {
                s.FiveHourPct = ClampPct(fh.RemainingPercent);
                s.FiveHourRisk = GetWindowRisk(s.FiveHourPct);
                s.FiveHourText = s.FiveHourPct.ToString(CultureInfo.InvariantCulture) + "%";
                s.FiveHourGroup = fh.Group ?? "";
                s.FiveHourResetShort = FormatResetShort(fh.ResetsAt, nowUtc);
                s.FiveHourResetFull = FormatResetFull(fh.ResetsAt, nowUtc);
                s.FiveHourBarWidth = s.FiveHourPct <= 0 ? 0.0 : Math.Max(2.0, Math.Round(24.0 * (s.FiveHourPct / 100.0), 1));
                ApplyRiskPalette(s.FiveHourRisk, out s.FiveHourBg, out s.FiveHourBorder, out s.FiveHourFg, out s.FiveHourBarBrush);
            }

            if (s.HasWeekly)
            {
                s.WeeklyPct = ClampPct(wk.RemainingPercent);
                s.WeeklyRisk = GetWindowRisk(s.WeeklyPct);
                s.WeeklyText = s.WeeklyPct.ToString(CultureInfo.InvariantCulture) + "%";
                s.WeeklyGroup = wk.Group ?? "";
                s.WeeklyResetShort = FormatResetShort(wk.ResetsAt, nowUtc);
                s.WeeklyResetFull = FormatResetFull(wk.ResetsAt, nowUtc);
                s.WeeklyBarWidth = s.WeeklyPct <= 0 ? 0.0 : Math.Max(2.0, Math.Round(24.0 * (s.WeeklyPct / 100.0), 1));
                ApplyRiskPalette(s.WeeklyRisk, out s.WeeklyBg, out s.WeeklyBorder, out s.WeeklyFg, out s.WeeklyBarBrush);
            }

            // Build per-group cards for detail modal
            if (snap.Groups != null)
            {
                foreach (var g in snap.Groups)
                {
                    if (g == null) continue;
                    QuotaBucketInfo b5 = FindLowestBucket(g.Buckets, "5h");
                    QuotaBucketInfo bw = FindLowestBucket(g.Buckets, "weekly");
                    if (b5 == null && bw == null) continue;

                    int p5 = b5 != null ? ClampPct(b5.RemainingPercent) : -1;
                    int pw = bw != null ? ClampPct(bw.RemainingPercent) : -1;
                    Brush bg5, bd5, fg5, bar5;
                    Brush bgw, bdw, fgw, barw;
                    if (p5 >= 0) ApplyRiskPalette(GetWindowRisk(p5), out bg5, out bd5, out fg5, out bar5);
                    else { bg5 = Palette.SlateSoft; bd5 = Palette.SlateBorder; fg5 = Palette.SlateInk; bar5 = Palette.SlateAccent; }
                    if (pw >= 0) ApplyRiskPalette(GetWindowRisk(pw), out bgw, out bdw, out fgw, out barw);
                    else { bgw = Palette.SlateSoft; bdw = Palette.SlateBorder; fgw = Palette.SlateInk; barw = Palette.SlateAccent; }

                    s.GroupCards.Add(new QuotaGroupCardViewModel
                    {
                        GroupName = string.IsNullOrWhiteSpace(g.Name) ? "模型分组" : g.Name,
                        GroupDesc = g.Description ?? "",
                        GroupDescVisibility = string.IsNullOrWhiteSpace(g.Description) ? Visibility.Collapsed : Visibility.Visible,
                        FiveHourPctText = p5 >= 0 ? (p5.ToString(CultureInfo.InvariantCulture) + "%") : "—",
                        FiveHourResetText = b5 != null ? FormatResetCompact(b5.ResetTime, nowUtc) : "—",
                        FiveHourBarWidth = p5 <= 0 ? 0.0 : Math.Max(4.0, Math.Round(220.0 * (p5 / 100.0), 1)),
                        FiveHourBarBrush = bar5,
                        FiveHourFg = fg5,
                        WeeklyPctText = pw >= 0 ? (pw.ToString(CultureInfo.InvariantCulture) + "%") : "—",
                        WeeklyResetText = bw != null ? FormatResetCompact(bw.ResetTime, nowUtc) : "—",
                        WeeklyBarWidth = pw <= 0 ? 0.0 : Math.Max(4.0, Math.Round(220.0 * (pw / 100.0), 1)),
                        WeeklyBarBrush = barw,
                        WeeklyFg = fgw
                    });
                }
            }

            if (s.HasWindows)
            {
                s.QuotaDualPillsVisibility = Visibility.Visible;
                s.QuotaStateBadgeVisibility = Visibility.Collapsed;

                string fhResetPart = string.IsNullOrEmpty(s.FiveHourResetShort)
                    ? "满额"
                    : (s.FiveHourResetShort == "即将重置" ? "即将重置" : (s.FiveHourResetShort + "重置"));
                string wkResetPart = string.IsNullOrEmpty(s.WeeklyResetShort)
                    ? "满额"
                    : (s.WeeklyResetShort == "即将重置" ? "即将重置" : (s.WeeklyResetShort + "重置"));

                if (s.HasFiveHour && s.FiveHourPct <= 0)
                {
                    s.QuotaSubtext = string.Format("⚠ 5h 已耗尽（{0}）· 周 {1}", fhResetPart, wkResetPart);
                    s.QuotaSubtextFg = Palette.RedInk;
                }
                else if (s.HasWeekly && s.WeeklyPct <= 0)
                {
                    s.QuotaSubtext = string.Format("⚠ 周限额已耗尽（{0}）· 5h {1}", wkResetPart, s.FiveHourText);
                    s.QuotaSubtextFg = Palette.RedInk;
                }
                else if (s.HasWeekly && s.WeeklyPct <= 10)
                {
                    s.QuotaSubtext = string.Format("⚠ 周限额仅剩 {0}（{1}）", s.WeeklyText, wkResetPart);
                    s.QuotaSubtextFg = Palette.RedInk;
                }
                else if (s.HasFiveHour && s.FiveHourPct <= 10)
                {
                    s.QuotaSubtext = string.Format("⚠ 5h 限额仅剩 {0}（{1}）", s.FiveHourText, fhResetPart);
                    s.QuotaSubtextFg = Palette.RedInk;
                }
                else if (s.HasFiveHour && s.HasWeekly && s.FiveHourPct == 100 && s.WeeklyPct == 100 &&
                         string.IsNullOrEmpty(s.FiveHourResetShort) && string.IsNullOrEmpty(s.WeeklyResetShort))
                {
                    s.QuotaSubtext = "全模型组满额可用";
                    s.QuotaSubtextFg = Palette.SlateInk;
                }
                else
                {
                    s.QuotaSubtext = string.Format("5h {0} · 周 {1}", fhResetPart, wkResetPart);
                    s.QuotaSubtextFg = Palette.SlateInk;
                }

                if (s.IsStaleWarning)
                {
                    s.QuotaSubtext += " · 缓存";
                }

                s.HeroResetSummary = string.Format("（5h {0} · 周 {1}）", fhResetPart, wkResetPart);
                s.TrayTag = string.Format("5h {0} · 周 {1}", s.FiveHourText, s.WeeklyText);
            }
            else
            {
                s.QuotaDualPillsVisibility = Visibility.Collapsed;
                s.QuotaStateBadgeVisibility = Visibility.Visible;
                if (string.Equals(s.UsageError, "forbidden", StringComparison.OrdinalIgnoreCase))
                {
                    s.QuotaStateText = "无订阅配额";
                    s.QuotaStateBg = Palette.SlateSoft;
                    s.QuotaStateBorder = Palette.SlateBorder;
                    s.QuotaStateFg = Palette.SlateInk;
                    s.QuotaSubtext = SubscriptionQuotasStore.FriendlyQuotaError(s.UsageError);
                    s.QuotaSubtextFg = Palette.SlateInk;
                    s.TrayTag = "无配额";
                }
                else if (!string.IsNullOrWhiteSpace(s.UsageError))
                {
                    s.QuotaStateText = "限额待刷新";
                    s.QuotaStateBg = Palette.AmberSoft;
                    s.QuotaStateBorder = Palette.AmberBorder;
                    s.QuotaStateFg = Palette.AmberInk;
                    s.QuotaSubtext = SubscriptionQuotasStore.FriendlyQuotaError(s.UsageError);
                    s.QuotaSubtextFg = Palette.AmberInk;
                    s.TrayTag = "待刷新";
                }
                else
                {
                    s.QuotaStateText = "暂无配额分组";
                    s.QuotaStateBg = Palette.SlateSoft;
                    s.QuotaStateBorder = Palette.SlateBorder;
                    s.QuotaStateFg = Palette.SlateInk;
                    s.QuotaSubtext = "点击查看或重新刷新订阅限额";
                    s.QuotaSubtextFg = Palette.SlateInk;
                    s.TrayTag = "订阅";
                }
            }

            // Build rich multi-line tooltip
            var tip = new StringBuilder();
            tip.Append(s.HeroModeLabel);
            tip.Append("（点击查看全部模型组限额详情）");
            if (s.GroupCards.Count > 0)
            {
                foreach (var gc in s.GroupCards)
                {
                    tip.AppendLine();
                    tip.AppendFormat("• {0}：5h {1}（{2}） | 周 {3}（{4}）",
                        gc.GroupName, gc.FiveHourPctText, gc.FiveHourResetText, gc.WeeklyPctText, gc.WeeklyResetText);
                }
            }
            else if (s.HasWindows)
            {
                tip.AppendLine();
                tip.AppendFormat("• 5h 限额：{0}（{1}）", s.FiveHourText, s.FiveHourResetFull);
                tip.AppendLine();
                tip.AppendFormat("• 周限额：{0}（{1}）", s.WeeklyText, s.WeeklyResetFull);
            }
            else if (!string.IsNullOrWhiteSpace(s.UsageError))
            {
                tip.AppendLine();
                tip.Append(SubscriptionQuotasStore.FriendlyQuotaError(s.UsageError));
            }
            if (!string.IsNullOrWhiteSpace(s.LastError))
            {
                tip.AppendLine();
                tip.Append("⚠ " + s.LastError);
            }
            string stamp = FormatSyncStamp(s.UpdatedAt);
            if (!string.IsNullOrWhiteSpace(stamp))
            {
                tip.AppendLine();
                tip.Append("上次同步：" + stamp);
            }
            s.QuotaTooltip = tip.ToString();

            return s;
        }

        private static QuotaBucketInfo FindLowestBucket(List<QuotaBucketInfo> buckets, string targetWindow)
        {
            if (buckets == null) return null;
            QuotaBucketInfo best = null;
            foreach (var b in buckets)
            {
                if (b == null) continue;
                string w = NormalizeWindow(b.Window);
                if (string.IsNullOrEmpty(w))
                {
                    string id = (b.Id ?? "").ToLowerInvariant();
                    if (id.Contains("weekly")) w = "weekly";
                    else if (id.Contains("5h") || id.Contains("five")) w = "5h";
                }
                if (w != targetWindow) continue;
                if (best == null || b.RemainingPercent < best.RemainingPercent)
                {
                    best = b;
                }
            }
            return best;
        }
    }

    #endregion

    #region Local Subscription Quota Cache Store (private/subscription-quotas.json)

    internal sealed class SubscriptionQuotasStore
    {
        private readonly string _storePath;
        private readonly bool _selfTest;
        private readonly Dictionary<string, SubscriptionQuotaSnapshot> _snapshots =
            new Dictionary<string, SubscriptionQuotaSnapshot>(StringComparer.Ordinal);
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };

        public SubscriptionQuotasStore(string deploymentRoot, bool selfTest)
        {
            _selfTest = selfTest;
            _storePath = Path.Combine(deploymentRoot, @"private\subscription-quotas.json");
            if (!selfTest) Load();
        }

        public static string CacheKey(AccountInfo acc)
        {
            if (acc == null) return "";
            if (!string.IsNullOrWhiteSpace(acc.Id)) return acc.Id;
            if (!string.IsNullOrWhiteSpace(acc.Email)) return "live:" + acc.Email.Trim().ToLowerInvariant();
            return "live:current";
        }

        public SubscriptionQuotaSnapshot Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            SubscriptionQuotaSnapshot snap;
            return _snapshots.TryGetValue(key, out snap) ? snap : null;
        }

        public void Set(string key, SubscriptionQuotaSnapshot snap)
        {
            if (string.IsNullOrEmpty(key) || snap == null) return;
            _snapshots[key] = snap;
            if (!_selfTest) Save();
        }

        public void MergeAndSaveBatch(IDictionary<string, SubscriptionQuotaSnapshot> updates)
        {
            if (updates == null || updates.Count == 0) return;
            foreach (var kv in updates)
            {
                if (string.IsNullOrEmpty(kv.Key) || kv.Value == null) continue;
                SubscriptionQuotaSnapshot prev;
                _snapshots.TryGetValue(kv.Key, out prev);
                _snapshots[kv.Key] = MergeSnapshot(prev, kv.Value);
            }
            if (!_selfTest) Save();
        }

        public void Load()
        {
            _snapshots.Clear();
            if (!File.Exists(_storePath)) return;
            try
            {
                var root = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(_storePath, Encoding.UTF8));
                if (root == null) return;
                var map = Dict(root, "profiles");
                if (map == null) return;
                foreach (var kv in map)
                {
                    var d = kv.Value as Dictionary<string, object>;
                    if (d != null) _snapshots[kv.Key] = ParseCachedSnapshot(d);
                }
            }
            catch { }
        }

        public void Save()
        {
            if (_selfTest) return;
            try
            {
                string dir = Path.GetDirectoryName(_storePath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                var profilesMap = new Dictionary<string, object>(StringComparer.Ordinal);
                foreach (var kv in _snapshots) profilesMap[kv.Key] = SerializeSnapshot(kv.Value);
                var doc = new Dictionary<string, object>
                {
                    { "version", 1 },
                    { "profiles", profilesMap }
                };
                string payload = Json.Serialize(doc);
                string tmp = _storePath + ".tmp";
                File.WriteAllText(tmp, payload, new UTF8Encoding(false));
                if (File.Exists(_storePath)) File.Replace(tmp, _storePath, null);
                else File.Move(tmp, _storePath);
            }
            catch { }
        }

        public static bool NeedsRefresh(SubscriptionQuotaSnapshot snap, TimeSpan maxAge, DateTimeOffset nowUtc)
        {
            if (snap == null || string.IsNullOrWhiteSpace(snap.UpdatedAt)) return true;
            DateTimeOffset updated;
            if (!DateTimeOffset.TryParse(snap.UpdatedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out updated))
                return true;
            TimeSpan age = nowUtc - updated.ToUniversalTime();
            if (age >= maxAge) return true;
            // If a tracked window already passed its reset time, refresh early (with 45s cooldown guard)
            if (age >= TimeSpan.FromSeconds(45) && string.IsNullOrEmpty(snap.UsageError))
            {
                if (IsResetPassed(snap.FiveHour, nowUtc) || IsResetPassed(snap.Weekly, nowUtc))
                    return true;
            }
            return false;
        }

        private static bool IsResetPassed(QuotaWindowInfo win, DateTimeOffset nowUtc)
        {
            if (win == null || string.IsNullOrWhiteSpace(win.ResetsAt)) return false;
            DateTimeOffset reset;
            if (!DateTimeOffset.TryParse(win.ResetsAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out reset))
                return false;
            return reset.ToUniversalTime() <= nowUtc;
        }

        public static string FriendlyQuotaError(string code)
        {
            string c = (code ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(c)) return "配额暂时不可用";
            if (c == "forbidden") return "该账号暂无 Antigravity 订阅配额权限";
            if (c == "auth" || c == "missing_auth" || c == "refresh_failed") return "登录凭据已过期或失效，请重新登录授权";
            if (c == "timeout") return "配额接口请求超时，请稍后重试";
            if (c == "network") return "网络连接或系统代理异常，请检查网络设置";
            if (c == "unsupported") return "当前账号类型不支持订阅配额查询";
            return "配额暂时不可用 (" + code + ")";
        }

        private static bool IsTransientErrorCode(string code)
        {
            string c = (code ?? "").Trim().ToLowerInvariant();
            if (c == "timeout" || c == "network" || c == "unavailable" || c == "invalid_response")
                return true;
            if (c.StartsWith("http_5", StringComparison.Ordinal) || c == "http_429")
                return true;
            return false;
        }

        private static SubscriptionQuotaSnapshot CloneSnapshot(SubscriptionQuotaSnapshot src)
        {
            if (src == null) return null;
            var copy = new SubscriptionQuotaSnapshot
            {
                UpdatedAt = src.UpdatedAt ?? "",
                Plan = src.Plan ?? "",
                Description = src.Description ?? "",
                UsageError = src.UsageError ?? "",
                LastError = src.LastError ?? "",
                FiveHour = src.FiveHour != null
                    ? new QuotaWindowInfo { RemainingPercent = src.FiveHour.RemainingPercent, ResetsAt = src.FiveHour.ResetsAt ?? "", Group = src.FiveHour.Group ?? "" }
                    : null,
                Weekly = src.Weekly != null
                    ? new QuotaWindowInfo { RemainingPercent = src.Weekly.RemainingPercent, ResetsAt = src.Weekly.ResetsAt ?? "", Group = src.Weekly.Group ?? "" }
                    : null,
                Groups = new List<QuotaGroupInfo>()
            };
            if (src.Groups != null)
            {
                foreach (var g in src.Groups)
                {
                    if (g == null) continue;
                    var cg = new QuotaGroupInfo
                    {
                        Name = g.Name ?? "",
                        Description = g.Description ?? "",
                        Buckets = new List<QuotaBucketInfo>()
                    };
                    if (g.Buckets != null)
                    {
                        foreach (var b in g.Buckets)
                        {
                            if (b == null) continue;
                            cg.Buckets.Add(new QuotaBucketInfo
                            {
                                Id = b.Id ?? "",
                                Name = b.Name ?? "",
                                Window = b.Window ?? "",
                                RemainingPercent = b.RemainingPercent,
                                ResetTime = b.ResetTime ?? ""
                            });
                        }
                    }
                    copy.Groups.Add(cg);
                }
            }
            return copy;
        }

        public static SubscriptionQuotaSnapshot MergeSnapshot(SubscriptionQuotaSnapshot previous, SubscriptionQuotaSnapshot fresh)
        {
            if (fresh == null) return CloneSnapshot(previous);
            bool prevHasData = previous != null && string.IsNullOrEmpty(previous.UsageError) &&
                (previous.FiveHour != null || previous.Weekly != null || (previous.Groups != null && previous.Groups.Count > 0));

            if (!string.IsNullOrWhiteSpace(fresh.UsageError))
            {
                if (IsTransientErrorCode(fresh.UsageError) && prevHasData)
                {
                    var kept = CloneSnapshot(previous);
                    kept.LastError = "上次刷新未成功（" + FriendlyQuotaError(fresh.UsageError) + "），当前展示缓存限额";
                    return kept;
                }
                var failed = CloneSnapshot(fresh);
                failed.FiveHour = null;
                failed.Weekly = null;
                failed.Groups = new List<QuotaGroupInfo>();
                failed.LastError = "";
                return failed;
            }

            var merged = CloneSnapshot(fresh);
            if ((merged.FiveHour == null || merged.Weekly == null) && merged.Groups.Count > 0)
            {
                QuotaWindowInfo fh, wk;
                DeriveWindowsFromGroups(merged.Groups, out fh, out wk);
                if (merged.FiveHour == null) merged.FiveHour = fh;
                if (merged.Weekly == null) merged.Weekly = wk;
            }
            if (string.IsNullOrWhiteSpace(merged.Plan) && previous != null && !string.IsNullOrWhiteSpace(previous.Plan))
                merged.Plan = previous.Plan;
            merged.LastError = "";
            return merged;
        }

        public static void DeriveWindowsFromGroups(List<QuotaGroupInfo> groups, out QuotaWindowInfo fiveHour, out QuotaWindowInfo weekly)
        {
            fiveHour = null;
            weekly = null;
            if (groups == null) return;
            foreach (var g in groups)
            {
                if (g == null || g.Buckets == null) continue;
                foreach (var b in g.Buckets)
                {
                    if (b == null) continue;
                    string w = SubscriptionQuotaSummary.NormalizeWindow(b.Window);
                    if (string.IsNullOrEmpty(w))
                    {
                        string id = (b.Id ?? "").ToLowerInvariant();
                        if (id.Contains("weekly")) w = "weekly";
                        else if (id.Contains("5h") || id.Contains("five")) w = "5h";
                    }
                    if (w != "5h" && w != "weekly") continue;
                    var cand = new QuotaWindowInfo
                    {
                        RemainingPercent = b.RemainingPercent,
                        ResetsAt = b.ResetTime ?? "",
                        Group = g.Name ?? ""
                    };
                    if (w == "5h") fiveHour = PickLowerWindow(fiveHour, cand);
                    else weekly = PickLowerWindow(weekly, cand);
                }
            }
        }

        private static QuotaWindowInfo PickLowerWindow(QuotaWindowInfo current, QuotaWindowInfo candidate)
        {
            if (current == null) return candidate;
            if (candidate.RemainingPercent < current.RemainingPercent) return candidate;
            if (candidate.RemainingPercent == current.RemainingPercent && !string.IsNullOrWhiteSpace(candidate.ResetsAt))
            {
                if (string.IsNullOrWhiteSpace(current.ResetsAt)) return candidate;
                DateTimeOffset curDt, candDt;
                if (DateTimeOffset.TryParse(current.ResetsAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out curDt) &&
                    DateTimeOffset.TryParse(candidate.ResetsAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out candDt) &&
                    candDt < curDt)
                {
                    return candidate;
                }
            }
            return current;
        }

        public static SubscriptionQuotaSnapshot ParseSingleCliUsage(Dictionary<string, object> data)
        {
            if (data == null) return new SubscriptionQuotaSnapshot { UpdatedAt = DateTimeOffset.UtcNow.ToString("O") };
            return ParseSnapshotFromDict(data);
        }

        public static Dictionary<string, SubscriptionQuotaSnapshot> ParseBatchCliUsage(Dictionary<string, object> data)
        {
            var result = new Dictionary<string, SubscriptionQuotaSnapshot>(StringComparer.Ordinal);
            if (data == null) return result;
            var arr = data.ContainsKey("accounts") ? data["accounts"] as IEnumerable : null;
            if (arr == null) return result;
            foreach (var item in arr)
            {
                var d = item as Dictionary<string, object>;
                if (d == null) continue;
                string id = Str(d, "id", "");
                string email = Str(d, "email", "");
                string key = !string.IsNullOrWhiteSpace(id)
                    ? id
                    : (!string.IsNullOrWhiteSpace(email) ? ("live:" + email.Trim().ToLowerInvariant()) : "");
                if (string.IsNullOrEmpty(key)) continue;
                result[key] = ParseSnapshotFromDict(d);
            }
            return result;
        }

        public static string ClassifyCliErrorMessage(string raw)
        {
            string s = (raw ?? "").ToLowerInvariant();
            if (s.Contains("forbidden") || s.Contains("403")) return "forbidden";
            if (s.Contains("timeout") || s.Contains("timed out")) return "timeout";
            if (s.Contains("network")) return "network";
            if (s.Contains("refresh_failed") || s.Contains("refresh")) return "refresh_failed";
            if (s.Contains("missing_auth") || s.Contains("auth") || s.Contains("401")) return "auth";
            if (s.Contains("unsupported") || s.Contains("404")) return "unsupported";
            return "unavailable";
        }

        private static SubscriptionQuotaSnapshot ParseCachedSnapshot(Dictionary<string, object> d)
        {
            var snap = ParseSnapshotFromDict(d);
            snap.LastError = Str(d, "last_error", "");
            return snap;
        }

        private static SubscriptionQuotaSnapshot ParseSnapshotFromDict(Dictionary<string, object> d)
        {
            var snap = new SubscriptionQuotaSnapshot
            {
                UpdatedAt = Str(d, "updated_at", DateTimeOffset.UtcNow.ToString("O")),
                Plan = Str(d, "plan", ""),
                Description = Str(d, "description", ""),
                UsageError = Str(d, "usage_error", "")
            };
            var fhDict = Dict(d, "five_hour");
            if (fhDict != null) snap.FiveHour = ParseWindow(fhDict);
            var wkDict = Dict(d, "weekly");
            if (wkDict != null) snap.Weekly = ParseWindow(wkDict);

            var groupsArr = d.ContainsKey("groups") ? d["groups"] as IEnumerable : null;
            if (groupsArr != null)
            {
                foreach (var gItem in groupsArr)
                {
                    var gd = gItem as Dictionary<string, object>;
                    if (gd == null) continue;
                    var group = new QuotaGroupInfo
                    {
                        Name = Str(gd, "name", ""),
                        Description = Str(gd, "description", "")
                    };
                    var bucketsArr = gd.ContainsKey("buckets") ? gd["buckets"] as IEnumerable : null;
                    if (bucketsArr != null)
                    {
                        foreach (var bItem in bucketsArr)
                        {
                            var bd = bItem as Dictionary<string, object>;
                            if (bd == null) continue;
                            group.Buckets.Add(new QuotaBucketInfo
                            {
                                Id = Str(bd, "id", ""),
                                Name = Str(bd, "name", ""),
                                Window = Str(bd, "window", ""),
                                RemainingPercent = Int(bd, "remaining_percent", 0),
                                ResetTime = Str(bd, "reset_time", "")
                            });
                        }
                    }
                    snap.Groups.Add(group);
                }
            }

            if (string.IsNullOrEmpty(snap.UsageError) && (snap.FiveHour == null || snap.Weekly == null) && snap.Groups.Count > 0)
            {
                QuotaWindowInfo derivedFh, derivedWk;
                DeriveWindowsFromGroups(snap.Groups, out derivedFh, out derivedWk);
                if (snap.FiveHour == null) snap.FiveHour = derivedFh;
                if (snap.Weekly == null) snap.Weekly = derivedWk;
            }
            return snap;
        }

        private static QuotaWindowInfo ParseWindow(Dictionary<string, object> d)
        {
            return new QuotaWindowInfo
            {
                RemainingPercent = Int(d, "remaining_percent", 0),
                ResetsAt = Str(d, "resets_at", ""),
                Group = Str(d, "group", "")
            };
        }

        private static Dictionary<string, object> SerializeWindow(QuotaWindowInfo w)
        {
            if (w == null) return null;
            return new Dictionary<string, object>
            {
                { "remaining_percent", w.RemainingPercent },
                { "resets_at", w.ResetsAt ?? "" },
                { "group", w.Group ?? "" }
            };
        }

        private static Dictionary<string, object> SerializeSnapshot(SubscriptionQuotaSnapshot s)
        {
            var groups = new List<object>();
            if (s.Groups != null)
            {
                foreach (var g in s.Groups)
                {
                    var buckets = new List<object>();
                    if (g.Buckets != null)
                    {
                        foreach (var b in g.Buckets)
                        {
                            buckets.Add(new Dictionary<string, object>
                            {
                                { "id", b.Id ?? "" },
                                { "name", b.Name ?? "" },
                                { "window", b.Window ?? "" },
                                { "remaining_percent", b.RemainingPercent },
                                { "reset_time", b.ResetTime ?? "" }
                            });
                        }
                    }
                    groups.Add(new Dictionary<string, object>
                    {
                        { "name", g.Name ?? "" },
                        { "description", g.Description ?? "" },
                        { "buckets", buckets }
                    });
                }
            }
            var map = new Dictionary<string, object>
            {
                { "updated_at", s.UpdatedAt ?? "" },
                { "plan", s.Plan ?? "" },
                { "description", s.Description ?? "" },
                { "usage_error", s.UsageError ?? "" },
                { "last_error", s.LastError ?? "" },
                { "groups", groups }
            };
            if (s.FiveHour != null) map["five_hour"] = SerializeWindow(s.FiveHour);
            if (s.Weekly != null) map["weekly"] = SerializeWindow(s.Weekly);
            return map;
        }

        private static Dictionary<string, object> Dict(Dictionary<string, object> d, string k)
        {
            object v; return d.TryGetValue(k, out v) ? v as Dictionary<string, object> : null;
        }

        private static string Str(Dictionary<string, object> d, string k, string fallback)
        {
            object v;
            if (d.TryGetValue(k, out v) && v != null)
            {
                string s = Convert.ToString(v, CultureInfo.InvariantCulture);
                if (s != null) return s;
            }
            return fallback;
        }

        private static int Int(Dictionary<string, object> d, string k, int fallback)
        {
            object v;
            if (d.TryGetValue(k, out v) && v != null)
            {
                try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); } catch { }
            }
            return fallback;
        }
    }

    #endregion

    #region Dedicated Subscription Quota Detail Dialog Controller

    internal static class SubscriptionQuotaUi
    {
        public static Window BuildQuotaWindow(
            AccountInfo account,
            Window owner,
            Func<string, Window> loadWindow,
            AuthService auth,
            SubscriptionQuotasStore store,
            bool selfTest,
            Action onDataChanged)
        {
            var dlg = loadWindow("SubscriptionQuota");
            dlg.Owner = owner;

            var profileTitle = (TextBlock)dlg.FindName("QuotaProfileTitle");
            var planBadge = (Border)dlg.FindName("QuotaPlanBadge");
            var planDot = (Ellipse)dlg.FindName("QuotaPlanDot");
            var planText = (TextBlock)dlg.FindName("QuotaPlanText");
            var profileMeta = (TextBlock)dlg.FindName("QuotaProfileMeta");
            var refreshBtn = (Button)dlg.FindName("RefreshQuotaButton");

            var alertBanner = (Border)dlg.FindName("QuotaAlertBanner");
            var alertText = (TextBlock)dlg.FindName("QuotaAlertText");

            var kpi5hBadge = (Border)dlg.FindName("Kpi5hBadge");
            var kpi5hStatus = (TextBlock)dlg.FindName("Kpi5hStatusText");
            var kpi5hVal = (TextBlock)dlg.FindName("Kpi5hValue");
            var kpi5hTrack = (Border)dlg.FindName("Kpi5hTrack");
            var kpi5hFill = (Border)dlg.FindName("Kpi5hFill");
            var kpi5hReset = (TextBlock)dlg.FindName("Kpi5hResetMeta");
            var kpi5hGroup = (TextBlock)dlg.FindName("Kpi5hGroupMeta");

            var kpiWkBadge = (Border)dlg.FindName("KpiWeeklyBadge");
            var kpiWkStatus = (TextBlock)dlg.FindName("KpiWeeklyStatusText");
            var kpiWkVal = (TextBlock)dlg.FindName("KpiWeeklyValue");
            var kpiWkTrack = (Border)dlg.FindName("KpiWeeklyTrack");
            var kpiWkFill = (Border)dlg.FindName("KpiWeeklyFill");
            var kpiWkReset = (TextBlock)dlg.FindName("KpiWeeklyResetMeta");
            var kpiWkGroup = (TextBlock)dlg.FindName("KpiWeeklyGroupMeta");

            var groupsCount = (TextBlock)dlg.FindName("QuotaGroupsCount");
            var groupsList = (ItemsControl)dlg.FindName("QuotaGroupsList");
            var emptyState = (UIElement)dlg.FindName("QuotaEmptyState");
            var emptyTitle = (TextBlock)dlg.FindName("QuotaEmptyTitle");
            var emptyDetail = (TextBlock)dlg.FindName("QuotaEmptyDetail");
            var statusText = (TextBlock)dlg.FindName("QuotaStatusText");

            string cacheKey = SubscriptionQuotasStore.CacheKey(account);
            string displayName = !string.IsNullOrWhiteSpace(account.Alias) ? account.Alias : account.Email;
            profileTitle.Text = displayName;
            bool refreshing = false;
            bool closed = false;

            Func<int, string> riskLabel = r => r == 2 ? "即将耗尽" : (r == 1 ? "偏低" : "充足");

            Action render = () =>
            {
                var snap = store.Get(cacheKey);
                var sum = SubscriptionQuotaSummary.Compute(snap, account);

                string syncStamp = !string.IsNullOrWhiteSpace(sum.UpdatedAt)
                    ? ("上次同步 " + SubscriptionQuotaSummary.FormatSyncStamp(sum.UpdatedAt))
                    : "尚未同步限额";
                string emailPart = !string.IsNullOrWhiteSpace(account.Email) ? (account.Email + " · ") : "";
                profileMeta.Text = emailPart + syncStamp;

                // Plan badge
                planText.Text = sum.PlanBadgeLabel;
                if (sum.IsStaleWarning)
                {
                    planBadge.Background = Palette.AmberSoft;
                    planDot.Fill = Palette.AmberBar;
                    planText.Foreground = Palette.AmberInk;
                }
                else if (sum.HasWindows)
                {
                    planBadge.Background = Palette.VioletSoft;
                    planDot.Fill = Palette.VioletAccent;
                    planText.Foreground = Palette.VioletInk;
                }
                else
                {
                    planBadge.Background = Palette.SlateSoft;
                    planDot.Fill = Palette.SlateAccent;
                    planText.Foreground = Palette.SlateInk;
                }

                // Alert banner
                if (!string.IsNullOrWhiteSpace(sum.UsageError))
                {
                    alertBanner.Visibility = Visibility.Visible;
                    alertBanner.Background = Palette.AmberSoft;
                    alertBanner.BorderBrush = Palette.AmberBorder;
                    alertText.Foreground = Palette.AmberInk;
                    if (string.Equals(sum.UsageError, "forbidden", StringComparison.OrdinalIgnoreCase))
                        alertText.Text = "⚠ 此账号暂无 Antigravity 订阅配额权限（403），可切换至其他 Pro / Ultra 订阅账号或 Cloud 按量计费配置。";
                    else
                        alertText.Text = "⚠ " + SubscriptionQuotasStore.FriendlyQuotaError(sum.UsageError) + "。";
                }
                else if (!string.IsNullOrWhiteSpace(sum.LastError))
                {
                    alertBanner.Visibility = Visibility.Visible;
                    alertBanner.Background = Palette.AmberSoft;
                    alertBanner.BorderBrush = Palette.AmberBorder;
                    alertText.Foreground = Palette.AmberInk;
                    alertText.Text = "⚠ " + sum.LastError;
                }
                else if (sum.HasWindows && ((sum.HasFiveHour && sum.FiveHourPct <= 10) || (sum.HasWeekly && sum.WeeklyPct <= 10)))
                {
                    alertBanner.Visibility = Visibility.Visible;
                    alertBanner.Background = Palette.RedSoft;
                    alertBanner.BorderBrush = Palette.RedBorder;
                    alertText.Foreground = Palette.RedInk;
                    if (sum.HasFiveHour && sum.FiveHourPct <= 0)
                        alertText.Text = "⚠ 5 小时限额已耗尽（" + sum.FiveHourResetFull + "），建议先切换至其他剩余额度充足的账号。";
                    else if (sum.HasWeekly && sum.WeeklyPct <= 0)
                        alertText.Text = "⚠ 7 日周限额已耗尽（" + sum.WeeklyResetFull + "），建议切换至其他账号继续使用。";
                    else
                        alertText.Text = "⚠ 当前账号剩余订阅限额偏低（5h " + sum.FiveHourText + " / 周 " + sum.WeeklyText + "），建议留意重置时间或准备切换备用账号。";
                }
                else if (sum.HasWindows && ((sum.HasFiveHour && sum.FiveHourPct <= 30) || (sum.HasWeekly && sum.WeeklyPct <= 30)))
                {
                    alertBanner.Visibility = Visibility.Visible;
                    alertBanner.Background = Palette.AmberSoft;
                    alertBanner.BorderBrush = Palette.AmberBorder;
                    alertText.Foreground = Palette.AmberInk;
                    alertText.Text = "提示：当前存在偏低窗口（5h " + sum.FiveHourText + " / 周 " + sum.WeeklyText + "），请留意重置时间。";
                }
                else
                {
                    alertBanner.Visibility = Visibility.Collapsed;
                }

                // KPI 1: 5h
                double track5hW = kpi5hTrack.ActualWidth > 20 ? kpi5hTrack.ActualWidth : 240.0;
                if (sum.HasFiveHour)
                {
                    kpi5hVal.Text = sum.FiveHourText;
                    kpi5hVal.Foreground = sum.FiveHourFg;
                    kpi5hBadge.Background = sum.FiveHourBg;
                    kpi5hStatus.Foreground = sum.FiveHourFg;
                    kpi5hStatus.Text = sum.FiveHourPct <= 0 ? "已耗尽" : riskLabel(sum.FiveHourRisk);
                    kpi5hFill.Background = sum.FiveHourBarBrush;
                    kpi5hFill.Width = sum.FiveHourPct <= 0 ? 0.0 : Math.Round(track5hW * (sum.FiveHourPct / 100.0), 1);
                    kpi5hReset.Text = "重置：" + sum.FiveHourResetFull;
                    kpi5hGroup.Text = !string.IsNullOrWhiteSpace(sum.FiveHourGroup) ? ("当前瓶颈分组：" + sum.FiveHourGroup) : "按最紧缺模型组统计";
                }
                else
                {
                    kpi5hVal.Text = "—";
                    kpi5hVal.Foreground = Palette.SlateInk;
                    kpi5hBadge.Background = Palette.SlateSoft;
                    kpi5hStatus.Foreground = Palette.SlateInk;
                    kpi5hStatus.Text = sum.HasSnapshot ? "不可用" : "读取中";
                    kpi5hFill.Width = 0;
                    kpi5hReset.Text = sum.HasSnapshot ? "暂无 5 小时窗口数据" : "正在查询 5 小时窗口…";
                    kpi5hGroup.Text = "";
                }

                // KPI 2: Weekly
                double trackWkW = kpiWkTrack.ActualWidth > 20 ? kpiWkTrack.ActualWidth : 240.0;
                if (sum.HasWeekly)
                {
                    kpiWkVal.Text = sum.WeeklyText;
                    kpiWkVal.Foreground = sum.WeeklyFg;
                    kpiWkBadge.Background = sum.WeeklyBg;
                    kpiWkStatus.Foreground = sum.WeeklyFg;
                    kpiWkStatus.Text = sum.WeeklyPct <= 0 ? "已耗尽" : riskLabel(sum.WeeklyRisk);
                    kpiWkFill.Background = sum.WeeklyBarBrush;
                    kpiWkFill.Width = sum.WeeklyPct <= 0 ? 0.0 : Math.Round(trackWkW * (sum.WeeklyPct / 100.0), 1);
                    kpiWkReset.Text = "重置：" + sum.WeeklyResetFull;
                    kpiWkGroup.Text = !string.IsNullOrWhiteSpace(sum.WeeklyGroup) ? ("当前瓶颈分组：" + sum.WeeklyGroup) : "按最紧缺模型组统计";
                }
                else
                {
                    kpiWkVal.Text = "—";
                    kpiWkVal.Foreground = Palette.SlateInk;
                    kpiWkBadge.Background = Palette.SlateSoft;
                    kpiWkStatus.Foreground = Palette.SlateInk;
                    kpiWkStatus.Text = sum.HasSnapshot ? "不可用" : "读取中";
                    kpiWkFill.Width = 0;
                    kpiWkReset.Text = sum.HasSnapshot ? "暂无 7 日周限额数据" : "正在查询 7 日周限额…";
                    kpiWkGroup.Text = "";
                }

                // Group breakdown list
                groupsCount.Text = sum.GroupCards.Count + " 组";
                if (sum.GroupCards.Count > 0)
                {
                    groupsList.ItemsSource = sum.GroupCards;
                    groupsList.Visibility = Visibility.Visible;
                    emptyState.Visibility = Visibility.Collapsed;
                }
                else
                {
                    groupsList.ItemsSource = null;
                    groupsList.Visibility = Visibility.Collapsed;
                    emptyState.Visibility = Visibility.Visible;
                    if (!sum.HasSnapshot)
                    {
                        emptyTitle.Text = "正在获取模型组限额…";
                        emptyDetail.Text = "请稍候，或点击右上角“刷新限额”手动拉取。";
                    }
                    else if (!string.IsNullOrWhiteSpace(sum.UsageError))
                    {
                        emptyTitle.Text = "未获取到模型组限额";
                        emptyDetail.Text = SubscriptionQuotasStore.FriendlyQuotaError(sum.UsageError) + "。";
                    }
                    else
                    {
                        emptyTitle.Text = "当前接口未返回按组划分的 5h / 周限额";
                        emptyDetail.Text = "点击右上角“刷新限额”重试，或确认该账号已开通订阅权益。";
                    }
                }
            };

            Func<bool, Task> runRefresh = async silent =>
            {
                if (refreshing || closed) return;
                refreshing = true;
                refreshBtn.IsEnabled = false;
                if (!silent) dlg.Cursor = Cursors.Wait;
                statusText.Text = silent ? "正在后台刷新最新 5h 与周限额…" : "正在向 Google Antigravity 查询最新 5h 与周限额…";
                try
                {
                    SubscriptionQuotaSnapshot fresh;
                    if (selfTest)
                    {
                        fresh = store.Get(cacheKey);
                    }
                    else
                    {
                        fresh = await Task.Run(() => auth.FetchSingleSubscriptionQuota(account));
                    }
                    var prev = store.Get(cacheKey);
                    var merged = SubscriptionQuotasStore.MergeSnapshot(prev, fresh);
                    if (merged != null) store.Set(cacheKey, merged);
                    if (onDataChanged != null) onDataChanged();
                    if (closed) return;
                    render();
                    if (merged != null && string.IsNullOrWhiteSpace(merged.UsageError) && string.IsNullOrWhiteSpace(merged.LastError))
                        statusText.Text = "✓ 已同步最新 5h 与周限额。";
                    else if (merged != null && !string.IsNullOrWhiteSpace(merged.LastError))
                        statusText.Text = "⚠ " + merged.LastError;
                    else if (merged != null && !string.IsNullOrWhiteSpace(merged.UsageError))
                        statusText.Text = "⚠ " + SubscriptionQuotasStore.FriendlyQuotaError(merged.UsageError);
                    else
                        statusText.Text = "限额刷新完成。";
                }
                catch (Exception ex)
                {
                    if (closed) return;
                    string msg = ex is AggregateException ? ((AggregateException)ex).Flatten().InnerExceptions[0].Message : ex.Message;
                    render();
                    statusText.Text = "刷新失败：" + SubscriptionQuotasStore.FriendlyQuotaError(SubscriptionQuotasStore.ClassifyCliErrorMessage(msg));
                }
                finally
                {
                    refreshing = false;
                    if (!closed)
                    {
                        refreshBtn.IsEnabled = true;
                        dlg.Cursor = null;
                    }
                }
            };

            refreshBtn.Click += async delegate { await runRefresh(false); };
            dlg.SizeChanged += delegate { render(); };
            dlg.Loaded += delegate
            {
                render();
                if (!selfTest && SubscriptionQuotasStore.NeedsRefresh(store.Get(cacheKey), TimeSpan.FromMinutes(3), DateTimeOffset.UtcNow))
                {
                    var _ = runRefresh(true);
                }
            };
            dlg.Closed += delegate
            {
                closed = true;
                groupsList.ItemsSource = null;
                if (onDataChanged != null) onDataChanged();
                Native.TrimMemory(false);
            };

            render();
            return dlg;
        }
    }

    #endregion
}
