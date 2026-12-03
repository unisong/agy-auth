package usage

import (
	"bytes"
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"math"
	"net/http"
	"net/url"
	"regexp"
	"sort"
	"strconv"
	"strings"
	"sync"
	"time"

	"github.com/fikrilal/agy-auth/internal/agy"
)

const (
	DefaultBillingEndpoint  = "https://cloudbilling.googleapis.com/v1"
	DefaultBudgetsEndpoint  = "https://billingbudgets.googleapis.com/v1"
	DefaultBigQueryEndpoint = "https://bigquery.googleapis.com/bigquery/v2"
	defaultBillingDays      = 30
	maxBillingDays          = 365
	maxBillingQueryBytes    = "1000000000"
	maxDiscoveredDatasets   = 12
	billingHTTPTimeout      = 25 * time.Second
)

var (
	ErrMissingProject = errors.New("missing GCP project ID")
	bqIdentPattern    = regexp.MustCompile(`^[A-Za-z0-9_-]{1,128}$`)
	bqProjectPattern  = regexp.MustCompile(`^[a-z][a-z0-9:-]{2,127}$`)
)

// BillingOptions controls how FetchBilling queries Cloud Billing and BigQuery.
type BillingOptions struct {
	ProjectID string
	Dataset   string
	Table     string
	Days      int
}

// BillingProvider fetches read-only GCP billing, budget, and BigQuery credit spend data.
type BillingProvider interface {
	FetchBilling(ctx context.Context, token *agy.TokenFile, opts BillingOptions) (BillingReport, error)
}

// BillingReport summarizes a GCP project's billing account, budgets, and credit usage.
type BillingReport struct {
	ProjectID          string             `json:"project_id"`
	Region             string             `json:"region,omitempty"`
	UpdatedAt          time.Time          `json:"updated_at"`
	BillingEnabled     bool               `json:"billing_enabled"`
	BillingAccountID   string             `json:"billing_account_id,omitempty"`
	BillingAccountName string             `json:"billing_account_name,omitempty"`
	BillingOpen        bool               `json:"billing_open"`
	Currency           string             `json:"currency,omitempty"`
	BillingStatus      string             `json:"billing_status"`
	BillingMessage     string             `json:"billing_message,omitempty"`
	BudgetsStatus      string             `json:"budgets_status,omitempty"`
	Budgets            []BillingBudget    `json:"budgets"`
	BigQuery           BigQuerySpend      `json:"bigquery"`
	ConsoleURLs        BillingConsoleURLs `json:"console_urls"`
}

type BillingBudget struct {
	Name       string    `json:"name"`
	Amount     float64   `json:"amount"`
	Currency   string    `json:"currency,omitempty"`
	Thresholds []float64 `json:"thresholds,omitempty"`
}

type BigQuerySpend struct {
	Status             string                `json:"status"`
	Message            string                `json:"message,omitempty"`
	Table              string                `json:"table,omitempty"`
	Currency           string                `json:"currency,omitempty"`
	FirstDate          string                `json:"first_date,omitempty"`
	LastDate           string                `json:"last_date,omitempty"`
	GrossCost          float64               `json:"gross_cost"`
	CreditsUsed        float64               `json:"credits_used"`
	NetCost            float64               `json:"net_cost"`
	ProjectGrossCost   float64               `json:"project_gross_cost"`
	ProjectCreditsUsed float64               `json:"project_credits_used"`
	Daily              []BillingDailySpend   `json:"daily"`
	Services           []BillingServiceSpend `json:"services"`
}

type BillingDailySpend struct {
	Date       string  `json:"date"`
	GrossCost  float64 `json:"gross_cost"`
	CreditUsed float64 `json:"credit_used"`
	NetCost    float64 `json:"net_cost"`
}

type BillingServiceSpend struct {
	Service    string  `json:"service"`
	GrossCost  float64 `json:"gross_cost"`
	CreditUsed float64 `json:"credit_used"`
	NetCost    float64 `json:"net_cost"`
}

type BillingConsoleURLs struct {
	Credits        string `json:"credits"`
	Reports        string `json:"reports"`
	Budgets        string `json:"budgets"`
	Export         string `json:"export"`
	EnableBilling  string `json:"enable_billing"`
	EnableBigQuery string `json:"enable_bigquery"`
}

// BillingEndpoints allows tests to inject mock Google Cloud REST servers.
type BillingEndpoints struct {
	Billing  string
	Budgets  string
	BigQuery string
}

func (c *Client) FetchBilling(ctx context.Context, token *agy.TokenFile, opts BillingOptions) (BillingReport, error) {
	return c.FetchBillingWithEndpoints(ctx, token, opts, BillingEndpoints{})
}

