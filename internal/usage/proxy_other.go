//go:build !windows

package usage

import "net/url"

func osSystemProxy(_ *url.URL) (*url.URL, error) {
	return nil, nil
}
