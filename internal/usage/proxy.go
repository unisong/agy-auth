package usage

import (
	"net"
	"net/http"
	"net/url"
	"strings"
	"sync"
)

var installProxyOnce sync.Once

// InstallSystemProxy configures http.DefaultTransport so outbound requests honor
// environment proxy variables first and fall back to the OS system proxy (such
// as Windows WinINet registry settings) when environment variables are unset.
func InstallSystemProxy() {
	installProxyOnce.Do(func() {
		if tr, ok := http.DefaultTransport.(*http.Transport); ok && tr != nil {
			tr.Proxy = SystemProxyFunc
		}
	})
}

// SystemProxyFunc resolves proxy settings from environment variables first,
// then falls back to OS-configured system proxy settings for non-loopback hosts.
func SystemProxyFunc(req *http.Request) (*url.URL, error) {
	if req == nil || req.URL == nil {
		return nil, nil
	}
	if u, err := http.ProxyFromEnvironment(req); u != nil || err != nil {
		return u, err
	}
	if isLoopbackHost(req.URL.Hostname()) {
		return nil, nil
	}
	return osSystemProxy(req.URL)
}

func isLoopbackHost(host string) bool {
	h := strings.TrimSpace(strings.ToLower(host))
	if h == "" || h == "localhost" {
		return true
	}
	if ip := net.ParseIP(h); ip != nil && ip.IsLoopback() {
		return true
	}
	return false
}

// parseWindowsProxy parses Windows Internet Settings ProxyServer and ProxyOverride values.
func parseWindowsProxy(reqURL *url.URL, proxyServer, proxyOverride string) (*url.URL, error) {
	if reqURL == nil {
		return nil, nil
	}
	raw := strings.TrimSpace(proxyServer)
	if raw == "" {
		return nil, nil
	}
	if matchesWindowsBypass(reqURL.Hostname(), proxyOverride) {
		return nil, nil
	}

	scheme := strings.ToLower(strings.TrimSpace(reqURL.Scheme))
	selected := ""
	if strings.Contains(raw, "=") {
		entries := map[string]string{}
		for _, part := range strings.Split(raw, ";") {
			part = strings.TrimSpace(part)
			if part == "" {
				continue
			}
			kv := strings.SplitN(part, "=", 2)
			if len(kv) != 2 {
				continue
			}
			k := strings.ToLower(strings.TrimSpace(kv[0]))
			v := strings.TrimSpace(kv[1])
			if k != "" && v != "" {
				entries[k] = v
			}
		}
		if v, ok := entries[scheme]; ok {
			selected = v
		} else if v, ok := entries["http"]; ok {
			selected = v
		} else if v, ok := entries["https"]; ok {
			selected = v
		} else if v, ok := entries["socks"]; ok {
			if !strings.Contains(v, "://") {
				selected = "socks5://" + v
			} else {
				selected = v
			}
		}
	} else {
		selected = raw
	}

	selected = strings.TrimSpace(selected)
	if selected == "" {
		return nil, nil
	}
	if !strings.Contains(selected, "://") {
		selected = "http://" + selected
	}
	parsed, err := url.Parse(selected)
	if err != nil || parsed.Host == "" {
		return nil, nil
	}
	return parsed, nil
}

func matchesWindowsBypass(host, override string) bool {
	h := strings.ToLower(strings.TrimSpace(host))
	if h == "" {
		return true
	}
	if isLoopbackHost(h) {
		return true
	}
	for _, token := range strings.Split(override, ";") {
		p := strings.ToLower(strings.TrimSpace(token))
		if p == "" {
			continue
		}
		if p == "<local>" {
			if !strings.Contains(h, ".") {
				return true
			}
			continue
		}
		if idx := strings.Index(p, "://"); idx >= 0 {
			p = p[idx+3:]
		}
		if wildcardMatch(p, h) {
			return true
		}
	}
	return false
}

func wildcardMatch(pattern, text string) bool {
	if pattern == "*" {
		return true
	}
	parts := strings.Split(pattern, "*")
	if len(parts) == 1 {
		return pattern == text
	}
	pos := 0
	for i, part := range parts {
		if part == "" {
			continue
		}
		idx := strings.Index(text[pos:], part)
		if idx < 0 {
			return false
		}
		if i == 0 && idx != 0 {
			return false
		}
		pos += idx + len(part)
	}
	if last := parts[len(parts)-1]; last != "" && !strings.HasSuffix(text, last) {
		return false
	}
	return true
}