func (c *Client) FetchBillingWithEndpoints(ctx context.Context, token *agy.TokenFile, opts BillingOptions, endpoints BillingEndpoints) (BillingReport, error) {
	projectID := strings.TrimSpace(opts.ProjectID)
	region := ""
	if token != nil {
		if projectID == "" {
			projectID = strings.TrimSpace(token.ProjectID)
		}
		region = strings.TrimSpace(token.Region)
	}
	if projectID == "" {
		return BillingReport{}, ErrMissingProject
	}
	days := opts.Days
	if days <= 0 {
		days = defaultBillingDays
	}
	if days > maxBillingDays {
		days = maxBillingDays
	}

	accessToken, err := c.accessToken(ctx, token)
	if err != nil {
		return BillingReport{}, err
	}

	billingBase := firstNonEmpty(strings.TrimRight(endpoints.Billing, "/"), DefaultBillingEndpoint)
	budgetsBase := firstNonEmpty(strings.TrimRight(endpoints.Budgets, "/"), DefaultBudgetsEndpoint)
	bqBase := firstNonEmpty(strings.TrimRight(endpoints.BigQuery, "/"), DefaultBigQueryEndpoint)

	report := BillingReport{
		ProjectID:     projectID,
		Region:        region,
		UpdatedAt:     c.now().UTC(),
		BillingStatus: "unknown",
		Budgets:       []BillingBudget{},
		BigQuery: BigQuerySpend{
			Status:   "not_configured",
			Daily:    []BillingDailySpend{},
			Services: []BillingServiceSpend{},
		},
		ConsoleURLs: buildConsoleURLs(projectID, ""),
	}

	// 1. Project Billing Info
	var billingInfo struct {
		BillingAccountName string `json:"billingAccountName"`
		BillingEnabled     bool   `json:"billingEnabled"`
	}
	status, apiMsg, err := c.gcpRequest(ctx, http.MethodGet, billingBase+"/projects/"+url.PathEscape(projectID)+"/billingInfo", nil, accessToken, projectID, &billingInfo)
	if err != nil {
		report.BillingStatus = "error"
		report.BillingMessage = err.Error()
	} else if status >= 200 && status <= 299 {
		report.BillingEnabled = billingInfo.BillingEnabled
		billingID := strings.TrimPrefix(strings.TrimSpace(billingInfo.BillingAccountName), "billingAccounts/")
		report.BillingAccountID = billingID
		report.ConsoleURLs = buildConsoleURLs(projectID, billingID)
		if !billingInfo.BillingEnabled || billingID == "" {
			report.BillingStatus = "not_linked"
			report.BillingMessage = "该项目尚未关联有效的 Google Cloud 结算账号。"
		} else {
			report.BillingStatus = "ok"
		}
	} else {
		report.BillingStatus, report.BillingMessage = classifyGCPError(status, apiMsg, "Cloud Billing API")
	}

	// 2. Fetch Billing Account metadata, Budgets, and BigQuery spend concurrently
	var wg sync.WaitGroup
	var acctName, acctCurrency, budgetsStatus string
	var acctOpen bool
	var budgetsList []BillingBudget
	var bqResult BigQuerySpend

	if report.BillingStatus == "ok" {
		wg.Add(1)
		go func() {
			defer wg.Done()
			acctName, acctOpen, acctCurrency, budgetsStatus, budgetsList = c.fetchBillingAccountAndBudgets(ctx, billingBase, budgetsBase, projectID, report.BillingAccountID, accessToken)
		}()
	}

	wg.Add(1)
	go func() {
		defer wg.Done()
		bqResult = c.fetchBigQuerySpend(ctx, bqBase, projectID, report.BillingAccountID, opts, days, accessToken)
	}()

	wg.Wait()

	if report.BillingStatus == "ok" {
		report.BillingAccountName = acctName
		report.BillingOpen = acctOpen
		report.Currency = acctCurrency
		report.BudgetsStatus = budgetsStatus
		if budgetsList != nil {
			report.Budgets = budgetsList
		}
	}
	report.BigQuery = bqResult
	if report.Currency == "" && report.BigQuery.Currency != "" {
		report.Currency = report.BigQuery.Currency
	}

	return report, nil
}

