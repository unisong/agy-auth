package usage

import (
	"net/url"
	"testing"
)

func TestParseWindowsProxy(t *testing.T) {
	target, _ := url.Parse("https://bigquery.googleapis.com/bigquery/v2/projects/p/queries")
	u, err := parseWindowsProxy(target, "127.0.0.1:7897", "localhost;127.*;*.local;<local>")
	if err != nil || u == nil || u.String() != "http://127.0.0.1:7897" {
		t.Fatalf("expected http://127.0.0.1:7897, got %v (%v)", u, err)
	}

	u2, err := parseWindowsProxy(target, "http=127.0.0.1:8080;https=127.0.0.1:8443", "")
	if err != nil || u2 == nil || u2.String() != "http://127.0.0.1:8443" {
		t.Fatalf("expected https-specific proxy http://127.0.0.1:8443, got %v (%v)", u2, err)
	}

	u3, err := parseWindowsProxy(target, "socks=127.0.0.1:1080", "")
	if err != nil || u3 == nil || u3.String() != "socks5://127.0.0.1:1080" {
		t.Fatalf("expected socks5://127.0.0.1:1080, got %v (%v)", u3, err)
	}

	bypassed, _ := url.Parse("https://cn.download.nvidia.com/file")
	u4, err := parseWindowsProxy(bypassed, "127.0.0.1:7897", "localhost;*.nvidia.com;<local>")
	if err != nil || u4 != nil {
		t.Fatalf("expected wildcard bypass to return nil proxy, got %v (%v)", u4, err)
	}

	localHost, _ := url.Parse("http://intranet/api")
	u5, err := parseWindowsProxy(localHost, "127.0.0.1:7897", "<local>")
	if err != nil || u5 != nil {
		t.Fatalf("expected <local> bypass to return nil proxy, got %v (%v)", u5, err)
	}
}
