package usage

import (
	"context"
	"encoding/json"
	"net/http"
	"net/http/httptest"
	"strings"
	"testing"
	"time"

	"github.com/fikrilal/agy-auth/internal/agy"
)

func testGCPToken() *agy.TokenFile {
	return &agy.TokenFile{
		AuthMethod: agy.AuthMethodGCP,
		ProjectID:  "demo-cloud-project",
		Region:     "global",
		Token: agy.Token{
			AccessToken:  "test-access-token",
			RefreshToken: "test-refresh-token",
			Expiry:       time.Now().Add(time.Hour).UTC().Format(time.RFC3339),
		},
	}
}

func TestFetchBillingFullBigQueryFlow(t *testing.T) {
	srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		if r.Header.Get("Authorization") != "Bearer test-access-token" {
			w.WriteHeader(http.StatusUnauthorized)
			return
		}
		if r.Header.Get("X-Goog-User-Project") != "demo-cloud-project" {
			w.WriteHeader(http.StatusBadRequest)
			return
		}
		w.Header().Set("Content-Type", "application/json")
		switch {
		case r.Method == http.MethodGet && r.URL.Path == "/billing/projects/demo-cloud-project/billingInfo":
			_ = json.NewEncoder(w).Encode(map[string]any{
				"billingEnabled":     true,
				"billingAccountName": "billingAccounts/012345-6789AB-CDEF01",
			})
		case r.Method == http.MethodGet && r.URL.Path == "/billing/billingAccounts/012345-6789AB-CDEF01":
			_ = json.NewEncoder(w).Encode(map[string]any{
				"displayName":  "Free Trial Billing",
				"open":         true,
				"currencyCode": "USD",
			})
		case r.Method == http.MethodGet && r.URL.Path == "/budgets/billingAccounts/012345-6789AB-CDEF01/budgets":
			_ = json.NewEncoder(w).Encode(map[string]any{
				"budgets": []map[string]any{
					{
						"displayName": "Credit Guard",
						"amount": map[string]any{
							"specifiedAmount": map[string]any{"currencyCode": "USD", "units": "300", "nanos": 0},
						},
						"thresholdRules": []map[string]any{
							{"thresholdPercent": 0.5},
							{"thresholdPercent": 0.8},
						},
					},
				},
			})
		case r.Method == http.MethodGet && r.URL.Path == "/bq/projects/demo-cloud-project/datasets":
			_ = json.NewEncoder(w).Encode(map[string]any{
				"datasets": []map[string]any{
					{"datasetReference": map[string]any{"projectId": "demo-cloud-project", "datasetId": "billing_export"}},
				},
			})
		case r.Method == http.MethodGet && r.URL.Path == "/bq/projects/demo-cloud-project/datasets/billing_export/tables":
			_ = json.NewEncoder(w).Encode(map[string]any{
				"tables": []map[string]any{
					{"tableReference": map[string]any{"tableId": "gcp_billing_export_v1_012345_6789AB_CDEF01"}},
				},
			})
		case r.Method == http.MethodPost && r.URL.Path == "/bq/projects/demo-cloud-project/queries":
			var req struct {
				Query string `json:"query"`
			}
			_ = json.NewDecoder(r.Body).Decode(&req)
			switch {
			case strings.Contains(req.Query, "MIN(DATE(usage_start_time))"):
				_ = json.NewEncoder(w).Encode(map[string]any{
					"jobComplete": true,
					"rows": []map[string]any{
						{"f": []map[string]any{
							{"v": "USD"}, {"v": "45.5"}, {"v": "45.5"}, {"v": "0"},
							{"v": "42.25"}, {"v": "42.25"}, {"v": "2026-11-01"}, {"v": "2026-11-30"},
						}},
					},
				})
			case strings.Contains(req.Query, "GROUP BY usage_date"):
				_ = json.NewEncoder(w).Encode(map[string]any{
					"jobComplete": true,
					"rows": []map[string]any{
						{"f": []map[string]any{{"v": "2026-11-29"}, {"v": "12.5"}, {"v": "12.5"}, {"v": "0"}}},
						{"f": []map[string]any{{"v": "2026-11-30"}, {"v": "6.25"}, {"v": "6.25"}, {"v": "0"}}},
					},
				})
			case strings.Contains(req.Query, "GROUP BY service_name"):
				_ = json.NewEncoder(w).Encode(map[string]any{
					"jobComplete": true,
					"rows": []map[string]any{
						{"f": []map[string]any{{"v": "Vertex AI"}, {"v": "45.5"}, {"v": "45.5"}, {"v": "0"}}},
					},
				})
			default:
				w.WriteHeader(http.StatusBadRequest)
			}
		default:
			w.WriteHeader(http.StatusNotFound)
		}
	}))
	defer srv.Close()

	client := &Client{HTTPClient: srv.Client(), Now: func() time.Time { return time.Date(2026, 11, 30, 8, 0, 0, 0, time.UTC) }}
	report, err := client.FetchBillingWithEndpoints(context.Background(), testGCPToken(), BillingOptions{Days: 14}, BillingEndpoints{
		Billing:  srv.URL + "/billing",
		Budgets:  srv.URL + "/budgets",
		BigQuery: srv.URL + "/bq",
	})
	if err != nil {
		t.Fatalf("FetchBilling failed: %v", err)
	}
	if report.BillingStatus != "ok" || !report.BillingEnabled || report.BillingAccountID != "012345-6789AB-CDEF01" {
		t.Fatalf("unexpected billing info: %+v", report)
	}
	if report.Currency != "USD" || len(report.Budgets) != 1 || report.Budgets[0].Amount != 300 {
		t.Fatalf("unexpected budgets: %+v", report.Budgets)
	}
	if report.BigQuery.Status != "ok" || report.BigQuery.CreditsUsed != 45.5 || report.BigQuery.NetCost != 0 {
		t.Fatalf("unexpected bigquery summary: %+v", report.BigQuery)
	}
	if len(report.BigQuery.Daily) != 2 || len(report.BigQuery.Services) != 1 {
		t.Fatalf("unexpected daily/services: %+v", report.BigQuery)
	}
	if !strings.Contains(report.ConsoleURLs.Credits, "012345-6789AB-CDEF01/credits") {
		t.Fatalf("unexpected credits console url: %s", report.ConsoleURLs.Credits)
	}
}