func (c *Client) fetchBillingAccountAndBudgets(ctx context.Context, billingBase, budgetsBase, projectID, billingID, accessToken string) (string, bool, string, string, []BillingBudget) {
	var wg sync.WaitGroup
	var acctName, acctCurrency, budgetsStatus string
	var acctOpen bool
	budgets := []BillingBudget{}

	wg.Add(2)
	go func() {
		defer wg.Done()
		var acct struct {
			DisplayName  string `json:"displayName"`
			Open         bool   `json:"open"`
			CurrencyCode string `json:"currencyCode"`
		}
		status, _, err := c.gcpRequest(ctx, http.MethodGet, billingBase+"/billingAccounts/"+url.PathEscape(billingID), nil, accessToken, projectID, &acct)
		if err == nil && status >= 200 && status <= 299 {
			acctName = strings.TrimSpace(acct.DisplayName)
			acctOpen = acct.Open
			acctCurrency = strings.TrimSpace(acct.CurrencyCode)
		}
	}()

	go func() {
		defer wg.Done()
		var budgetsResp struct {
			Budgets []struct {
				DisplayName string `json:"displayName"`
				Amount      struct {
					SpecifiedAmount *struct {
						CurrencyCode string `json:"currencyCode"`
						Units        string `json:"units"`
						Nanos        int64  `json:"nanos"`
					} `json:"specifiedAmount"`
				} `json:"amount"`
				ThresholdRules []struct {
					ThresholdPercent float64 `json:"thresholdPercent"`
				} `json:"thresholdRules"`
			} `json:"budgets"`
		}
		bStatus, _, bErr := c.gcpRequest(ctx, http.MethodGet, budgetsBase+"/billingAccounts/"+url.PathEscape(billingID)+"/budgets", nil, accessToken, projectID, &budgetsResp)
		if bErr != nil {
			budgetsStatus = "error"
			return
		}
		if bStatus < 200 || bStatus > 299 {
			budgetsStatus, _ = classifyGCPError(bStatus, "", "Cloud Billing Budgets API")
			return
		}
		budgetsStatus = "ok"
		for _, b := range budgetsResp.Budgets {
			entry := BillingBudget{Name: strings.TrimSpace(b.DisplayName)}
			if b.Amount.SpecifiedAmount != nil {
				units, _ := strconv.ParseFloat(b.Amount.SpecifiedAmount.Units, 64)
				entry.Amount = roundMoney(units + float64(b.Amount.SpecifiedAmount.Nanos)/1e9)
				entry.Currency = strings.TrimSpace(b.Amount.SpecifiedAmount.CurrencyCode)
			}
			for _, rule := range b.ThresholdRules {
				if rule.ThresholdPercent > 0 {
					entry.Thresholds = append(entry.Thresholds, math.Round(rule.ThresholdPercent*1000)/10)
				}
			}
			sort.Float64s(entry.Thresholds)
			budgets = append(budgets, entry)
		}
	}()

	wg.Wait()
	if acctCurrency == "" {
		for _, b := range budgets {
			if b.Currency != "" {
				acctCurrency = b.Currency
				break
			}
		}
	}
	return acctName, acctOpen, acctCurrency, budgetsStatus, budgets
}

