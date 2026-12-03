using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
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
    #region Cloud Credit Models & View Models

    internal sealed class CreditLedgerRecord
    {
        public string Id = "";
        public string Date = "";
        public string Kind = "balance"; // "balance" (remaining balance calibration) or "spend" (single spend entry)
        public double Amount;
        public string Note = "";
    }

    internal sealed class BillingBudgetItem
    {
        public string Name = "";
        public double Amount;
        public string Currency = "";
        public List<double> Thresholds = new List<double>();
    }

    internal sealed class DailySpendPoint
    {
        public string Date = "";
        public double GrossCost;
        public double CreditUsed;
        public double NetCost;
    }

    internal sealed class ServiceSpendItem
    {
        public string Service = "";
        public double GrossCost;
        public double CreditUsed;
        public double NetCost;
    }

    internal sealed class CloudBillingSnapshot
    {
        public string UpdatedAt = "";
        public bool BillingEnabled;
        public string BillingAccountId = "";
        public string BillingAccountName = "";
        public bool BillingOpen;
        public string Currency = "";
        public string BillingStatus = "";
        public string BillingMessage = "";
        public string BudgetsStatus = "";
        public List<BillingBudgetItem> Budgets = new List<BillingBudgetItem>();
        public string BqStatus = "";
        public string BqMessage = "";
        public string BqTable = "";
        public string BqFirstDate = "";
        public string BqLastDate = "";
        public double BqGrossCost;
        public double BqCreditsUsed;
        public double BqNetCost;
        public List<DailySpendPoint> Daily = new List<DailySpendPoint>();
        public List<ServiceSpendItem> Services = new List<ServiceSpendItem>();
        public string CreditsUrl = "";
        public string ReportsUrl = "";
        public string BudgetsUrl = "";
        public string ExportUrl = "";
        public string LastError = "";
    }

    internal sealed class CloudCreditConfig
    {
        public string Currency = "USD";
        public double TotalGrant = 300.0;
        public double BaselineUsed = 0.0;
        public int WarningPercent = 80;
        public string ExpiresAt = "";
        public string BigQuerySpec = "";
        public bool AutoSync = true;
        public bool Configured;
        public List<CreditLedgerRecord> Records = new List<CreditLedgerRecord>();
        public CloudBillingSnapshot LastSync;
    }

    public sealed class DailyBarViewModel
    {
        public string DateLabel { get; set; }
        public string ValueLabel { get; set; }
        public double BarHeight { get; set; }
        public Brush BarBrush { get; set; }
        public string Tooltip { get; set; }
    }

    public sealed class ServiceBarViewModel
    {
        public string Service { get; set; }
        public string AmountLabel { get; set; }
        public double BarWidth { get; set; }
    }

    public sealed class HistoryRowViewModel
    {
        public string RecordId { get; set; }
        public string Date { get; set; }
        public string SourceLabel { get; set; }
        public Brush SourceBg { get; set; }
        public Brush SourceFg { get; set; }
        public string Note { get; set; }
        public string SpendLabel { get; set; }
        public string DetailLabel { get; set; }
        public Brush DetailFg { get; set; }
        public Visibility DeleteVisibility { get; set; }
    }

    internal sealed class CloudCreditSummary
    {
        public bool IsConfigured;
        public bool HasBigQueryData;
        public string Currency = "USD";
        public double TotalGrant = 300.0;
        public double UsedTotal;
        public double Remaining;
        public double NetOverage;
        public double UsedPercent;
        public double RemainingPercent;
        public int WarningPercent = 80;
        public int RiskLevel; // 0=healthy, 1=warning, 2=critical/overage
        public string SourceLabel = "待配置 / 同步";
        public double Recent7dSpend;
        public double DailyAvg7d;
        public int? EstimatedRunwayDays;
        public int? DaysUntilExpiry;
        public double? SafeDailyBudget;
        public double PeakDailySpend;
        public List<DailyBarViewModel> ChartBars = new List<DailyBarViewModel>();
        public List<ServiceBarViewModel> ServiceBars = new List<ServiceBarViewModel>();
        public List<HistoryRowViewModel> HistoryRows = new List<HistoryRowViewModel>();

        public string RowBadgeText = "";
        public Brush RowBadgeBg = Brushes.Transparent;
        public Brush RowBadgeBorder = Brushes.Transparent;
        public Brush RowBadgeFg = Brushes.Transparent;
        public Visibility RowBadgeVisibility = Visibility.Collapsed;

        public static string CurrencySymbol(string currency)
        {
            switch ((currency ?? "USD").Trim().ToUpperInvariant())
            {
                case "USD": return "$";
                case "CNY": return "¥";
                case "JPY": return "¥";
                case "HKD": return "HK$";
                case "EUR": return "€";
                case "GBP": return "£";
                default: return (currency ?? "USD").Trim().ToUpperInvariant() + " ";
            }
        }

        public static string FormatMoney(double value, string currency)
        {
            return CurrencySymbol(currency) + value.ToString("#,##0.00", CultureInfo.InvariantCulture);
        }

        public static string FormatCompactMoney(double value, string currency)
        {
            string sym = CurrencySymbol(currency);
            if (value >= 10000.0) return sym + (value / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + "k";
            if (value >= 100.0) return sym + value.ToString("#,##0", CultureInfo.InvariantCulture);
            if (value >= 10.0) return sym + value.ToString("0.0", CultureInfo.InvariantCulture);
            return sym + value.ToString("0.00", CultureInfo.InvariantCulture);
        }

        public static CloudCreditSummary Compute(CloudCreditConfig cfg, AccountInfo acc, DateTime? nowOverride = null)
        {
            DateTime today = (nowOverride ?? DateTime.Now).Date;
            if (cfg == null) cfg = new CloudCreditConfig();

            var s = new CloudCreditSummary
            {
                Currency = string.IsNullOrWhiteSpace(cfg.Currency) ? "USD" : cfg.Currency.Trim().ToUpperInvariant(),
                TotalGrant = cfg.TotalGrant > 0 ? cfg.TotalGrant : 300.0,
                WarningPercent = cfg.WarningPercent > 0 && cfg.WarningPercent <= 100 ? cfg.WarningPercent : 80,
                IsConfigured = cfg.Configured || (cfg.Records != null && cfg.Records.Count > 0) || (cfg.LastSync != null && cfg.LastSync.BqStatus == "ok")
            };

            if (cfg.LastSync != null && !string.IsNullOrWhiteSpace(cfg.LastSync.Currency) && !cfg.Configured)
            {
                s.Currency = cfg.LastSync.Currency.Trim().ToUpperInvariant();
            }

            s.HasBigQueryData = cfg.LastSync != null && string.Equals(cfg.LastSync.BqStatus, "ok", StringComparison.OrdinalIgnoreCase);

            // Build daily spend map for chart & 7-day average, plus history rows
            var dailySpendMap = new Dictionary<string, DailySpendPoint>(StringComparer.Ordinal);
            var history = new List<Tuple<string, int, HistoryRowViewModel>>();
            int seq = 0;

            if (s.HasBigQueryData)
            {
                double baseUsed = Math.Max(0.0, cfg.BaselineUsed + cfg.LastSync.BqCreditsUsed);
                double pendingGap = 0.0;
                double extraSpendAfterBq = 0.0;
                string bqLastDate = cfg.LastSync.BqLastDate ?? "";

                foreach (var d in cfg.LastSync.Daily)
                {
                    if (string.IsNullOrWhiteSpace(d.Date)) continue;
                    dailySpendMap[d.Date] = new DailySpendPoint
                    {
                        Date = d.Date,
                        GrossCost = d.GrossCost,
                        CreditUsed = d.CreditUsed,
                        NetCost = d.NetCost
                    };
                    string detail = d.NetCost > 0.005
                        ? ("超额自费 " + FormatMoney(d.NetCost, s.Currency))
                        : ("赠金抵扣 " + FormatMoney(d.CreditUsed, s.Currency));
                    history.Add(Tuple.Create(d.Date, seq++, new HistoryRowViewModel
                    {
                        RecordId = "",
                        Date = d.Date,
                        SourceLabel = "BigQuery",
                        SourceBg = Palette.BlueSoft,
                        SourceFg = Palette.BlueInk,
                        Note = "Google Cloud 官方每日账单汇总",
                        SpendLabel = FormatMoney(d.GrossCost, s.Currency),
                        DetailLabel = detail,
                        DetailFg = d.NetCost > 0.005 ? Palette.RedInk : Palette.EmeraldInk,
                        DeleteVisibility = Visibility.Collapsed
                    }));
                }

                // Locate the newest balance calibration on or after bqLastDate to bridge BigQuery's 12-24h export lag
                // without ever double-counting (auto-expires to 0 once BigQuery catches up or advances past that date).
                CreditLedgerRecord latestActiveBalance = null;
                int latestActiveBalanceIdx = -1;
                if (cfg.Records != null)
                {
                    for (int i = 0; i < cfg.Records.Count; i++)
                    {
                        var rec = cfg.Records[i];
                        if (!string.Equals(rec.Kind, "balance", StringComparison.OrdinalIgnoreCase)) continue;
                        if (string.IsNullOrEmpty(bqLastDate) || string.CompareOrdinal(rec.Date, bqLastDate) >= 0)
                        {
                            if (latestActiveBalance == null ||
                                string.CompareOrdinal(rec.Date, latestActiveBalance.Date) > 0 ||
                                (string.Equals(rec.Date, latestActiveBalance.Date, StringComparison.Ordinal) && i > latestActiveBalanceIdx))
                            {
                                latestActiveBalance = rec;
                                latestActiveBalanceIdx = i;
                            }
                        }
                    }

                    if (latestActiveBalance != null)
                    {
                        double targetUsed = Math.Max(0.0, s.TotalGrant - latestActiveBalance.Amount);
                        pendingGap = Math.Max(0.0, targetUsed - baseUsed);
                        if (pendingGap > 0.005 && !string.IsNullOrWhiteSpace(latestActiveBalance.Date))
                        {
                            DailySpendPoint existing;
                            if (!dailySpendMap.TryGetValue(latestActiveBalance.Date, out existing))
                            {
                                existing = new DailySpendPoint { Date = latestActiveBalance.Date };
                                dailySpendMap[latestActiveBalance.Date] = existing;
                            }
                            existing.GrossCost += pendingGap;
                            existing.CreditUsed += pendingGap;
                        }
                    }

                    for (int i = 0; i < cfg.Records.Count; i++)
                    {
                        var rec = cfg.Records[i];
                        if (string.Equals(rec.Kind, "spend", StringComparison.OrdinalIgnoreCase))
                        {
                            bool afterBq = !string.IsNullOrEmpty(bqLastDate) && string.CompareOrdinal(rec.Date, bqLastDate) > 0;
                            bool afterBal = latestActiveBalance == null ||
                                string.CompareOrdinal(rec.Date, latestActiveBalance.Date) > 0 ||
                                (string.Equals(rec.Date, latestActiveBalance.Date, StringComparison.Ordinal) && i > latestActiveBalanceIdx);
                            if (afterBq && afterBal)
                            {
                                extraSpendAfterBq += rec.Amount;
                                DailySpendPoint existing;
                                if (!dailySpendMap.TryGetValue(rec.Date, out existing))
                                {
                                    existing = new DailySpendPoint { Date = rec.Date };
                                    dailySpendMap[rec.Date] = existing;
                                }
                                existing.GrossCost += rec.Amount;
                                existing.CreditUsed += rec.Amount;
                            }
                            history.Add(Tuple.Create(rec.Date, seq++, new HistoryRowViewModel
                            {
                                RecordId = rec.Id,
                                Date = rec.Date,
                                SourceLabel = "手动记账",
                                SourceBg = Palette.VioletSoft,
                                SourceFg = Palette.VioletInk,
                                Note = string.IsNullOrWhiteSpace(rec.Note) ? "本地补充消耗记录" : rec.Note,
                                SpendLabel = FormatMoney(rec.Amount, s.Currency),
                                DetailLabel = (afterBq && afterBal) ? "待导出补充" : "已由 BigQuery 覆盖",
                                DetailFg = Palette.SlateInk,
                                DeleteVisibility = Visibility.Visible
                            }));
                        }
                        else
                        {
                            string balSpendLabel;
                            if (latestActiveBalance != null && i == latestActiveBalanceIdx)
                                balSpendLabel = pendingGap > 0.005 ? ("待导出 +" + FormatMoney(pendingGap, s.Currency)) : "已与 BigQuery 对齐";
                            else if (!string.IsNullOrEmpty(bqLastDate) && string.CompareOrdinal(rec.Date, bqLastDate) < 0)
                                balSpendLabel = "已由 BigQuery 接管";
                            else
                                balSpendLabel = "已由更新校准覆盖";

                            history.Add(Tuple.Create(rec.Date, seq++, new HistoryRowViewModel
                            {
                                RecordId = rec.Id,
                                Date = rec.Date,
                                SourceLabel = "余额校准",
                                SourceBg = Palette.EmeraldSoft,
                                SourceFg = Palette.EmeraldInk,
                                Note = string.IsNullOrWhiteSpace(rec.Note) ? "控制台余额快照" : rec.Note,
                                SpendLabel = balSpendLabel,
                                DetailLabel = "余 " + FormatMoney(rec.Amount, s.Currency),
                                DetailFg = Palette.EmeraldInk,
                                DeleteVisibility = Visibility.Visible
                            }));
                        }
                    }
                }

                if (!string.IsNullOrWhiteSpace(cfg.LastSync.LastError))
                    s.SourceLabel = "BigQuery 已缓存 · 待重试";
                else if (pendingGap > 0.005)
                    s.SourceLabel = "BigQuery + 实时校准";
                else
                    s.SourceLabel = "BigQuery 已同步";

                s.UsedTotal = Math.Max(0.0, baseUsed + pendingGap + extraSpendAfterBq);
                s.NetOverage = Math.Max(0.0, cfg.LastSync.BqNetCost);

                // Services breakdown bars
                double maxSvc = cfg.LastSync.Services.Count > 0 ? cfg.LastSync.Services.Max(x => x.GrossCost) : 0.0;
                foreach (var svc in cfg.LastSync.Services.Take(4))
                {
                    double ratio = maxSvc > 0 ? Math.Max(0.04, svc.GrossCost / maxSvc) : 0.0;
                    s.ServiceBars.Add(new ServiceBarViewModel
                    {
                        Service = svc.Service,
                        AmountLabel = FormatMoney(svc.GrossCost, s.Currency),
                        BarWidth = Math.Round(215.0 * ratio, 1)
                    });
                }
            }
            else
            {
                bool hasRecords = cfg.Records != null && cfg.Records.Count > 0;
                bool waitingBq = cfg.LastSync != null && string.Equals(cfg.LastSync.BqStatus, "no_data", StringComparison.OrdinalIgnoreCase);
                bool syncFailed = cfg.LastSync != null &&
                    (string.Equals(cfg.LastSync.BillingStatus, "error", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(cfg.LastSync.BqStatus, "error", StringComparison.OrdinalIgnoreCase));
                if (syncFailed)
                    s.SourceLabel = hasRecords ? "本地账本 · 同步失败" : "云端同步失败";
                else if (waitingBq && hasRecords)
                    s.SourceLabel = cfg.AutoSync ? "已校准 · 自动同步中" : "已校准 · 待首次导出";
                else if (waitingBq)
                    s.SourceLabel = cfg.AutoSync ? "待导出 · 自动同步中" : "BigQuery 等待导出";
                else
                    s.SourceLabel = hasRecords ? "本地校准账本" : (cfg.Configured ? "已设额度 · 待记录" : "待配置 / 同步");
                double runningUsed = Math.Max(0.0, cfg.BaselineUsed);

                if (hasRecords)
                {
                    var ordered = cfg.Records
                        .Select((r, idx) => new { Rec = r, Idx = idx })
                        .OrderBy(x => x.Rec.Date, StringComparer.Ordinal)
                        .ThenBy(x => x.Idx)
                        .ToList();
                    if (string.Equals(ordered[0].Rec.Kind, "balance", StringComparison.OrdinalIgnoreCase))
                        runningUsed = 0.0;

                    bool seenCheckpoint = false;
                    foreach (var item in ordered)
                    {
                        var rec = item.Rec;
                        double delta;
                        if (string.Equals(rec.Kind, "balance", StringComparison.OrdinalIgnoreCase))
                        {
                            double newUsed = Math.Max(0.0, s.TotalGrant - rec.Amount);
                            bool isInitialBaseline = !seenCheckpoint;
                            seenCheckpoint = true;
                            delta = isInitialBaseline ? 0.0 : (newUsed - runningUsed);
                            runningUsed = newUsed;

                            if (!isInitialBaseline && delta > 0.001)
                            {
                                DailySpendPoint pt;
                                if (!dailySpendMap.TryGetValue(rec.Date, out pt))
                                {
                                    pt = new DailySpendPoint { Date = rec.Date };
                                    dailySpendMap[rec.Date] = pt;
                                }
                                pt.GrossCost += delta;
                                pt.CreditUsed += delta;
                            }

                            history.Add(Tuple.Create(rec.Date, seq++, new HistoryRowViewModel
                            {
                                RecordId = rec.Id,
                                Date = rec.Date,
                                SourceLabel = isInitialBaseline ? "初始校准" : "余额校准",
                                SourceBg = isInitialBaseline ? Palette.BlueSoft : Palette.EmeraldSoft,
                                SourceFg = isInitialBaseline ? Palette.BlueInk : Palette.EmeraldInk,
                                Note = string.IsNullOrWhiteSpace(rec.Note) ? "从 Google Cloud 控制台校准剩余余额" : rec.Note,
                                SpendLabel = isInitialBaseline
                                    ? ("基线 " + FormatMoney(newUsed, s.Currency))
                                    : (delta >= 0 ? ("+" + FormatMoney(delta, s.Currency)) : ("-" + FormatMoney(Math.Abs(delta), s.Currency))),
                                DetailLabel = "余 " + FormatMoney(rec.Amount, s.Currency),
                                DetailFg = Palette.EmeraldInk,
                                DeleteVisibility = Visibility.Visible
                            }));
                        }
                        else
                        {
                            seenCheckpoint = true;
                            delta = Math.Max(0.0, rec.Amount);
                            runningUsed += delta;
                            if (delta > 0.001)
                            {
                                DailySpendPoint pt;
                                if (!dailySpendMap.TryGetValue(rec.Date, out pt))
                                {
                                    pt = new DailySpendPoint { Date = rec.Date };
                                    dailySpendMap[rec.Date] = pt;
                                }
                                pt.GrossCost += delta;
                                pt.CreditUsed += delta;
                            }
                            double remAfter = Math.Max(0.0, s.TotalGrant - runningUsed);
                            history.Add(Tuple.Create(rec.Date, seq++, new HistoryRowViewModel
                            {
                                RecordId = rec.Id,
                                Date = rec.Date,
                                SourceLabel = "手动记账",
                                SourceBg = Palette.VioletSoft,
                                SourceFg = Palette.VioletInk,
                                Note = string.IsNullOrWhiteSpace(rec.Note) ? "手动记录消耗" : rec.Note,
                                SpendLabel = FormatMoney(delta, s.Currency),
                                DetailLabel = "余 " + FormatMoney(remAfter, s.Currency),
                                DetailFg = Palette.SlateInk,
                                DeleteVisibility = Visibility.Visible
                            }));
                        }
                    }
                }
                s.UsedTotal = runningUsed;
                s.NetOverage = Math.Max(0.0, runningUsed - s.TotalGrant);
            }

            s.Remaining = Math.Max(0.0, s.TotalGrant - s.UsedTotal);
            s.UsedPercent = s.TotalGrant > 0 ? Math.Min(100.0, (s.UsedTotal / s.TotalGrant) * 100.0) : 0.0;
            s.RemainingPercent = Math.Max(0.0, 100.0 - s.UsedPercent);

            if (s.NetOverage > 0.005 || s.Remaining <= 0.005 || s.UsedPercent >= 95.0) s.RiskLevel = 2;
            else if (s.UsedPercent >= s.WarningPercent) s.RiskLevel = 1;
            else s.RiskLevel = 0;

            // Expiry date calculations
            DateTime expDate;
            if (!string.IsNullOrWhiteSpace(cfg.ExpiresAt) &&
                DateTime.TryParseExact(cfg.ExpiresAt.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out expDate))
            {
                int daysLeft = (int)(expDate.Date - today).TotalDays;
                s.DaysUntilExpiry = daysLeft;
                if (daysLeft > 0) s.SafeDailyBudget = s.Remaining / daysLeft;
            }

            // Build 14-day chart series and 7-day burn metrics
            var last14 = new List<DailySpendPoint>();
            double sum7 = 0.0;
            double peak = 0.0;
            for (int offset = 13; offset >= 0; offset--)
            {
                DateTime day = today.AddDays(-offset);
                string key = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                DailySpendPoint pt;
                if (!dailySpendMap.TryGetValue(key, out pt))
                {
                    pt = new DailySpendPoint { Date = key };
                }
                last14.Add(pt);
                if (pt.GrossCost > peak) peak = pt.GrossCost;
                if (offset < 7) sum7 += pt.GrossCost;
            }
            s.Recent7dSpend = sum7;
            s.DailyAvg7d = sum7 / 7.0;
            if (s.DailyAvg7d > 0.005)
            {
                s.EstimatedRunwayDays = (int)Math.Floor(s.Remaining / s.DailyAvg7d);
            }
            s.PeakDailySpend = peak;

            if (peak > 0.0001)
            {
                string todayKey = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                foreach (var pt in last14)
                {
                    double height = pt.GrossCost > 0.0001 ? Math.Max(6.0, (pt.GrossCost / peak) * 102.0) : 3.0;
                    Brush barBrush;
                    if (pt.NetCost > 0.005) barBrush = Palette.RedBar;
                    else if (pt.GrossCost <= 0.0001) barBrush = Palette.BarEmpty;
                    else if (pt.Date == todayKey) barBrush = Palette.BarToday;
                    else barBrush = Palette.BarNormal;

                    string shortDate = pt.Date.Length >= 10 ? pt.Date.Substring(5, 5) : pt.Date;
                    string tip = string.Format("{0}\n消耗：{1}\n赠金抵扣：{2}\n净自费：{3}",
                        pt.Date,
                        FormatMoney(pt.GrossCost, s.Currency),
                        FormatMoney(pt.CreditUsed, s.Currency),
                        FormatMoney(pt.NetCost, s.Currency));

                    s.ChartBars.Add(new DailyBarViewModel
                    {
                        DateLabel = shortDate,
                        ValueLabel = pt.GrossCost > 0.005 ? FormatCompactMoney(pt.GrossCost, s.Currency) : "",
                        BarHeight = Math.Round(height, 1),
                        BarBrush = barBrush,
                        Tooltip = tip
                    });
                }
            }

            // Sort history newest-first
            s.HistoryRows = history
                .OrderByDescending(x => x.Item1, StringComparer.Ordinal)
                .ThenByDescending(x => x.Item2)
                .Select(x => x.Item3)
                .ToList();

            // Main window inline pill for Cloud rows (clickable entry)
            if (acc != null && acc.IsCloud)
            {
                s.RowBadgeVisibility = Visibility.Visible;
                if (!s.IsConfigured)
                {
                    s.RowBadgeText = "配置赠金";
                    s.RowBadgeBg = Palette.SlateSoft;
                    s.RowBadgeBorder = Palette.SlateBorder;
                    s.RowBadgeFg = Palette.SlateInk;
                }
                else if (s.NetOverage > 0.005)
                {
                    s.RowBadgeText = "⚠ 超额 " + FormatMoney(s.NetOverage, s.Currency);
                    s.RowBadgeBg = Palette.RedSoft;
                    s.RowBadgeBorder = Palette.RedBorder;
                    s.RowBadgeFg = Palette.RedInk;
                }
                else if (s.RiskLevel == 2)
                {
                    s.RowBadgeText = string.Format("⚠ 余 {0} ({1:0}%)", FormatMoney(s.Remaining, s.Currency), s.RemainingPercent);
                    s.RowBadgeBg = Palette.RedSoft;
                    s.RowBadgeBorder = Palette.RedBorder;
                    s.RowBadgeFg = Palette.RedInk;
                }
                else if (s.RiskLevel == 1)
                {
                    s.RowBadgeText = string.Format("⚠ 余 {0} ({1:0}%)", FormatMoney(s.Remaining, s.Currency), s.RemainingPercent);
                    s.RowBadgeBg = Palette.AmberSoft;
                    s.RowBadgeBorder = Palette.AmberBorder;
                    s.RowBadgeFg = Palette.AmberInk;
                }
                else
                {
                    s.RowBadgeText = string.Format("余 {0} ({1:0}%)", FormatMoney(s.Remaining, s.Currency), s.RemainingPercent);
                    s.RowBadgeBg = Palette.EmeraldSoft;
                    s.RowBadgeBorder = Palette.EmeraldBorder;
                    s.RowBadgeFg = Palette.EmeraldInk;
                }
            }

            return s;
        }
    }

    #endregion

    #region Local Cloud Credits Store (private/cloud-credits.json)

    internal sealed class CloudCreditsStore
    {
        private readonly string _storePath;
        private readonly bool _selfTest;
        private readonly Dictionary<string, CloudCreditConfig> _profiles = new Dictionary<string, CloudCreditConfig>(StringComparer.Ordinal);
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };

        public CloudCreditsStore(string deploymentRoot, bool selfTest)
        {
            _selfTest = selfTest;
            _storePath = Path.Combine(deploymentRoot, @"private\cloud-credits.json");
            if (!selfTest) Load();
        }

        public CloudCreditConfig Get(string accountId)
        {
            if (string.IsNullOrEmpty(accountId)) return new CloudCreditConfig();
            CloudCreditConfig cfg;
            if (_profiles.TryGetValue(accountId, out cfg)) return cfg;
            return new CloudCreditConfig();
        }

        public void Set(string accountId, CloudCreditConfig cfg)
        {
            if (string.IsNullOrEmpty(accountId) || cfg == null) return;
            _profiles[accountId] = cfg;
            if (!_selfTest) Save();
        }

        public void Load()
        {
            _profiles.Clear();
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
                    if (d != null) _profiles[kv.Key] = ParseConfig(d);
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
                foreach (var kv in _profiles) profilesMap[kv.Key] = SerializeConfig(kv.Value);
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

        public static bool IsSyncStale(CloudBillingSnapshot snap, TimeSpan maxAge)
        {
            if (snap == null || string.IsNullOrWhiteSpace(snap.UpdatedAt)) return true;
            DateTimeOffset dto;
            if (!DateTimeOffset.TryParse(snap.UpdatedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out dto))
                return true;
            return (DateTimeOffset.UtcNow - dto.ToUniversalTime()) >= maxAge;
        }

        public static string FriendlySyncError(string raw)
        {
            string s = (raw ?? "").Trim();
            if (string.IsNullOrEmpty(s)) return "云端账单接口请求失败";
            if (s.IndexOf("quota network failure", StringComparison.OrdinalIgnoreCase) >= 0)
                return "网络连接或系统代理异常，请检查网络或代理设置";
            if (s.IndexOf("quota request timed out", StringComparison.OrdinalIgnoreCase) >= 0 ||
                s.IndexOf("deadline exceeded", StringComparison.OrdinalIgnoreCase) >= 0 ||
                s.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0)
                return "云端账单接口请求超时，请稍后重试";
            if (s.IndexOf("token refresh failed", StringComparison.OrdinalIgnoreCase) >= 0 ||
                s.IndexOf("unauthorized", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Google 授权令牌已过期或刷新失败，请重新授权";
            if (s.IndexOf("access denied", StringComparison.OrdinalIgnoreCase) >= 0 ||
                s.IndexOf("permission", StringComparison.OrdinalIgnoreCase) >= 0)
                return "当前账号缺少 Cloud Billing / BigQuery 查看权限";
            return s;
        }

        private static CloudBillingSnapshot CloneSync(CloudBillingSnapshot src)
        {
            if (src == null) return null;
            return new CloudBillingSnapshot
            {
                UpdatedAt = src.UpdatedAt ?? "",
                BillingEnabled = src.BillingEnabled,
                BillingAccountId = src.BillingAccountId ?? "",
                BillingAccountName = src.BillingAccountName ?? "",
                BillingOpen = src.BillingOpen,
                Currency = src.Currency ?? "",
                BillingStatus = src.BillingStatus ?? "",
                BillingMessage = src.BillingMessage ?? "",
                BudgetsStatus = src.BudgetsStatus ?? "",
                Budgets = src.Budgets != null ? new List<BillingBudgetItem>(src.Budgets) : new List<BillingBudgetItem>(),
                BqStatus = src.BqStatus ?? "",
                BqMessage = src.BqMessage ?? "",
                BqTable = src.BqTable ?? "",
                BqFirstDate = src.BqFirstDate ?? "",
                BqLastDate = src.BqLastDate ?? "",
                BqGrossCost = src.BqGrossCost,
                BqCreditsUsed = src.BqCreditsUsed,
                BqNetCost = src.BqNetCost,
                Daily = src.Daily != null ? new List<DailySpendPoint>(src.Daily) : new List<DailySpendPoint>(),
                Services = src.Services != null ? new List<ServiceSpendItem>(src.Services) : new List<ServiceSpendItem>(),
                CreditsUrl = src.CreditsUrl ?? "",
                ReportsUrl = src.ReportsUrl ?? "",
                BudgetsUrl = src.BudgetsUrl ?? "",
                ExportUrl = src.ExportUrl ?? "",
                LastError = src.LastError ?? ""
            };
        }

        public static CloudBillingSnapshot MergeSync(CloudBillingSnapshot previous, CloudBillingSnapshot fresh)
        {
            if (fresh == null) return CloneSync(previous);

            bool freshBillingOk = string.Equals(fresh.BillingStatus, "ok", StringComparison.OrdinalIgnoreCase);
            bool freshBqOk = string.Equals(fresh.BqStatus, "ok", StringComparison.OrdinalIgnoreCase);
            bool freshBillingErr = string.Equals(fresh.BillingStatus, "error", StringComparison.OrdinalIgnoreCase);
            bool freshBqErr = string.Equals(fresh.BqStatus, "error", StringComparison.OrdinalIgnoreCase);

            bool prevBillingOk = previous != null && string.Equals(previous.BillingStatus, "ok", StringComparison.OrdinalIgnoreCase);
            bool prevBqOk = previous != null && string.Equals(previous.BqStatus, "ok", StringComparison.OrdinalIgnoreCase);

            // Preserve the last good snapshot if a transient network/proxy/timeout error occurs
            if ((freshBillingErr || freshBqErr) && !freshBillingOk && !freshBqOk && (prevBillingOk || prevBqOk))
            {
                var kept = CloneSync(previous);
                string rawErr = !string.IsNullOrWhiteSpace(fresh.BillingMessage) ? fresh.BillingMessage : fresh.BqMessage;
                kept.LastError = "上次同步失败（" + FriendlySyncError(rawErr) + "），已保留历史数据";
                return kept;
            }

            var merged = CloneSync(fresh);
            if (freshBqOk && freshBillingErr && prevBillingOk)
            {
                merged.BillingEnabled = previous.BillingEnabled;
                merged.BillingAccountId = previous.BillingAccountId ?? "";
                merged.BillingAccountName = previous.BillingAccountName ?? "";
                merged.BillingOpen = previous.BillingOpen;
                if (string.IsNullOrWhiteSpace(merged.Currency)) merged.Currency = previous.Currency ?? "";
                merged.BillingStatus = previous.BillingStatus ?? "";
                merged.BillingMessage = previous.BillingMessage ?? "";
                if (merged.Budgets.Count == 0 && previous.Budgets != null && previous.Budgets.Count > 0)
                {
                    merged.BudgetsStatus = previous.BudgetsStatus ?? "";
                    merged.Budgets = new List<BillingBudgetItem>(previous.Budgets);
                }
                if (string.IsNullOrWhiteSpace(merged.CreditsUrl)) merged.CreditsUrl = previous.CreditsUrl ?? "";
                if (string.IsNullOrWhiteSpace(merged.ReportsUrl)) merged.ReportsUrl = previous.ReportsUrl ?? "";
                if (string.IsNullOrWhiteSpace(merged.BudgetsUrl)) merged.BudgetsUrl = previous.BudgetsUrl ?? "";
                if (string.IsNullOrWhiteSpace(merged.ExportUrl)) merged.ExportUrl = previous.ExportUrl ?? "";
                merged.LastError = "结算状态刷新失败（" + FriendlySyncError(fresh.BillingMessage) + "），BigQuery 已更新";
                return merged;
            }

            if (freshBillingOk && freshBqErr && prevBqOk)
            {
                merged.BqStatus = previous.BqStatus ?? "";
                merged.BqMessage = previous.BqMessage ?? "";
                merged.BqTable = previous.BqTable ?? "";
                merged.BqFirstDate = previous.BqFirstDate ?? "";
                merged.BqLastDate = previous.BqLastDate ?? "";
                merged.BqGrossCost = previous.BqGrossCost;
                merged.BqCreditsUsed = previous.BqCreditsUsed;
                merged.BqNetCost = previous.BqNetCost;
                merged.Daily = previous.Daily != null ? new List<DailySpendPoint>(previous.Daily) : new List<DailySpendPoint>();
                merged.Services = previous.Services != null ? new List<ServiceSpendItem>(previous.Services) : new List<ServiceSpendItem>();
                merged.LastError = "BigQuery 刷新失败（" + FriendlySyncError(fresh.BqMessage) + "），已保留历史账单";
                return merged;
            }

            if (freshBillingOk && !string.Equals(fresh.BudgetsStatus, "ok", StringComparison.OrdinalIgnoreCase) &&
                previous != null && string.Equals(previous.BudgetsStatus, "ok", StringComparison.OrdinalIgnoreCase) &&
                previous.Budgets != null && previous.Budgets.Count > 0)
            {
                merged.BudgetsStatus = previous.BudgetsStatus ?? "";
                merged.Budgets = new List<BillingBudgetItem>(previous.Budgets);
            }

            if (freshBillingErr || freshBqErr)
            {
                string rawErr = !string.IsNullOrWhiteSpace(fresh.BillingMessage) ? fresh.BillingMessage : fresh.BqMessage;
                merged.LastError = FriendlySyncError(rawErr);
            }
            else
            {
                merged.LastError = "";
            }
            return merged;
        }

        private static Dictionary<string, object> SerializeConfig(CloudCreditConfig cfg)
        {
            var recs = new List<object>();
            foreach (var r in cfg.Records)
            {
                recs.Add(new Dictionary<string, object>
                {
                    { "id", r.Id ?? "" },
                    { "date", r.Date ?? "" },
                    { "kind", r.Kind ?? "balance" },
                    { "amount", Math.Round(r.Amount, 4) },
                    { "note", r.Note ?? "" }
                });
            }
            var map = new Dictionary<string, object>
            {
                { "currency", cfg.Currency ?? "USD" },
                { "totalGrant", Math.Round(cfg.TotalGrant, 4) },
                { "baselineUsed", Math.Round(cfg.BaselineUsed, 4) },
                { "warningPercent", cfg.WarningPercent },
                { "expiresAt", cfg.ExpiresAt ?? "" },
                { "bigQuerySpec", cfg.BigQuerySpec ?? "" },
                { "autoSync", cfg.AutoSync },
                { "configured", cfg.Configured },
                { "records", recs }
            };
            if (cfg.LastSync != null) map["lastSync"] = SerializeSync(cfg.LastSync);
            return map;
        }

        private static Dictionary<string, object> SerializeSync(CloudBillingSnapshot s)
        {
            var budgets = new List<object>();
            foreach (var b in s.Budgets)
            {
                budgets.Add(new Dictionary<string, object>
                {
                    { "name", b.Name }, { "amount", b.Amount }, { "currency", b.Currency }, { "thresholds", b.Thresholds }
                });
            }
            var daily = new List<object>();
            foreach (var d in s.Daily)
            {
                daily.Add(new Dictionary<string, object>
                {
                    { "date", d.Date }, { "gross_cost", d.GrossCost }, { "credit_used", d.CreditUsed }, { "net_cost", d.NetCost }
                });
            }
            var svcs = new List<object>();
            foreach (var v in s.Services)
            {
                svcs.Add(new Dictionary<string, object>
                {
                    { "service", v.Service }, { "gross_cost", v.GrossCost }, { "credit_used", v.CreditUsed }, { "net_cost", v.NetCost }
                });
            }
            return new Dictionary<string, object>
            {
                { "updated_at", s.UpdatedAt },
                { "billing_enabled", s.BillingEnabled },
                { "billing_account_id", s.BillingAccountId },
                { "billing_account_name", s.BillingAccountName },
                { "billing_open", s.BillingOpen },
                { "currency", s.Currency },
                { "billing_status", s.BillingStatus },
                { "billing_message", s.BillingMessage },
                { "budgets_status", s.BudgetsStatus },
                { "budgets", budgets },
                { "bq_status", s.BqStatus },
                { "bq_message", s.BqMessage },
                { "bq_table", s.BqTable },
                { "bq_first_date", s.BqFirstDate },
                { "bq_last_date", s.BqLastDate },
                { "bq_gross_cost", s.BqGrossCost },
                { "bq_credits_used", s.BqCreditsUsed },
                { "bq_net_cost", s.BqNetCost },
                { "daily", daily },
                { "services", svcs },
                { "credits_url", s.CreditsUrl },
                { "reports_url", s.ReportsUrl },
                { "budgets_url", s.BudgetsUrl },
                { "export_url", s.ExportUrl },
                { "last_error", s.LastError ?? "" }
            };
        }

        private static CloudCreditConfig ParseConfig(Dictionary<string, object> d)
        {
            var cfg = new CloudCreditConfig
            {
                Currency = Str(d, "currency", "USD"),
                TotalGrant = Dbl(d, "totalGrant", 300.0),
                BaselineUsed = Dbl(d, "baselineUsed", 0.0),
                WarningPercent = Int(d, "warningPercent", 80),
                ExpiresAt = Str(d, "expiresAt", ""),
                BigQuerySpec = Str(d, "bigQuerySpec", ""),
                AutoSync = d.ContainsKey("autoSync") ? Bool(d, "autoSync") : true,
                Configured = Bool(d, "configured")
            };
            var recs = d.ContainsKey("records") ? d["records"] as IEnumerable : null;
            if (recs != null)
            {
                foreach (var item in recs)
                {
                    var rd = item as Dictionary<string, object>;
                    if (rd == null) continue;
                    cfg.Records.Add(new CreditLedgerRecord
                    {
                        Id = Str(rd, "id", Guid.NewGuid().ToString("N").Substring(0, 8)),
                        Date = Str(rd, "date", ""),
                        Kind = Str(rd, "kind", "balance"),
                        Amount = Dbl(rd, "amount", 0.0),
                        Note = Str(rd, "note", "")
                    });
                }
            }
            var sync = Dict(d, "lastSync");
            if (sync != null) cfg.LastSync = ParseCachedSync(sync);
            return cfg;
        }

        private static CloudBillingSnapshot ParseCachedSync(Dictionary<string, object> d)
        {
            var s = new CloudBillingSnapshot
            {
                UpdatedAt = Str(d, "updated_at", ""),
                BillingEnabled = Bool(d, "billing_enabled"),
                BillingAccountId = Str(d, "billing_account_id", ""),
                BillingAccountName = Str(d, "billing_account_name", ""),
                BillingOpen = Bool(d, "billing_open"),
                Currency = Str(d, "currency", ""),
                BillingStatus = Str(d, "billing_status", ""),
                BillingMessage = Str(d, "billing_message", ""),
                BudgetsStatus = Str(d, "budgets_status", ""),
                BqStatus = Str(d, "bq_status", ""),
                BqMessage = Str(d, "bq_message", ""),
                BqTable = Str(d, "bq_table", ""),
                BqFirstDate = Str(d, "bq_first_date", ""),
                BqLastDate = Str(d, "bq_last_date", ""),
                BqGrossCost = Dbl(d, "bq_gross_cost", 0.0),
                BqCreditsUsed = Dbl(d, "bq_credits_used", 0.0),
                BqNetCost = Dbl(d, "bq_net_cost", 0.0),
                CreditsUrl = Str(d, "credits_url", ""),
                ReportsUrl = Str(d, "reports_url", ""),
                BudgetsUrl = Str(d, "budgets_url", ""),
                ExportUrl = Str(d, "export_url", ""),
                LastError = Str(d, "last_error", "")
            };
            ParseBudgetsDailyServices(d, s);
            return s;
        }

        public static CloudBillingSnapshot ParseCliBillingReport(Dictionary<string, object> data)
        {
            if (data == null) return new CloudBillingSnapshot();
            var bq = Dict(data, "bigquery") ?? new Dictionary<string, object>();
            var urls = Dict(data, "console_urls") ?? new Dictionary<string, object>();
            var s = new CloudBillingSnapshot
            {
                UpdatedAt = Str(data, "updated_at", DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
                BillingEnabled = Bool(data, "billing_enabled"),
                BillingAccountId = Str(data, "billing_account_id", ""),
                BillingAccountName = Str(data, "billing_account_name", ""),
                BillingOpen = Bool(data, "billing_open"),
                Currency = Str(data, "currency", ""),
                BillingStatus = Str(data, "billing_status", ""),
                BillingMessage = Str(data, "billing_message", ""),
                BudgetsStatus = Str(data, "budgets_status", ""),
                BqStatus = Str(bq, "status", "not_configured"),
                BqMessage = Str(bq, "message", ""),
                BqTable = Str(bq, "table", ""),
                BqFirstDate = Str(bq, "first_date", ""),
                BqLastDate = Str(bq, "last_date", ""),
                BqGrossCost = Dbl(bq, "gross_cost", 0.0),
                BqCreditsUsed = Dbl(bq, "credits_used", 0.0),
                BqNetCost = Dbl(bq, "net_cost", 0.0),
                CreditsUrl = Str(urls, "credits", ""),
                ReportsUrl = Str(urls, "reports", ""),
                BudgetsUrl = Str(urls, "budgets", ""),
                ExportUrl = Str(urls, "export", "")
            };
            ParseBudgetsList(data, s);
            ParseDailyAndServices(bq, s);
            return s;
        }

        private static void ParseBudgetsDailyServices(Dictionary<string, object> d, CloudBillingSnapshot s)
        {
            ParseBudgetsList(d, s);
            ParseDailyAndServices(d, s);
        }

        private static void ParseBudgetsList(Dictionary<string, object> d, CloudBillingSnapshot s)
        {
            var budgets = d.ContainsKey("budgets") ? d["budgets"] as IEnumerable : null;
            if (budgets == null) return;
            foreach (var item in budgets)
            {
                var bd = item as Dictionary<string, object>;
                if (bd == null) continue;
                var b = new BillingBudgetItem
                {
                    Name = Str(bd, "name", ""),
                    Amount = Dbl(bd, "amount", 0.0),
                    Currency = Str(bd, "currency", "")
                };
                var th = bd.ContainsKey("thresholds") ? bd["thresholds"] as IEnumerable : null;
                if (th != null)
                {
                    foreach (var v in th) { try { b.Thresholds.Add(Convert.ToDouble(v, CultureInfo.InvariantCulture)); } catch { } }
                }
                s.Budgets.Add(b);
            }
        }

        private static void ParseDailyAndServices(Dictionary<string, object> d, CloudBillingSnapshot s)
        {
            var daily = d.ContainsKey("daily") ? d["daily"] as IEnumerable : null;
            if (daily != null)
            {
                foreach (var item in daily)
                {
                    var dd = item as Dictionary<string, object>;
                    if (dd == null) continue;
                    s.Daily.Add(new DailySpendPoint
                    {
                        Date = Str(dd, "date", ""),
                        GrossCost = Dbl(dd, "gross_cost", 0.0),
                        CreditUsed = Dbl(dd, "credit_used", 0.0),
                        NetCost = Dbl(dd, "net_cost", 0.0)
                    });
                }
            }
            var svcs = d.ContainsKey("services") ? d["services"] as IEnumerable : null;
            if (svcs != null)
            {
                foreach (var item in svcs)
                {
                    var sd = item as Dictionary<string, object>;
                    if (sd == null) continue;
                    s.Services.Add(new ServiceSpendItem
                    {
                        Service = Str(sd, "service", ""),
                        GrossCost = Dbl(sd, "gross_cost", 0.0),
                        CreditUsed = Dbl(sd, "credit_used", 0.0),
                        NetCost = Dbl(sd, "net_cost", 0.0)
                    });
                }
            }
        }

        private static Dictionary<string, object> Dict(Dictionary<string, object> d, string k)
        {
            object v; return d.TryGetValue(k, out v) ? v as Dictionary<string, object> : null;
        }

        private static string Str(Dictionary<string, object> d, string k, string fallback)
        {
            object v; if (d.TryGetValue(k, out v) && v != null) { string s = Convert.ToString(v, CultureInfo.InvariantCulture); if (s != null) return s; }
            return fallback;
        }

        private static bool Bool(Dictionary<string, object> d, string k)
        {
            object v; return d.TryGetValue(k, out v) && v is bool && (bool)v;
        }

        private static int Int(Dictionary<string, object> d, string k, int fallback)
        {
            object v; if (d.TryGetValue(k, out v) && v != null) { try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); } catch { } }
            return fallback;
        }

        private static double Dbl(Dictionary<string, object> d, string k, double fallback)
        {
            object v; if (d.TryGetValue(k, out v) && v != null) { try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { } }
            return fallback;
        }
    }

    #endregion

    #region Dedicated Cloud Credits Dashboard & Modals Controller

    internal static class CloudCreditsUi
    {
        public static Window BuildDashboardWindow(
            AccountInfo account,
            Window owner,
            Func<string, Window> loadWindow,
            AuthService auth,
            CloudCreditsStore store,
            bool selfTest,
            Action onDataChanged)
        {
            var dlg = loadWindow("CloudCredits");
            dlg.Owner = owner;

            var profileTitle = (TextBlock)dlg.FindName("ProfileTitle");
            var profileMeta = (TextBlock)dlg.FindName("ProfileMeta");
            var syncBadge = (Border)dlg.FindName("SyncSourceBadge");
            var syncDot = (Ellipse)dlg.FindName("SyncSourceDot");
            var syncText = (TextBlock)dlg.FindName("SyncSourceText");
            var overageBanner = (Border)dlg.FindName("OverageBanner");
            var overageBannerText = (TextBlock)dlg.FindName("OverageBannerText");

            var kpiRemainBadge = (Border)dlg.FindName("KpiRemainBadge");
            var kpiRemainPct = (TextBlock)dlg.FindName("KpiRemainPct");
            var kpiRemaining = (TextBlock)dlg.FindName("KpiRemaining");
            var kpiProgressTrack = (Border)dlg.FindName("KpiProgressTrack");
            var kpiProgressFill = (Border)dlg.FindName("KpiProgressFill");
            var kpiExpiryMeta = (TextBlock)dlg.FindName("KpiExpiryMeta");
            var kpiUsed = (TextBlock)dlg.FindName("KpiUsed");
            var kpiUsedMeta = (TextBlock)dlg.FindName("KpiUsedMeta");
            var kpiRecent7d = (TextBlock)dlg.FindName("KpiRecent7d");
            var kpiBurnMeta = (TextBlock)dlg.FindName("KpiBurnMeta");
            var kpiCloudStatus = (TextBlock)dlg.FindName("KpiCloudStatus");
            var kpiCloudMeta = (TextBlock)dlg.FindName("KpiCloudMeta");

            var chartRangeText = (TextBlock)dlg.FindName("ChartRangeText");
            var dailyChart = (ItemsControl)dlg.FindName("DailyChart");
            var chartEmpty = (UIElement)dlg.FindName("ChartEmptyState");
            var servicesList = (ItemsControl)dlg.FindName("ServicesList");
            var syncGuidePanel = (UIElement)dlg.FindName("SyncGuidePanel");
            var bqStatusTitle = (TextBlock)dlg.FindName("BigQueryStatusTitle");
            var bqStatusDetail = (TextBlock)dlg.FindName("BigQueryStatusDetail");

            var historyCount = (TextBlock)dlg.FindName("HistoryCount");
            var historyList = (ListBox)dlg.FindName("HistoryList");
            var historyEmpty = (UIElement)dlg.FindName("HistoryEmptyState");
            var statusText = (TextBlock)dlg.FindName("DashboardStatusText");

            var settingsBtn = (Button)dlg.FindName("CreditSettingsButton");
            var addRecordBtn = (Button)dlg.FindName("AddRecordButton");
            var syncBtn = (Button)dlg.FindName("SyncCloudButton");
            var openCreditsBtn = (Button)dlg.FindName("OpenCreditsUrlBtn");
            var openReportsBtn = (Button)dlg.FindName("OpenReportsUrlBtn");
            var openBudgetsBtn = (Button)dlg.FindName("OpenBudgetsUrlBtn");
            var openExportBtn = (Button)dlg.FindName("OpenExportUrlBtn");

            string displayName = !string.IsNullOrWhiteSpace(account.Alias) ? account.Alias : account.Email;
            profileTitle.Text = displayName;
            bool syncing = false;

            Func<string, string> resolveUrl = kind =>
            {
                var cfg = store.Get(account.Id);
                string url = null;
                if (cfg.LastSync != null)
                {
                    if (kind == "credits") url = cfg.LastSync.CreditsUrl;
                    else if (kind == "reports") url = cfg.LastSync.ReportsUrl;
                    else if (kind == "budgets") url = cfg.LastSync.BudgetsUrl;
                    else if (kind == "export") url = cfg.LastSync.ExportUrl;
                }
                if (!string.IsNullOrWhiteSpace(url)) return url;
                string pq = Uri.EscapeDataString(account.ProjectId ?? "");
                if (kind == "credits") return "https://console.cloud.google.com/billing/linkedaccount?project=" + pq;
                if (kind == "reports") return "https://console.cloud.google.com/billing/reports?project=" + pq;
                if (kind == "budgets") return "https://console.cloud.google.com/billing/budgets?project=" + pq;
                return "https://console.cloud.google.com/billing/export?project=" + pq;
            };

            Action<string> openSafeConsoleUrl = kind =>
            {
                string url = resolveUrl(kind);
                if (!url.StartsWith("https://console.cloud.google.com/", StringComparison.OrdinalIgnoreCase)) return;
                if (selfTest) return;
                try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(dlg, "无法打开浏览器：" + ex.Message, "打开失败", MessageBoxButton.OK, MessageBoxImage.Warning); }
            };

            Action render = () =>
            {
                var cfg = store.Get(account.Id);
                var sum = CloudCreditSummary.Compute(cfg, account);

                string syncStamp = (cfg.LastSync != null && !string.IsNullOrWhiteSpace(cfg.LastSync.UpdatedAt))
                    ? (" · 上次云端同步 " + FormatSyncStamp(cfg.LastSync.UpdatedAt))
                    : " · 尚未执行云端同步";
                profileMeta.Text = string.Format("项目 {0} · 地区 {1}{2}",
                    account.ProjectId,
                    string.IsNullOrWhiteSpace(account.Region) ? "global" : account.Region,
                    syncStamp);

                // Source badge
                syncText.Text = sum.SourceLabel;
                bool hasSyncWarn = cfg.LastSync != null &&
                    (!string.IsNullOrWhiteSpace(cfg.LastSync.LastError) ||
                     string.Equals(cfg.LastSync.BillingStatus, "error", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(cfg.LastSync.BqStatus, "error", StringComparison.OrdinalIgnoreCase));
                if (hasSyncWarn)
                {
                    syncBadge.Background = Palette.AmberSoft;
                    syncDot.Fill = Palette.AmberBar;
                    syncText.Foreground = Palette.AmberInk;
                }
                else if (sum.HasBigQueryData)
                {
                    syncBadge.Background = Palette.EmeraldSoft;
                    syncDot.Fill = Palette.EmeraldDot;
                    syncText.Foreground = Palette.EmeraldInk;
                }
                else
                {
                    syncBadge.Background = Palette.BlueSoft;
                    syncDot.Fill = Palette.BlueAccent;
                    syncText.Foreground = Palette.BlueInk;
                }

                // Overage / Warning Banner
                if (sum.IsConfigured && sum.RiskLevel == 2)
                {
                    overageBanner.Visibility = Visibility.Visible;
                    overageBanner.Background = Palette.RedSoft;
                    overageBanner.BorderBrush = Palette.RedBorder;
                    overageBannerText.Foreground = Palette.RedInk;
                    if (sum.NetOverage > 0.005)
                        overageBannerText.Text = string.Format("⚠ 检测到净自费金额 {0}！赠金可能已用尽或存在不可抵扣项，请立即前往 Google Cloud 控制台核对并停用超额任务。",
                            CloudCreditSummary.FormatMoney(sum.NetOverage, sum.Currency));
                    else
                        overageBannerText.Text = string.Format(CultureInfo.InvariantCulture, "⚠ 赠金已消耗 {0:0.0}%，剩余仅 {1}，即将超额！建议立即切换至订阅账号或核对预算上限。",
                            sum.UsedPercent, CloudCreditSummary.FormatMoney(sum.Remaining, sum.Currency));
                }
                else if (sum.IsConfigured && sum.RiskLevel == 1)
                {
                    overageBanner.Visibility = Visibility.Visible;
                    overageBanner.Background = Palette.AmberSoft;
                    overageBanner.BorderBrush = Palette.AmberBorder;
                    overageBannerText.Foreground = Palette.AmberInk;
                    overageBannerText.Text = string.Format(CultureInfo.InvariantCulture, "⚠ 赠金已使用 {0:0.0}%（达到 {1}% 预警阈值），当前剩余 {2}，请注意控制用量避免超额。",
                        sum.UsedPercent, sum.WarningPercent, CloudCreditSummary.FormatMoney(sum.Remaining, sum.Currency));
                }
                else
                {
                    overageBanner.Visibility = Visibility.Collapsed;
                }

                // KPI 1: Remaining
                kpiRemaining.Text = CloudCreditSummary.FormatMoney(sum.Remaining, sum.Currency);
                kpiRemainPct.Text = string.Format("{0:0}%", sum.RemainingPercent);
                Brush riskFg = sum.RiskLevel == 2 ? Palette.RedInk : (sum.RiskLevel == 1 ? Palette.AmberInk : Palette.EmeraldInk);
                Brush riskBg = sum.RiskLevel == 2 ? Palette.RedSoft : (sum.RiskLevel == 1 ? Palette.AmberSoft : Palette.EmeraldSoft);
                Brush riskBar = sum.RiskLevel == 2 ? Palette.RedBar : (sum.RiskLevel == 1 ? Palette.AmberBar : Palette.EmeraldDot);
                kpiRemaining.Foreground = riskFg;
                kpiRemainBadge.Background = riskBg;
                kpiRemainPct.Foreground = riskFg;
                kpiProgressFill.Background = riskBar;
                double trackWidth = kpiProgressTrack.ActualWidth > 20 ? kpiProgressTrack.ActualWidth : 185.0;
                kpiProgressFill.Width = Math.Round(trackWidth * (sum.RemainingPercent / 100.0), 1);

                string expInfo;
                if (sum.DaysUntilExpiry.HasValue)
                {
                    if (sum.DaysUntilExpiry.Value > 0 && sum.SafeDailyBudget.HasValue)
                        expInfo = string.Format(CultureInfo.InvariantCulture, "总额 {0} · 剩 {1} 天 · 日均 {2}",
                            CloudCreditSummary.FormatCompactMoney(sum.TotalGrant, sum.Currency),
                            sum.DaysUntilExpiry.Value,
                            CloudCreditSummary.FormatMoney(sum.SafeDailyBudget.Value, sum.Currency));
                    else
                        expInfo = string.Format(CultureInfo.InvariantCulture, "总额 {0} · 赠金已到期", CloudCreditSummary.FormatMoney(sum.TotalGrant, sum.Currency));
                }
                else
                {
                    expInfo = string.Format(CultureInfo.InvariantCulture, "总额 {0} · 预警线 {1}%", CloudCreditSummary.FormatMoney(sum.TotalGrant, sum.Currency), sum.WarningPercent);
                }
                kpiExpiryMeta.Text = expInfo;

                // KPI 2: Used
                kpiUsed.Text = CloudCreditSummary.FormatMoney(sum.UsedTotal, sum.Currency);
                kpiUsedMeta.Text = sum.NetOverage > 0.005
                    ? string.Format(CultureInfo.InvariantCulture, "占比 {0:0.0}% · 净自费 {1}", sum.UsedPercent, CloudCreditSummary.FormatMoney(sum.NetOverage, sum.Currency))
                    : string.Format(CultureInfo.InvariantCulture, "占比 {0:0.0}% · 无自费超额", sum.UsedPercent);
                kpiUsedMeta.Foreground = sum.NetOverage > 0.005 ? Palette.RedInk : Palette.SlateInk;

                // KPI 3: Recent 7-day burn
                kpiRecent7d.Text = CloudCreditSummary.FormatMoney(sum.Recent7dSpend, sum.Currency);
                if (sum.EstimatedRunwayDays.HasValue)
                    kpiBurnMeta.Text = string.Format("日均 {0} · 按当前速率预计可用 {1} 天",
                        CloudCreditSummary.FormatMoney(sum.DailyAvg7d, sum.Currency), sum.EstimatedRunwayDays.Value);
                else
                    kpiBurnMeta.Text = "暂无近 7 日消耗记录";

                // KPI 4: Cloud Billing & Budgets
                if (cfg.LastSync == null)
                {
                    kpiCloudStatus.Text = "未同步云端";
                    kpiCloudStatus.Foreground = Palette.SlateInk;
                    kpiCloudMeta.Text = "点击“同步云端账单”自动探测结算与 BigQuery";
                }
                else if (sum.HasBigQueryData)
                {
                    kpiCloudStatus.Text = !string.IsNullOrWhiteSpace(cfg.LastSync.BillingAccountName) ? cfg.LastSync.BillingAccountName : "BigQuery 已连接";
                    kpiCloudStatus.Foreground = !string.IsNullOrWhiteSpace(cfg.LastSync.LastError) ? Palette.AmberInk : Palette.EmeraldInk;
                    if (!string.IsNullOrWhiteSpace(cfg.LastSync.LastError))
                    {
                        kpiCloudMeta.Text = cfg.LastSync.LastError;
                    }
                    else
                    {
                        string lastDay = !string.IsNullOrWhiteSpace(cfg.LastSync.BqLastDate) && cfg.LastSync.BqLastDate.Length >= 10
                            ? cfg.LastSync.BqLastDate.Substring(5, 5)
                            : cfg.LastSync.BqLastDate;
                        string budInfo = cfg.LastSync.Budgets.Count > 0
                            ? string.Format("已设 {0} 条预算告警", cfg.LastSync.Budgets.Count)
                            : "建议前往控制台设置预算上限";
                        kpiCloudMeta.Text = !string.IsNullOrWhiteSpace(lastDay)
                            ? (budInfo + " · 账单至 " + lastDay)
                            : budInfo;
                    }
                }
                else if (cfg.LastSync.BillingStatus == "ok")
                {
                    kpiCloudStatus.Text = !string.IsNullOrWhiteSpace(cfg.LastSync.BillingAccountName) ? cfg.LastSync.BillingAccountName : "已关联结算账号";
                    kpiCloudStatus.Foreground = !string.IsNullOrWhiteSpace(cfg.LastSync.LastError) ? Palette.AmberInk : Palette.BlueInk;
                    if (!string.IsNullOrWhiteSpace(cfg.LastSync.LastError))
                    {
                        kpiCloudMeta.Text = cfg.LastSync.LastError;
                    }
                    else if (string.Equals(cfg.LastSync.BqStatus, "no_data", StringComparison.OrdinalIgnoreCase))
                    {
                        kpiCloudMeta.Text = cfg.LastSync.Budgets.Count > 0
                            ? string.Format("已设 {0} 条预算 · BigQuery 待首日写入", cfg.LastSync.Budgets.Count)
                            : "BigQuery 已配置 · 等待首次写入账单";
                    }
                    else
                    {
                        kpiCloudMeta.Text = cfg.LastSync.Budgets.Count > 0
                            ? string.Format("已设 {0} 条预算 · 未开启 BigQuery 导出", cfg.LastSync.Budgets.Count)
                            : "未开启 BigQuery 账单导出（可一键前往开启）";
                    }
                }
                else if (string.Equals(cfg.LastSync.BillingStatus, "error", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(cfg.LastSync.BqStatus, "error", StringComparison.OrdinalIgnoreCase))
                {
                    kpiCloudStatus.Text = "云端同步失败";
                    kpiCloudStatus.Foreground = Palette.AmberInk;
                    string rawErr = !string.IsNullOrWhiteSpace(cfg.LastSync.LastError)
                        ? cfg.LastSync.LastError
                        : CloudCreditsStore.FriendlySyncError(!string.IsNullOrWhiteSpace(cfg.LastSync.BillingMessage) ? cfg.LastSync.BillingMessage : cfg.LastSync.BqMessage);
                    kpiCloudMeta.Text = rawErr;
                }
                else
                {
                    kpiCloudStatus.Text = cfg.LastSync.BqStatus == "not_configured" ? "待开启账单导出" : "云端 API 待启用";
                    kpiCloudStatus.Foreground = Palette.AmberInk;
                    kpiCloudMeta.Text = !string.IsNullOrWhiteSpace(cfg.LastSync.BqMessage) ? cfg.LastSync.BqMessage : cfg.LastSync.BillingMessage;
                }

                // Chart
                if (sum.ChartBars.Count > 0)
                {
                    dailyChart.ItemsSource = sum.ChartBars;
                    dailyChart.Visibility = Visibility.Visible;
                    chartEmpty.Visibility = Visibility.Collapsed;
                    chartRangeText.Text = string.Format("单位：{0} · 峰值 {1}/天",
                        sum.Currency, CloudCreditSummary.FormatMoney(sum.PeakDailySpend, sum.Currency));
                }
                else
                {
                    dailyChart.ItemsSource = null;
                    dailyChart.Visibility = Visibility.Collapsed;
                    chartEmpty.Visibility = Visibility.Visible;
                    chartRangeText.Text = "单位：" + sum.Currency;
                }

                // Services vs Guide
                if (sum.ServiceBars.Count > 0)
                {
                    servicesList.ItemsSource = sum.ServiceBars;
                    servicesList.Visibility = Visibility.Visible;
                    syncGuidePanel.Visibility = Visibility.Collapsed;
                }
                else
                {
                    servicesList.ItemsSource = null;
                    servicesList.Visibility = Visibility.Collapsed;
                    syncGuidePanel.Visibility = Visibility.Visible;
                    if (cfg.LastSync != null &&
                        (string.Equals(cfg.LastSync.BillingStatus, "error", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(cfg.LastSync.BqStatus, "error", StringComparison.OrdinalIgnoreCase)))
                    {
                        bqStatusTitle.Text = "云端同步暂时失败（可点击右上角重试）";
                        string rawErr = !string.IsNullOrWhiteSpace(cfg.LastSync.BillingMessage) ? cfg.LastSync.BillingMessage : cfg.LastSync.BqMessage;
                        bqStatusDetail.Text = CloudCreditsStore.FriendlySyncError(rawErr) + "。网络或代理恢复后点击“同步云端账单”即可重新获取。";
                    }
                    else if (cfg.LastSync != null && !string.IsNullOrWhiteSpace(cfg.LastSync.BqMessage))
                    {
                        if (string.Equals(cfg.LastSync.BqStatus, "no_data", StringComparison.OrdinalIgnoreCase))
                            bqStatusTitle.Text = cfg.AutoSync ? "BigQuery 自动同步已就绪（等待首次导出）" : "BigQuery 导出已就绪（等待首次导出）";
                        else if (string.Equals(cfg.LastSync.BqStatus, "not_configured", StringComparison.OrdinalIgnoreCase))
                            bqStatusTitle.Text = "开启 BigQuery 自动同步（免费额度内）";
                        else
                            bqStatusTitle.Text = "云端同步提示";
                        bqStatusDetail.Text = cfg.LastSync.BqMessage + " 也可直接点“校准 / 记一笔”记录当前控制台余额。";
                    }
                    else
                    {
                        bqStatusTitle.Text = "两种方式跟踪赠金消耗";
                        bqStatusDetail.Text = "① 立刻可用：点“校准 / 记一笔”抄录控制台剩余赠金；② 全自动：点击下方“BigQuery 导出”开启标准用量导出后再点“同步云端账单”。";
                    }
                }

                // History table
                historyCount.Text = sum.HistoryRows.Count + " 条";
                if (sum.HistoryRows.Count > 0)
                {
                    historyList.ItemsSource = sum.HistoryRows;
                    historyEmpty.Visibility = Visibility.Collapsed;
                }
                else
                {
                    historyList.ItemsSource = null;
                    historyEmpty.Visibility = Visibility.Visible;
                }
            };

            dlg.SizeChanged += delegate
            {
                var cfg = store.Get(account.Id);
                var sum = CloudCreditSummary.Compute(cfg, account);
                if (kpiProgressTrack.ActualWidth > 20)
                    kpiProgressFill.Width = Math.Round(kpiProgressTrack.ActualWidth * (sum.RemainingPercent / 100.0), 1);
            };

            openCreditsBtn.Click += delegate { openSafeConsoleUrl("credits"); };
            openReportsBtn.Click += delegate { openSafeConsoleUrl("reports"); };
            openBudgetsBtn.Click += delegate { openSafeConsoleUrl("budgets"); };
            openExportBtn.Click += delegate { openSafeConsoleUrl("export"); };

            // Delete manual record routed handler (avoids XamlReader Click attribute restriction)
            historyList.AddHandler(Button.ClickEvent, new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                var btn = e.OriginalSource as Button;
                string recId = btn != null ? btn.Tag as string : null;
                if (string.IsNullOrEmpty(recId)) return;
                var cfg = store.Get(account.Id);
                if (cfg.Records.RemoveAll(r => string.Equals(r.Id, recId, StringComparison.Ordinal)) > 0)
                {
                    store.Set(account.Id, cfg);
                    render();
                    if (onDataChanged != null) onDataChanged();
                    statusText.Text = "✓ 已删除所选本地消耗记录。";
                }
            }));

            settingsBtn.Click += delegate
            {
                if (ShowSettingsDialog(account, dlg, loadWindow, store))
                {
                    render();
                    if (onDataChanged != null) onDataChanged();
                    statusText.Text = "✓ 已保存赠金额度与同步设置。";
                }
            };

            addRecordBtn.Click += delegate
            {
                if (ShowRecordDialog(account, dlg, loadWindow, store))
                {
                    render();
                    if (onDataChanged != null) onDataChanged();
                    statusText.Text = "✓ 已更新赠金余额与历史消耗记录。";
                }
            };

            bool closed = false;
            Func<bool, Task> runSync = async silent =>
            {
                if (syncing || closed) return;
                syncing = true;
                syncBtn.IsEnabled = false;
                settingsBtn.IsEnabled = false;
                addRecordBtn.IsEnabled = false;
                if (!silent) dlg.Cursor = Cursors.Wait;
                syncText.Text = silent ? "自动同步中…" : "正在同步云端账单…";
                statusText.Text = silent
                    ? "正在自动后台刷新 Google Cloud Billing 与 BigQuery 账单…"
                    : "正在通过已加密的 GCP 凭据查询 Google Cloud Billing 与 BigQuery…";
                try
                {
                    var cfg = store.Get(account.Id);
                    CloudBillingSnapshot snap;
                    if (selfTest)
                    {
                        snap = cfg.LastSync ?? new CloudBillingSnapshot { BqStatus = "not_configured" };
                    }
                    else
                    {
                        string bqSpec = cfg.BigQuerySpec;
                        snap = await Task.Run(() => auth.FetchCloudBilling(account.Id, bqSpec, 30));
                    }
                    var merged = CloudCreditsStore.MergeSync(cfg.LastSync, snap);
                    cfg.LastSync = merged;
                    if (!cfg.Configured && merged != null && merged.BqStatus == "ok") cfg.Configured = true;
                    if (merged != null && !string.IsNullOrWhiteSpace(merged.Currency) && string.IsNullOrWhiteSpace(cfg.Currency))
                        cfg.Currency = merged.Currency;
                    store.Set(account.Id, cfg);
                    if (onDataChanged != null) onDataChanged();
                    if (closed) return;
                    render();
                    if (snap.BqStatus == "ok" && (merged == null || string.IsNullOrWhiteSpace(merged.LastError)))
                        statusText.Text = "✓ 已从 BigQuery 同步最新官方消耗（表：" + snap.BqTable + "）。";
                    else if (merged != null && !string.IsNullOrWhiteSpace(merged.LastError))
                        statusText.Text = "⚠ " + merged.LastError;
                    else if (string.Equals(snap.BillingStatus, "error", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(snap.BqStatus, "error", StringComparison.OrdinalIgnoreCase))
                        statusText.Text = "⚠ 云端同步失败：" + CloudCreditsStore.FriendlySyncError(!string.IsNullOrWhiteSpace(snap.BillingMessage) ? snap.BillingMessage : snap.BqMessage);
                    else
                        statusText.Text = "云端同步完成：" + (!string.IsNullOrWhiteSpace(snap.BqMessage) ? snap.BqMessage : "未检测到 BigQuery 账单导出表。");
                }
                catch (Exception ex)
                {
                    if (closed) return;
                    string msg = ex is AggregateException ? ((AggregateException)ex).Flatten().InnerExceptions[0].Message : ex.Message;
                    string friendly = CloudCreditsStore.FriendlySyncError(msg);
                    render();
                    statusText.Text = (silent ? "自动同步未完成：" : "云端同步未完成：") + friendly;
                    if (!selfTest && !silent) MessageBox.Show(dlg, friendly, "同步云端账单失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                finally
                {
                    syncing = false;
                    if (!closed)
                    {
                        syncBtn.IsEnabled = true;
                        settingsBtn.IsEnabled = true;
                        addRecordBtn.IsEnabled = true;
                        dlg.Cursor = null;
                    }
                }
            };

            syncBtn.Click += async delegate { await runSync(false); };

            dlg.Loaded += delegate
            {
                render();
                if (!selfTest)
                {
                    var curCfg = store.Get(account.Id);
                    if (curCfg.AutoSync && CloudCreditsStore.IsSyncStale(curCfg.LastSync, TimeSpan.FromMinutes(15)))
                    {
                        var _ = runSync(true);
                    }
                }
            };
            dlg.Closed += delegate
            {
                closed = true;
                // Release visual references immediately so closing dashboard reclaims memory
                dailyChart.ItemsSource = null;
                servicesList.ItemsSource = null;
                historyList.ItemsSource = null;
                if (onDataChanged != null) onDataChanged();
                Native.TrimMemory(false);
            };

            render();
            return dlg;
        }

        public static bool ShowSettingsDialog(AccountInfo account, Window owner, Func<string, Window> loadWindow, CloudCreditsStore store)
        {
            var dlg = loadWindow("CloudCreditSettings");
            dlg.Owner = owner;
            var cfg = store.Get(account.Id);

            ((TextBlock)dlg.FindName("SettingsProfileLabel")).Text =
                string.Format("配置 {0}（{1}）的赠金额度、预警阈值与 BigQuery 数据集。",
                    !string.IsNullOrWhiteSpace(account.Alias) ? account.Alias : account.Email, account.ProjectId);

            var grantInput = (TextBox)dlg.FindName("TotalGrantInput");
            var currencyCombo = (ComboBox)dlg.FindName("CurrencyCombo");
            var warnInput = (TextBox)dlg.FindName("WarningPctInput");
            var expInput = (TextBox)dlg.FindName("ExpiresAtInput");
            var bqInput = (TextBox)dlg.FindName("BqDatasetInput");
            var baseInput = (TextBox)dlg.FindName("BaselineUsedInput");
            var autoSyncCheck = dlg.FindName("AutoSyncCheck") as CheckBox;
            var valBanner = (UIElement)dlg.FindName("ValidationBanner");
            var valMsg = (TextBlock)dlg.FindName("ValidationMessage");

            grantInput.Text = cfg.TotalGrant.ToString("0.##", CultureInfo.InvariantCulture);
            warnInput.Text = cfg.WarningPercent.ToString(CultureInfo.InvariantCulture);
            expInput.Text = cfg.ExpiresAt ?? "";
            bqInput.Text = cfg.BigQuerySpec ?? "";
            baseInput.Text = cfg.BaselineUsed.ToString("0.##", CultureInfo.InvariantCulture);
            if (autoSyncCheck != null) autoSyncCheck.IsChecked = cfg.AutoSync;
            foreach (ComboBoxItem item in currencyCombo.Items)
            {
                if (string.Equals(Convert.ToString(item.Content), cfg.Currency, StringComparison.OrdinalIgnoreCase))
                {
                    currencyCombo.SelectedItem = item;
                    break;
                }
            }

            ((Button)dlg.FindName("SaveSettingsButton")).Click += delegate
            {
                double grant = 0, baseline = 0;
                int warnPct = 80;
                string err = "";
                if (!double.TryParse(grantInput.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out grant) || grant <= 0 || grant > 10000000)
                    err = "请填写大于 0 的有效赠金总额（例如 300）。";
                else if (!int.TryParse(warnInput.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out warnPct) || warnPct < 1 || warnPct > 100)
                    err = "预警阈值需为 1 到 100 之间的整数（例如 80）。";
                else if (!double.TryParse(string.IsNullOrWhiteSpace(baseInput.Text) ? "0" : baseInput.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out baseline) || baseline < 0)
                    err = "基线已用金额必须为大于等于 0 的数字。";
                else
                {
                    string exp = expInput.Text.Trim();
                    DateTime parsedExp;
                    if (!string.IsNullOrEmpty(exp) && !DateTime.TryParseExact(exp, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsedExp))
                        err = "到期日格式无效，请使用 YYYY-MM-DD（例如 2027-02-28）或留空。";
                }

                if (!string.IsNullOrEmpty(err))
                {
                    valMsg.Text = err;
                    valBanner.Visibility = Visibility.Visible;
                    return;
                }

                var selectedCur = currencyCombo.SelectedItem as ComboBoxItem;
                cfg.Currency = selectedCur != null ? Convert.ToString(selectedCur.Content) : "USD";
                cfg.TotalGrant = Math.Round(grant, 2);
                cfg.WarningPercent = warnPct;
                cfg.ExpiresAt = expInput.Text.Trim();
                cfg.BigQuerySpec = bqInput.Text.Trim();
                cfg.BaselineUsed = Math.Round(baseline, 2);
                if (autoSyncCheck != null) cfg.AutoSync = autoSyncCheck.IsChecked == true;
                cfg.Configured = true;
                store.Set(account.Id, cfg);
                dlg.DialogResult = true;
            };

            dlg.ContentRendered += delegate { grantInput.Focus(); grantInput.SelectAll(); };
            return dlg.ShowDialog() == true;
        }

        public static bool ShowRecordDialog(AccountInfo account, Window owner, Func<string, Window> loadWindow, CloudCreditsStore store)
        {
            var dlg = loadWindow("CloudCreditRecord");
            dlg.Owner = owner;
            var cfg = store.Get(account.Id);
            var currentSummary = CloudCreditSummary.Compute(cfg, account);

            var kindBalance = (RadioButton)dlg.FindName("KindBalanceRadio");
            var kindSpend = (RadioButton)dlg.FindName("KindSpendRadio");
            var amountLabel = (TextBlock)dlg.FindName("AmountFieldLabel");
            var amountInput = (TextBox)dlg.FindName("AmountInput");
            var dateInput = (TextBox)dlg.FindName("DateInput");
            var noteInput = (TextBox)dlg.FindName("NoteInput");
            var previewText = (TextBlock)dlg.FindName("CalcPreviewText");
            var valBanner = (UIElement)dlg.FindName("ValidationBanner");
            var valMsg = (TextBlock)dlg.FindName("ValidationMessage");

            dateInput.Text = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            Action updatePreview = () =>
            {
                bool isBalance = kindBalance.IsChecked == true;
                amountLabel.Text = isBalance
                    ? string.Format("当前剩余赠金余额（{0}）", currentSummary.Currency)
                    : string.Format("本次消耗金额（{0}）", currentSummary.Currency);

                double val;
                if (!double.TryParse(amountInput.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out val) || val < 0)
                {
                    previewText.Text = isBalance
                        ? string.Format("总额 {0} · 上次记录剩余 {1}。输入控制台最新剩余赠金即可自动推算本次消耗。",
                            CloudCreditSummary.FormatMoney(currentSummary.TotalGrant, currentSummary.Currency),
                            CloudCreditSummary.FormatMoney(currentSummary.Remaining, currentSummary.Currency))
                        : string.Format("当前剩余 {0}。输入消耗金额后将从赠金余额中扣减并计入历史趋势。",
                            CloudCreditSummary.FormatMoney(currentSummary.Remaining, currentSummary.Currency));
                    return;
                }

                if (isBalance)
                {
                    double newUsed = Math.Max(0.0, currentSummary.TotalGrant - val);
                    double delta = newUsed - currentSummary.UsedTotal;
                    string deltaStr = delta >= 0
                        ? ("+" + CloudCreditSummary.FormatMoney(delta, currentSummary.Currency))
                        : ("-" + CloudCreditSummary.FormatMoney(Math.Abs(delta), currentSummary.Currency));
                    previewText.Text = string.Format(CultureInfo.InvariantCulture, "校准后：累计已用 {0}（较上次 {1}） · 剩余 {2}（{3:0.0}%）",
                        CloudCreditSummary.FormatMoney(newUsed, currentSummary.Currency),
                        deltaStr,
                        CloudCreditSummary.FormatMoney(val, currentSummary.Currency),
                        currentSummary.TotalGrant > 0 ? Math.Max(0.0, (val / currentSummary.TotalGrant) * 100.0) : 0.0);
                }
                else
                {
                    double newUsed = currentSummary.UsedTotal + val;
                    double newRem = Math.Max(0.0, currentSummary.TotalGrant - newUsed);
                    previewText.Text = string.Format(CultureInfo.InvariantCulture, "记账后：累计已用 {0} · 剩余 {1}（{2:0.0}%）",
                        CloudCreditSummary.FormatMoney(newUsed, currentSummary.Currency),
                        CloudCreditSummary.FormatMoney(newRem, currentSummary.Currency),
                        currentSummary.TotalGrant > 0 ? Math.Max(0.0, (newRem / currentSummary.TotalGrant) * 100.0) : 0.0);
                }
            };

            kindBalance.Checked += delegate { updatePreview(); };
            kindSpend.Checked += delegate { updatePreview(); };
            amountInput.TextChanged += delegate { updatePreview(); };
            updatePreview();

            ((Button)dlg.FindName("SaveRecordButton")).Click += delegate
            {
                double val = 0;
                DateTime parsedDate = DateTime.Today;
                string err = "";
                bool isBalance = kindBalance.IsChecked == true;
                if (!double.TryParse(amountInput.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out val) || val < 0 || val > 10000000)
                    err = "请填写有效的非负金额数字。";
                else if (!isBalance && val <= 0)
                    err = "单笔消耗金额需大于 0。";
                else if (!DateTime.TryParseExact(dateInput.Text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsedDate))
                    err = "日期格式无效，请使用 YYYY-MM-DD（例如 2026-11-30）。";

                if (!string.IsNullOrEmpty(err))
                {
                    valMsg.Text = err;
                    valBanner.Visibility = Visibility.Visible;
                    return;
                }

                string recDateStr = parsedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                cfg.Records.Add(new CreditLedgerRecord
                {
                    Id = "rec_" + Guid.NewGuid().ToString("N").Substring(0, 8),
                    Date = recDateStr,
                    Kind = isBalance ? "balance" : "spend",
                    Amount = Math.Round(val, 2),
                    Note = noteInput.Text.Trim()
                });
                // Avoid modifying BaselineUsed for post-BigQuery or pre-export balance snapshots so BigQuery backfill
                // and next-day exports never double-count; only backdated pre-BigQuery calibrations update BaselineUsed.
                if (isBalance &&
                    cfg.LastSync != null &&
                    string.Equals(cfg.LastSync.BqStatus, "ok", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrEmpty(cfg.LastSync.BqFirstDate) &&
                    string.CompareOrdinal(recDateStr, cfg.LastSync.BqFirstDate) < 0)
                {
                    double targetUsed = Math.Max(0.0, (cfg.TotalGrant > 0 ? cfg.TotalGrant : 300.0) - Math.Round(val, 2));
                    cfg.BaselineUsed = Math.Round(targetUsed, 2);
                }
                cfg.Configured = true;
                store.Set(account.Id, cfg);
                dlg.DialogResult = true;
            };

            dlg.ContentRendered += delegate { amountInput.Focus(); };
            return dlg.ShowDialog() == true;
        }

        private static string FormatSyncStamp(string raw)
        {
            DateTimeOffset dto;
            if (DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out dto))
                return dto.ToLocalTime().ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
            return raw;
        }
    }

    #endregion
}