func TestFetchBillingGracefulWithoutBigQuery(t *testing.T) {
	srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		w.Header().Set("Content-Type", "application/json")
		switch {
		case strings.Contains(r.URL.Path, "/billingInfo"):
			_ = json.NewEncoder(w).Encode(map[string]any{
				"billingEnabled":     true,
				"billingAccountName": "billingAccounts/AAA-BBB-CCC",
			})
		case strings.Contains(r.URL.Path, "/bq/"):
			w.WriteHeader(http.StatusForbidden)
			_ = json.NewEncoder(w).Encode(map[string]any{
				"error": map[string]any{"message": "BigQuery API has not been used in project demo-cloud-project before or it is disabled."},
			})
		default:
			w.WriteHeader(http.StatusForbidden)
		}
	}))
	defer srv.Close()

	client := &Client{HTTPClient: srv.Client(), Now: time.Now}
	report, err := client.FetchBillingWithEndpoints(context.Background(), testGCPToken(), BillingOptions{}, BillingEndpoints{
		Billing:  srv.URL + "/billing",
		Budgets:  srv.URL + "/budgets",
		BigQuery: srv.URL + "/bq",
	})
	if err != nil {
		t.Fatalf("unexpected error: %v", err)
	}
	if report.BillingStatus != "ok" || report.BigQuery.Status != "api_disabled" {
		t.Fatalf("expected billing ok + bigquery api_disabled, got billing=%s bq=%s", report.BillingStatus, report.BigQuery.Status)
	}
}