func (c *Client) fetchBigQuerySpend(ctx context.Context, bqBase, projectID, billingID string, opts BillingOptions, days int, accessToken string) BigQuerySpend {
	res := BigQuerySpend{
		Status:   "not_configured",
		Daily:    []BillingDailySpend{},
		Services: []BillingServiceSpend{},
	}
	bqProject, dataset, table, err := c.resolveBigQueryTable(ctx, bqBase, projectID, billingID, opts, accessToken)
	if err != nil {
		var gcpErr *gcpStatusErr
		if errors.As(err, &gcpErr) {
			res.Status = gcpErr.code
			res.Message = gcpErr.message
		} else {
			res.Status = "error"
			res.Message = err.Error()
		}
		return res
	}
	if table == "" {
		if dataset != "" {
			res.Status = "no_data"
			res.Message = fmt.Sprintf("已连接 BigQuery 数据集 %s，等待 Google Cloud 首次创建并写入账单导出表（开启导出后通常需数小时）。", dataset)
			return res
		}
		res.Status = "not_configured"
		res.Message = "未检测到 BigQuery 账单导出表（gcp_billing_export_v1_*）。开启后可自动同步每日官方赠金消耗。"
		return res
	}

	fqTable := fmt.Sprintf("%s.%s.%s", bqProject, dataset, table)
	res.Table = fqTable
	jobProject := projectID

	summarySQL := fmt.Sprintf(
		"SELECT "+
			"IFNULL(ANY_VALUE(currency), '') AS currency, "+
			"ROUND(IFNULL(SUM(cost), 0), 4) AS gross_cost, "+
			"ROUND(IFNULL(ABS(SUM(IFNULL((SELECT SUM(c.amount) FROM UNNEST(credits) c), 0))), 0), 4) AS credits_used, "+
			"ROUND(IFNULL(SUM(cost) + SUM(IFNULL((SELECT SUM(c.amount) FROM UNNEST(credits) c), 0)), 0), 4) AS net_cost, "+
			"ROUND(IFNULL(SUM(IF(project.id = @project_id, cost, 0)), 0), 4) AS proj_gross, "+
			"ROUND(IFNULL(ABS(SUM(IF(project.id = @project_id, IFNULL((SELECT SUM(c.amount) FROM UNNEST(credits) c), 0), 0))), 0), 4) AS proj_credits, "+
			"IFNULL(FORMAT_DATE('%%Y-%%m-%%d', COALESCE(MIN(IF(ABS(cost) > 0.0001 OR ABS(IFNULL((SELECT SUM(c.amount) FROM UNNEST(credits) c), 0)) > 0.0001, DATE(usage_start_time), NULL)), MIN(DATE(usage_start_time)))), '') AS first_date, "+
			"IFNULL(FORMAT_DATE('%%Y-%%m-%%d', COALESCE(MAX(IF(ABS(cost) > 0.0001 OR ABS(IFNULL((SELECT SUM(c.amount) FROM UNNEST(credits) c), 0)) > 0.0001, DATE(usage_start_time), NULL)), MAX(DATE(usage_start_time)))), '') AS last_date "+
			"FROM `%s`",
		fqTable,
	)
	dailySQL := fmt.Sprintf(
		"SELECT "+
			"FORMAT_DATE('%%Y-%%m-%%d', DATE(usage_start_time)) AS usage_date, "+
			"ROUND(IFNULL(SUM(cost), 0), 4) AS gross_cost, "+
			"ROUND(IFNULL(ABS(SUM(IFNULL((SELECT SUM(c.amount) FROM UNNEST(credits) c), 0))), 0), 4) AS credit_used, "+
			"ROUND(IFNULL(SUM(cost) + SUM(IFNULL((SELECT SUM(c.amount) FROM UNNEST(credits) c), 0)), 0), 4) AS net_cost "+
			"FROM `%s` "+
			"WHERE DATE(usage_start_time) >= DATE_SUB(CURRENT_DATE(), INTERVAL @days DAY) "+
			"GROUP BY usage_date "+
			"HAVING ABS(SUM(cost)) > 0.0001 OR ABS(SUM(IFNULL((SELECT SUM(c.amount) FROM UNNEST(credits) c), 0))) > 0.0001 "+
			"ORDER BY usage_date ASC",
		fqTable,
	)
	svcSQL := fmt.Sprintf(
		"SELECT "+
			"IFNULL(service.description, 'Other') AS service_name, "+
			"ROUND(IFNULL(SUM(cost), 0), 4) AS gross_cost, "+
			"ROUND(IFNULL(ABS(SUM(IFNULL((SELECT SUM(c.amount) FROM UNNEST(credits) c), 0))), 0), 4) AS credit_used, "+
			"ROUND(IFNULL(SUM(cost) + SUM(IFNULL((SELECT SUM(c.amount) FROM UNNEST(credits) c), 0)), 0), 4) AS net_cost "+
			"FROM `%s` "+
			"GROUP BY service_name "+
			"HAVING ABS(SUM(cost)) > 0.0001 OR ABS(SUM(IFNULL((SELECT SUM(c.amount) FROM UNNEST(credits) c), 0))) > 0.0001 "+
			"ORDER BY gross_cost DESC LIMIT 8",
		fqTable,
	)

	var (
		wg          sync.WaitGroup
		summaryRows [][]string
		sStatus     int
		sMsg        string
		sErr        error
		dailyRows   [][]string
		dStatus     int
		dErr        error
		svcRows     [][]string
		vStatus     int
		vErr        error
	)

	wg.Add(3)
	go func() {
		defer wg.Done()
		summaryRows, sStatus, sMsg, sErr = c.runBigQuery(ctx, bqBase, jobProject, summarySQL, []bqParam{
			{Name: "project_id", Type: "STRING", Value: projectID},
		}, accessToken)
	}()
	go func() {
		defer wg.Done()
		dailyRows, dStatus, _, dErr = c.runBigQuery(ctx, bqBase, jobProject, dailySQL, []bqParam{
			{Name: "days", Type: "INT64", Value: strconv.Itoa(days)},
		}, accessToken)
	}()
	go func() {
		defer wg.Done()
		svcRows, vStatus, _, vErr = c.runBigQuery(ctx, bqBase, jobProject, svcSQL, nil, accessToken)
	}()
	wg.Wait()

	if sErr != nil {
		res.Status = "error"
		res.Message = sErr.Error()
		return res
	}
	if sStatus < 200 || sStatus > 299 {
		res.Status, res.Message = classifyGCPError(sStatus, sMsg, "BigQuery API")
		return res
	}
	if len(summaryRows) == 0 || (len(summaryRows[0]) >= 8 && summaryRows[0][6] == "" && summaryRows[0][7] == "") {
		res.Status = "no_data"
		res.Message = "已发现账单表，但尚无新消耗写入（BigQuery 仅记录开启导出后产生的新费用，首次写入通常需数小时至 24 小时）。"
		return res
	}
	row := summaryRows[0]
	if len(row) >= 8 {
		res.Currency = strings.TrimSpace(row[0])
		res.GrossCost = roundMoney(parseBQFloat(row[1]))
		res.CreditsUsed = roundMoney(parseBQFloat(row[2]))
		res.NetCost = roundMoney(parseBQFloat(row[3]))
		res.ProjectGrossCost = roundMoney(parseBQFloat(row[4]))
		res.ProjectCreditsUsed = roundMoney(parseBQFloat(row[5]))
		res.FirstDate = strings.TrimSpace(row[6])
		res.LastDate = strings.TrimSpace(row[7])
	}

	if dErr == nil && dStatus >= 200 && dStatus <= 299 {
		for _, r := range dailyRows {
			if len(r) < 4 || strings.TrimSpace(r[0]) == "" {
				continue
			}
			gross := roundMoney(parseBQFloat(r[1]))
			credit := roundMoney(parseBQFloat(r[2]))
			net := roundMoney(parseBQFloat(r[3]))
			if math.Abs(gross) <= 0.0001 && math.Abs(credit) <= 0.0001 && math.Abs(net) <= 0.0001 {
				continue
			}
			res.Daily = append(res.Daily, BillingDailySpend{
				Date:       strings.TrimSpace(r[0]),
				GrossCost:  gross,
				CreditUsed: credit,
				NetCost:    net,
			})
		}
	}

	if vErr == nil && vStatus >= 200 && vStatus <= 299 {
		for _, r := range svcRows {
			if len(r) < 4 || strings.TrimSpace(r[0]) == "" {
				continue
			}
			gross := roundMoney(parseBQFloat(r[1]))
			credit := roundMoney(parseBQFloat(r[2]))
			net := roundMoney(parseBQFloat(r[3]))
			if math.Abs(gross) <= 0.0001 && math.Abs(credit) <= 0.0001 && math.Abs(net) <= 0.0001 {
				continue
			}
			res.Services = append(res.Services, BillingServiceSpend{
				Service:    strings.TrimSpace(r[0]),
				GrossCost:  gross,
				CreditUsed: credit,
				NetCost:    net,
			})
		}
	}

	res.Status = "ok"
	return res
}

