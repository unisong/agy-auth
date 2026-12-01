package cli

import (
	"context"
	"errors"
	"fmt"
	"strings"
	"time"

	"github.com/fikrilal/agy-auth/internal/agy"
	"github.com/fikrilal/agy-auth/internal/usage"
)

const billingTimeout = 30 * time.Second

func (a *App) cmdBilling(args []string) int {
	fs := a.newFlagSet("billing")
	projectFlag := fs.String("project", "", "override Google Cloud project ID")
	datasetFlag := fs.String("dataset", "", "BigQuery billing export dataset (dataset or project.dataset)")
	tableFlag := fs.String("table", "", "BigQuery billing export table (dataset.table or project.dataset.table)")
	daysFlag := fs.Int("days", 30, "number of days of daily billing history to query (1-365)")
	if ok, code := a.parseFlags(fs, args); !ok {
		return code
	}
	if fs.NArg() > 1 {
		return a.usageFor("billing", "billing accepts at most one query")
	}
	if a.Billing == nil {
		return a.failCode("billing_error", "Try again later.", "billing provider is unavailable")
	}

	reg, err := a.Store.Load()
	if err != nil {
		return a.registryFailure(err, "could not read the account registry")
	}
	account, tokenFile, code := a.usageTarget(reg, fs.Arg(0))
	if code != 0 {
		return code
	}
	projectID := strings.TrimSpace(*projectFlag)
	if projectID == "" && tokenFile != nil {
		projectID = strings.TrimSpace(tokenFile.ProjectID)
	}
	if projectID == "" && account != nil {
		projectID = strings.TrimSpace(account.ProjectID)
	}
	isGCP := strings.EqualFold(strings.TrimSpace(tokenFile.AuthMethod), agy.AuthMethodGCP) ||
		(account != nil && strings.EqualFold(strings.TrimSpace(account.AuthMethod), agy.AuthMethodGCP))
	if !isGCP && projectID == "" {
		return a.failCode("billing_unsupported", "Select a Google Cloud (Pay As You Go) profile.", "selected account does not use Google Cloud billing")
	}
	if projectID == "" {
		return a.failCode("missing_project", "Pass --project <project-id> or update the Cloud profile.", "no Google Cloud project ID found on this account")
	}

	stop := a.startSpinner("Fetching Google Cloud billing status...")
	ctx, cancel := context.WithTimeout(context.Background(), billingTimeout)
	report, err := a.Billing.FetchBilling(ctx, tokenFile, usage.BillingOptions{
		ProjectID: projectID,
		Dataset:   strings.TrimSpace(*datasetFlag),
		Table:     strings.TrimSpace(*tableFlag),
		Days:      *daysFlag,
	})
	cancel()
	stop()
	if err != nil {
		if errors.Is(err, usage.ErrMissingProject) {
			return a.failCode("missing_project", "Pass --project <project-id>.", "%s", err.Error())
		}
		return a.quotaFailure(err, usageLabel(account, tokenFile))
	}

	if a.JSON {
		payload := map[string]any{
			"account":              account,
			"email":                tokenFile.Email(),
			"project_id":           report.ProjectID,
			"region":               report.Region,
			"updated_at":           report.UpdatedAt,
			"billing_enabled":      report.BillingEnabled,
			"billing_account_id":   report.BillingAccountID,
			"billing_account_name": report.BillingAccountName,
			"billing_open":         report.BillingOpen,
			"currency":             report.Currency,
			"billing_status":       report.BillingStatus,
			"billing_message":      report.BillingMessage,
			"budgets_status":       report.BudgetsStatus,
			"budgets":              report.Budgets,
			"bigquery":             report.BigQuery,
			"console_urls":         report.ConsoleURLs,
		}
		if err := a.emitJSON(payload); err != nil {
			return a.failCode("output_error", "", "could not write JSON output")
		}
		return 0
	}

	fmt.Fprintf(a.Out, "Account:  %s\n", usageLabel(account, tokenFile))
	fmt.Fprintf(a.Out, "Project:  %s\n", report.ProjectID)
	if report.BillingAccountID != "" {
		fmt.Fprintf(a.Out, "Billing:  %s (%s)\n", report.BillingAccountID, report.BillingAccountName)
	} else {
		fmt.Fprintf(a.Out, "Billing:  %s (%s)\n", report.BillingStatus, report.BillingMessage)
	}
	if report.BigQuery.Status == "ok" {
		cur := report.Currency
		if cur == "" {
			cur = "USD"
		}
		fmt.Fprintf(a.Out, "BigQuery: %s (%s .. %s)\n", report.BigQuery.Table, report.BigQuery.FirstDate, report.BigQuery.LastDate)
		fmt.Fprintf(a.Out, "Summary:  gross=%.2f %s, credits_used=%.2f %s, net=%.2f %s\n",
			report.BigQuery.GrossCost, cur, report.BigQuery.CreditsUsed, cur, report.BigQuery.NetCost, cur)
	} else {
		fmt.Fprintf(a.Out, "BigQuery: %s (%s)\n", report.BigQuery.Status, report.BigQuery.Message)
	}
	fmt.Fprintf(a.Out, "Credits:  %s\n", report.ConsoleURLs.Credits)
	return 0
}