func TestParseBigQueryIdentifiersRejectsInjection(t *testing.T) {
	if _, _, _, err := ParseBigQueryTable("proj.ds.tbl; DROP TABLE x", "demo-proj"); err == nil {
		t.Fatal("expected invalid table identifier to be rejected")
	}
	if _, _, err := ParseBigQueryDataset("bad dataset name", "demo-proj"); err == nil {
		t.Fatal("expected invalid dataset identifier to be rejected")
	}
	p, d, tbl, err := ParseBigQueryTable("my_ds.gcp_billing_export_v1_123", "demo-proj")
	if err != nil || p != "demo-proj" || d != "my_ds" || tbl != "gcp_billing_export_v1_123" {
		t.Fatalf("unexpected valid parse: %s.%s.%s (%v)", p, d, tbl, err)
	}
}

func TestFetchBillingPendingExportTable(t *testing.T) {
	srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		w.Header().Set("Content-Type", "application/json")
		switch {
		case strings.Contains(r.URL.Path, "/billingInfo"):
			_ = json.NewEncoder(w).Encode(map[string]any{
				"billingEnabled":     true,
				"billingAccountName": "billingAccounts/AAA-BBB-CCC",
			})
		case strings.Contains(r.URL.Path, "/billingAccounts/AAA-BBB-CCC/budgets"):
			_ = json.NewEncoder(w).Encode(map[string]any{"budgets": []any{}})
		case strings.Contains(r.URL.Path, "/billingAccounts/AAA-BBB-CCC"):
			_ = json.NewEncoder(w).Encode(map[string]any{
				"displayName":  "My Billing",
				"open":         true,
				"currencyCode": "USD",
			})
		case strings.HasSuffix(r.URL.Path, "/datasets/billing_export/tables"):
			_ = json.NewEncoder(w).Encode(map[string]any{"tables": []any{}})
		default:
			w.WriteHeader(http.StatusNotFound)
		}
	}))
	defer srv.Close()

	client := &Client{HTTPClient: srv.Client(), Now: time.Now}
	report, err := client.FetchBillingWithEndpoints(context.Background(), testGCPToken(), BillingOptions{Dataset: "billing_export"}, BillingEndpoints{
		Billing:  srv.URL + "/billing",
		Budgets:  srv.URL + "/budgets",
		BigQuery: srv.URL + "/bq",
	})
	if err != nil {
		t.Fatalf("unexpected error: %v", err)
	}
	if report.BillingStatus != "ok" || report.BigQuery.Status != "no_data" {
		t.Fatalf("expected billing ok + bigquery no_data, got billing=%s bq=%s (%s)", report.BillingStatus, report.BigQuery.Status, report.BigQuery.Message)
	}
	if !strings.Contains(report.BigQuery.Message, "billing_export") {
		t.Fatalf("expected dataset name in pending export message, got: %s", report.BigQuery.Message)
	}
}

func TestRunBigQueryPollsWhenIncomplete(t *testing.T) {
	polls := 0
	srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		w.Header().Set("Content-Type", "application/json")
		switch {
		case r.Method == http.MethodPost && strings.HasSuffix(r.URL.Path, "/queries"):
			_ = json.NewEncoder(w).Encode(map[string]any{
				"jobComplete":  false,
				"jobReference": map[string]any{"projectId": "demo-cloud-project", "jobId": "job-123", "location": "US"},
			})
		case r.Method == http.MethodGet && strings.Contains(r.URL.Path, "/queries/job-123"):
			polls++
			_ = json.NewEncoder(w).Encode(map[string]any{
				"jobComplete": true,
				"rows":        []map[string]any{{"f": []map[string]any{{"v": "USD"}}}},
			})
		default:
			w.WriteHeader(http.StatusNotFound)
		}
	}))
	defer srv.Close()

	client := &Client{HTTPClient: srv.Client(), Now: time.Now}
	rows, status, _, err := client.runBigQuery(context.Background(), srv.URL, "demo-cloud-project", "SELECT 'USD'", nil, "tok")
	if err != nil || status != http.StatusOK || polls != 1 || len(rows) != 1 || rows[0][0] != "USD" {
		t.Fatalf("expected polled BigQuery result, got rows=%v status=%d polls=%d err=%v", rows, status, polls, err)
	}
}