type gcpStatusErr struct {
	code    string
	message string
}

func (e *gcpStatusErr) Error() string { return e.message }

func (c *Client) resolveBigQueryTable(ctx context.Context, bqBase, projectID, billingID string, opts BillingOptions, accessToken string) (string, string, string, error) {
	if rawTable := strings.TrimSpace(opts.Table); rawTable != "" {
		p, d, t, err := ParseBigQueryTable(rawTable, projectID)
		if err != nil {
			return "", "", "", &gcpStatusErr{code: "invalid_config", message: err.Error()}
		}
		return p, d, t, nil
	}

	preferredSuffix := strings.ReplaceAll(strings.TrimSpace(billingID), "-", "_")

	if rawDS := strings.TrimSpace(opts.Dataset); rawDS != "" {
		p, d, err := ParseBigQueryDataset(rawDS, projectID)
		if err != nil {
			return "", "", "", &gcpStatusErr{code: "invalid_config", message: err.Error()}
		}
		table, err := c.findBillingTableInDataset(ctx, bqBase, p, d, preferredSuffix, accessToken)
		if err != nil {
			return "", "", "", err
		}
		return p, d, table, nil
	}

	// Auto-discover datasets in the GCP project
	var dsResp struct {
		Datasets []struct {
			DatasetReference struct {
				DatasetID string `json:"datasetId"`
				ProjectID string `json:"projectId"`
			} `json:"datasetReference"`
		} `json:"datasets"`
	}
	status, apiMsg, err := c.gcpRequest(ctx, http.MethodGet, bqBase+"/projects/"+url.PathEscape(projectID)+"/datasets?maxResults="+strconv.Itoa(maxDiscoveredDatasets), nil, accessToken, projectID, &dsResp)
	if err != nil {
		return "", "", "", err
	}
	if status < 200 || status > 299 {
		code, msg := classifyGCPError(status, apiMsg, "BigQuery API")
		return "", "", "", &gcpStatusErr{code: code, message: msg}
	}

	for _, ds := range dsResp.Datasets {
		p := firstNonEmpty(strings.TrimSpace(ds.DatasetReference.ProjectID), projectID)
		d := strings.TrimSpace(ds.DatasetReference.DatasetID)
		if d == "" || !bqIdentPattern.MatchString(d) {
			continue
		}
		table, findErr := c.findBillingTableInDataset(ctx, bqBase, p, d, preferredSuffix, accessToken)
		if findErr != nil {
			continue
		}
		if table != "" {
			return p, d, table, nil
		}
	}
	return "", "", "", nil
}

func (c *Client) findBillingTableInDataset(ctx context.Context, bqBase, bqProject, dataset, preferredSuffix, accessToken string) (string, error) {
	var tblResp struct {
		Tables []struct {
			TableReference struct {
				TableID string `json:"tableId"`
			} `json:"tableReference"`
		} `json:"tables"`
	}
	endpoint := fmt.Sprintf("%s/projects/%s/datasets/%s/tables?maxResults=50", bqBase, url.PathEscape(bqProject), url.PathEscape(dataset))
	status, apiMsg, err := c.gcpRequest(ctx, http.MethodGet, endpoint, nil, accessToken, bqProject, &tblResp)
	if err != nil {
		return "", err
	}
	if status < 200 || status > 299 {
		code, msg := classifyGCPError(status, apiMsg, "BigQuery API")
		return "", &gcpStatusErr{code: code, message: msg}
	}

	var fallbackStandard, fallbackDetailed string
	for _, t := range tblResp.Tables {
		id := strings.TrimSpace(t.TableReference.TableID)
		if !bqIdentPattern.MatchString(id) {
			continue
		}
		if strings.HasPrefix(id, "gcp_billing_export_v1_") {
			if preferredSuffix != "" && strings.HasSuffix(id, preferredSuffix) {
				return id, nil
			}
			if fallbackStandard == "" {
				fallbackStandard = id
			}
		} else if strings.HasPrefix(id, "gcp_billing_export_resource_v1_") {
			if preferredSuffix != "" && strings.HasSuffix(id, preferredSuffix) && fallbackStandard == "" {
				fallbackDetailed = id
			} else if fallbackDetailed == "" {
				fallbackDetailed = id
			}
		}
	}
	if fallbackStandard != "" {
		return fallbackStandard, nil
	}
	return fallbackDetailed, nil
}

// ParseBigQueryDataset validates and splits "dataset" or "project.dataset".
func ParseBigQueryDataset(raw, defaultProject string) (string, string, error) {
	cleaned := strings.Trim(strings.TrimSpace(raw), "`")
	parts := strings.Split(cleaned, ".")
	var proj, ds string
	switch len(parts) {
	case 1:
		proj = strings.TrimSpace(defaultProject)
		ds = strings.TrimSpace(parts[0])
	case 2:
		proj = strings.TrimSpace(parts[0])
		ds = strings.TrimSpace(parts[1])
	default:
		return "", "", errors.New("BigQuery 数据集格式无效，请使用 dataset 或 project.dataset")
	}
	if !bqProjectPattern.MatchString(proj) || !bqIdentPattern.MatchString(ds) {
		return "", "", errors.New("BigQuery 项目或数据集名称包含非法字符")
	}
	return proj, ds, nil
}

// ParseBigQueryTable validates and splits "dataset.table" or "project.dataset.table".
func ParseBigQueryTable(raw, defaultProject string) (string, string, string, error) {
	cleaned := strings.Trim(strings.TrimSpace(raw), "`")
	parts := strings.Split(cleaned, ".")
	var proj, ds, tbl string
	switch len(parts) {
	case 2:
		proj = strings.TrimSpace(defaultProject)
		ds = strings.TrimSpace(parts[0])
		tbl = strings.TrimSpace(parts[1])
	case 3:
		proj = strings.TrimSpace(parts[0])
		ds = strings.TrimSpace(parts[1])
		tbl = strings.TrimSpace(parts[2])
	default:
		return "", "", "", errors.New("BigQuery 表格式无效，请使用 project.dataset.table 或 dataset.table")
	}
	if !bqProjectPattern.MatchString(proj) || !bqIdentPattern.MatchString(ds) || !bqIdentPattern.MatchString(tbl) {
		return "", "", "", errors.New("BigQuery 表路径包含非法字符")
	}
	return proj, ds, tbl, nil
}

type bqParam struct {
	Name  string
	Type  string
	Value string
}

func (c *Client) runBigQuery(ctx context.Context, bqBase, jobProject, sql string, params []bqParam, accessToken string) ([][]string, int, string, error) {
	type paramType struct {
		Type string `json:"type"`
	}
	type paramVal struct {
		Value string `json:"value"`
	}
	type queryParam struct {
		Name           string    `json:"name"`
		ParameterType  paramType `json:"parameterType"`
		ParameterValue paramVal  `json:"parameterValue"`
	}
	reqBody := map[string]any{
		"query":              sql,
		"useLegacySql":       false,
		"timeoutMs":          20000,
		"maximumBytesBilled": maxBillingQueryBytes,
	}
	if len(params) > 0 {
		qParams := make([]queryParam, 0, len(params))
		for _, p := range params {
			qParams = append(qParams, queryParam{
				Name:           p.Name,
				ParameterType:  paramType{Type: p.Type},
				ParameterValue: paramVal{Value: p.Value},
			})
		}
		reqBody["parameterMode"] = "NAMED"
		reqBody["queryParameters"] = qParams
	}

	type bqQueryResp struct {
		JobComplete  bool `json:"jobComplete"`
		JobReference struct {
			ProjectID string `json:"projectId"`
			JobID     string `json:"jobId"`
			Location  string `json:"location"`
		} `json:"jobReference"`
		Rows []struct {
			F []struct {
				V any `json:"v"`
			} `json:"f"`
		} `json:"rows"`
	}
	var resp bqQueryResp
	endpoint := fmt.Sprintf("%s/projects/%s/queries", bqBase, url.PathEscape(jobProject))
	status, apiMsg, err := c.gcpRequest(ctx, http.MethodPost, endpoint, reqBody, accessToken, jobProject, &resp)
	if err != nil || status < 200 || status > 299 {
		return nil, status, apiMsg, err
	}
	// If BigQuery did not finish within the initial timeout, poll GetQueryResults cleanly.
	for attempt := 0; !resp.JobComplete && resp.JobReference.JobID != "" && attempt < 4; attempt++ {
		pollURL := fmt.Sprintf("%s/projects/%s/queries/%s?timeoutMs=10000",
			bqBase,
			url.PathEscape(firstNonEmpty(resp.JobReference.ProjectID, jobProject)),
			url.PathEscape(resp.JobReference.JobID))
		if resp.JobReference.Location != "" {
			pollURL += "&location=" + url.QueryEscape(resp.JobReference.Location)
		}
		var pollResp bqQueryResp
		pStatus, pMsg, pErr := c.gcpRequest(ctx, http.MethodGet, pollURL, nil, accessToken, jobProject, &pollResp)
		if pErr != nil || pStatus < 200 || pStatus > 299 {
			return nil, pStatus, pMsg, pErr
		}
		resp = pollResp
	}
	if !resp.JobComplete && len(resp.Rows) == 0 {
		return nil, http.StatusGatewayTimeout, "BigQuery 查询超时未完成", nil
	}
	out := make([][]string, 0, len(resp.Rows))
	for _, row := range resp.Rows {
		cols := make([]string, len(row.F))
		for i, cell := range row.F {
			if cell.V != nil {
				cols[i] = fmt.Sprint(cell.V)
			}
		}
		out = append(out, cols)
	}
	return out, status, "", nil
}

func (c *Client) gcpRequest(ctx context.Context, method, targetURL string, body any, accessToken, quotaProject string, out any) (int, string, error) {
	var rawBody []byte
	if body != nil {
		var err error
		rawBody, err = json.Marshal(body)
		if err != nil {
			return 0, "", ErrInvalidResponse
		}
	}

	var client *http.Client
	if c.HTTPClient == nil {
		client = &http.Client{Timeout: billingHTTPTimeout}
	} else if c.HTTPClient.Timeout > 0 && c.HTTPClient.Timeout < billingHTTPTimeout {
		cloned := *c.HTTPClient
		cloned.Timeout = billingHTTPTimeout
		client = &cloned
	} else {
		client = c.HTTPClient
	}

	for attempt := 0; attempt < 2; attempt++ {
		var bodyReader io.Reader
		if rawBody != nil {
			bodyReader = bytes.NewReader(rawBody)
		}
		req, err := http.NewRequestWithContext(ctx, method, targetURL, bodyReader)
		if err != nil {
			return 0, "", ErrNetwork
		}
		req.Header.Set("Authorization", "Bearer "+accessToken)
		req.Header.Set("Accept", "application/json")
		if strings.TrimSpace(quotaProject) != "" {
			req.Header.Set("X-Goog-User-Project", strings.TrimSpace(quotaProject))
		}
		if rawBody != nil {
			req.Header.Set("Content-Type", "application/json")
		}
		if c.UserAgent != "" {
			req.Header.Set("User-Agent", c.UserAgent)
		}

		resp, err := client.Do(req)
		if err != nil {
			tErr := transportError(err)
			if attempt == 0 && ctx.Err() == nil && (errors.Is(tErr, ErrNetwork) || errors.Is(tErr, ErrTimeout)) {
				select {
				case <-time.After(350 * time.Millisecond):
					continue
				case <-ctx.Done():
					return 0, "", transportError(ctx.Err())
				}
			}
			return 0, "", tErr
		}
		raw, readErr := io.ReadAll(io.LimitReader(resp.Body, maxResponseBytes))
		resp.Body.Close()
		if readErr != nil {
			if attempt == 0 && ctx.Err() == nil {
				continue
			}
			return resp.StatusCode, "", ErrNetwork
		}
		if resp.StatusCode < 200 || resp.StatusCode > 299 {
			return resp.StatusCode, extractGCPErrorMessage(raw), nil
		}
		if out != nil && len(raw) > 0 {
			if err := json.Unmarshal(raw, out); err != nil {
				return resp.StatusCode, "", ErrInvalidResponse
			}
		}
		return resp.StatusCode, "", nil
	}
	return 0, "", ErrNetwork
}

func extractGCPErrorMessage(raw []byte) string {
	var errDoc struct {
		Error struct {
			Message string `json:"message"`
		} `json:"error"`
	}
	if err := json.Unmarshal(raw, &errDoc); err == nil && strings.TrimSpace(errDoc.Error.Message) != "" {
		return strings.TrimSpace(errDoc.Error.Message)
	}
	return ""
}

func classifyGCPError(status int, apiMsg, serviceLabel string) (string, string) {
	lower := strings.ToLower(apiMsg)
	switch status {
	case http.StatusUnauthorized:
		return "auth", "Google 授权已失效，请重新授权或刷新凭据。"
	case http.StatusForbidden:
		if strings.Contains(lower, "has not been used") || strings.Contains(lower, "is disabled") || strings.Contains(lower, "not enabled") {
			return "api_disabled", serviceLabel + " 尚未在当前项目中启用。"
		}
		return "forbidden", "当前账号缺少访问 " + serviceLabel + " 的权限（或 API 未启用）。"
	case http.StatusNotFound:
		return "not_configured", "未找到对应的云端账单资源或数据集。"
	default:
		return fmt.Sprintf("http_%d", status), fmt.Sprintf("%s 返回 HTTP %d。", serviceLabel, status)
	}
}

func buildConsoleURLs(projectID, billingID string) BillingConsoleURLs {
	pq := url.QueryEscape(projectID)
	enableBilling := "https://console.cloud.google.com/apis/library/cloudbilling.googleapis.com?project=" + pq
	enableBQ := "https://console.cloud.google.com/apis/library/bigquery.googleapis.com?project=" + pq
	if billingID == "" {
		return BillingConsoleURLs{
			Credits:        "https://console.cloud.google.com/billing/linkedaccount?project=" + pq,
			Reports:        "https://console.cloud.google.com/billing/reports?project=" + pq,
			Budgets:        "https://console.cloud.google.com/billing/budgets?project=" + pq,
			Export:         "https://console.cloud.google.com/billing/export?project=" + pq,
			EnableBilling:  enableBilling,
			EnableBigQuery: enableBQ,
		}
	}
	bid := url.PathEscape(billingID)
	return BillingConsoleURLs{
		Credits:        fmt.Sprintf("https://console.cloud.google.com/billing/%s/credits?project=%s", bid, pq),
		Reports:        fmt.Sprintf("https://console.cloud.google.com/billing/%s/reports?project=%s", bid, pq),
		Budgets:        fmt.Sprintf("https://console.cloud.google.com/billing/%s/budgets?project=%s", bid, pq),
		Export:         fmt.Sprintf("https://console.cloud.google.com/billing/%s/export?project=%s", bid, pq),
		EnableBilling:  enableBilling,
		EnableBigQuery: enableBQ,
	}
}

func parseBQFloat(s string) float64 {
	v, err := strconv.ParseFloat(strings.TrimSpace(s), 64)
	if err != nil || math.IsNaN(v) || math.IsInf(v, 0) {
		return 0
	}
	return v
}

func roundMoney(v float64) float64 {
	return math.Round(v*10000) / 10000
}

func firstNonEmpty(values ...string) string {
	for _, v := range values {
		if v != "" {
			return v
		}
	}
	return ""
}
